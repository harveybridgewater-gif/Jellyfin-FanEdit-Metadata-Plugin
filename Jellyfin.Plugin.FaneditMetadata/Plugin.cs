using System;
using System.Collections.Generic;
using Jellyfin.Plugin.FaneditMetadata.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.FaneditMetadata;

/// <summary>Fetches fanedit metadata from IFDB (fanedit.org) and MoviesRemastered.</summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    public const string PluginName = "Fanedit Metadata";

    public static readonly Guid PluginGuid = new("fe990eca-e830-4ebd-a624-f74ab6ad613f");

    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    public static Plugin? Instance { get; private set; }

    public override string Name => PluginName;

    public override Guid Id => PluginGuid;

    public override string Description =>
        "Metadata and posters for fanedits from the Internet Fanedit Database (fanedit.org) and MoviesRemastered.";

    /// <summary>Gets the current settings, or defaults before the plugin is loaded.</summary>
    public static PluginConfiguration Config => Instance?.Configuration ?? new PluginConfiguration();

    public IEnumerable<PluginPageInfo> GetPages()
    {
        var ns = GetType().Namespace;
        return new[]
        {
            new PluginPageInfo
            {
                Name = "FaneditMetadata",
                DisplayName = "Fanedit Metadata",
                EmbeddedResourcePath = $"{ns}.Configuration.configPage.html",
            },
            new PluginPageInfo
            {
                Name = "FaneditMatcher",
                DisplayName = "Fanedit Matcher",
                EmbeddedResourcePath = $"{ns}.Configuration.matcherPage.html",
                EnableInMainMenu = true,
                MenuIcon = "movie_filter",
            },
        };
    }
}
