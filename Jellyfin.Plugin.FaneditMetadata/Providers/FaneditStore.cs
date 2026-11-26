using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Jellyfin.Plugin.FaneditMetadata.Parsing;
using MediaBrowser.Common.Configuration;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.FaneditMetadata.Providers;

/// <summary>A record plus where and when it was obtained.</summary>
public sealed class StoredRecord
{
    public FaneditRecord Record { get; set; } = new();

    public DateTime SavedUtc { get; set; }

    /// <summary>Gets or sets a value indicating whether the page came from the user's browser (import)
    /// rather than a fetch by the server. Imported records never expire.</summary>
    public bool Imported { get; set; }
}

/// <summary>
/// Keeps every parsed record as a JSON file in the server's data folder, so imported IFDB
/// pages survive restarts and fetched pages can be reused when a site is unreachable.
/// </summary>
public sealed class FaneditStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PreferredObjectCreationHandling = JsonObjectCreationHandling.Populate,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _dir;
    private readonly ILogger<FaneditStore> _logger;
    private readonly object _lock = new();
    private Dictionary<string, StoredRecord>? _index;

    public FaneditStore(IApplicationPaths paths, ILogger<FaneditStore> logger)
    {
        _dir = Path.Combine(paths.DataPath, "fanedit-metadata", "records");
        _logger = logger;
    }

    public StoredRecord? Get(FaneditSource source, string id)
    {
        lock (_lock)
        {
            return Index().TryGetValue(Key(source, id), out var r) ? r : null;
        }
    }

    public IReadOnlyList<StoredRecord> All()
    {
        lock (_lock)
        {
            return Index().Values.OrderBy(r => r.Record.Title, StringComparer.OrdinalIgnoreCase).ToList();
        }
    }

    public void Save(FaneditRecord record, bool imported)
    {
        lock (_lock)
        {
            var key = Key(record.Source, record.Id);
            var index = Index();

            // A fetched copy never downgrades an imported one to "may expire".
            var keepImported = imported || (index.TryGetValue(key, out var existing) && existing.Imported);
            var stored = new StoredRecord { Record = record, SavedUtc = DateTime.UtcNow, Imported = keepImported };
            Directory.CreateDirectory(_dir);
            var path = Path.Combine(_dir, key + ".json");
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(stored, JsonOptions));
            File.Move(temp, path, overwrite: true);
            index[key] = stored;
        }
    }

    public bool Delete(FaneditSource source, string id)
    {
        lock (_lock)
        {
            var key = Key(source, id);
            var path = Path.Combine(_dir, key + ".json");
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            return Index().Remove(key);
        }
    }

    /// <summary>Finds stored records whose title resembles the given one, best first.</summary>
    public IReadOnlyList<(StoredRecord Stored, double Score)> Search(FaneditSource source, string title, double minimum)
    {
        lock (_lock)
        {
            return Index().Values
                .Where(r => r.Record.Source == source)
                .Select(r => (r, ValueParsers.TitleSimilarity(r.Record.Title, title)))
                .Where(x => x.Item2 >= minimum)
                .OrderByDescending(x => x.Item2)
                .ToList();
        }
    }

    private static string Key(FaneditSource source, string id) =>
        $"{source.ToString().ToLowerInvariant()}-{string.Concat(id.Where(char.IsLetterOrDigit))}";

    private Dictionary<string, StoredRecord> Index()
    {
        if (_index is not null)
        {
            return _index;
        }

        _index = new Dictionary<string, StoredRecord>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(_dir))
        {
            return _index;
        }

        foreach (var file in Directory.EnumerateFiles(_dir, "*.json"))
        {
            try
            {
                var stored = JsonSerializer.Deserialize<StoredRecord>(File.ReadAllText(file), JsonOptions);
                if (stored?.Record is { Id.Length: > 0 })
                {
                    _index[Path.GetFileNameWithoutExtension(file)] = stored;
                }
            }
            catch (Exception ex) when (ex is JsonException or IOException)
            {
                _logger.LogWarning(ex, "Fanedit Metadata: skipping unreadable record {File}", file);
            }
        }

        return _index;
    }
}
