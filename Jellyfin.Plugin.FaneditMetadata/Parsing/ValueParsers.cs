using System;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.FaneditMetadata.Parsing;

/// <summary>Turns the free-text values both sites use into dates, minutes and ids.</summary>
public static partial class ValueParsers
{
    private static readonly string[] MonthNames =
    {
        "jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec",
    };

    /// <summary>
    /// Parses "September 2026", "Sep 2024", "june 2025", "15th January 2024", "1990" or
    /// "2024-01-15". A date without a day becomes the first of the month.
    /// </summary>
    public static DateTime? ParseDate(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var s = text.Trim();
        if (DateTime.TryParseExact(s, new[] { "yyyy-MM-dd", "yyyy-MM-ddTHH:mm:sszzz" }, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var iso))
        {
            return DateTime.SpecifyKind(iso.Date, DateTimeKind.Utc);
        }

        var yearMatch = YearRegex().Match(s);
        if (!yearMatch.Success)
        {
            return null;
        }

        var year = int.Parse(yearMatch.Value, CultureInfo.InvariantCulture);
        var month = 1;
        var day = 1;

        var lower = s.ToLowerInvariant();
        for (var i = 0; i < MonthNames.Length; i++)
        {
            if (Regex.IsMatch(lower, $@"\b{MonthNames[i]}[a-z]*\b"))
            {
                month = i + 1;
                break;
            }
        }

        var dayMatch = DayRegex().Match(s);
        if (dayMatch.Success)
        {
            var d = int.Parse(dayMatch.Groups[1].Value, CultureInfo.InvariantCulture);
            if (d is >= 1 and <= 31 && d <= DateTime.DaysInMonth(year, month))
            {
                day = d;
            }
        }

        return new DateTime(year, month, day, 0, 0, 0, DateTimeKind.Utc);
    }

    /// <summary>Pulls a four-digit year out of text such as "Terminator 2 (1991)".</summary>
    public static int? ParseYear(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var m = YearRegex().Match(text);
        return m.Success ? int.Parse(m.Value, CultureInfo.InvariantCulture) : null;
    }

    /// <summary>Parses "105 minutes", "1h:47m:0s", "2h 17m" or "97" into whole minutes.</summary>
    public static int? ParseMinutes(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var hms = HmsRegex().Match(text);
        if (hms.Success && (hms.Groups["h"].Success || hms.Groups["m"].Success))
        {
            var h = hms.Groups["h"].Success ? int.Parse(hms.Groups["h"].Value, CultureInfo.InvariantCulture) : 0;
            var m = hms.Groups["m"].Success ? int.Parse(hms.Groups["m"].Value, CultureInfo.InvariantCulture) : 0;
            var sec = hms.Groups["s"].Success ? int.Parse(hms.Groups["s"].Value, CultureInfo.InvariantCulture) : 0;
            return (h * 60) + m + (sec >= 30 ? 1 : 0);
        }

        var n = NumberRegex().Match(text);
        return n.Success ? int.Parse(n.Value, CultureInfo.InvariantCulture) : null;
    }

    /// <summary>Parses the first decimal number, e.g. "9.7" or "6.2 / 10".</summary>
    public static float? ParseRating(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var m = DecimalRegex().Match(text);
        if (!m.Success || !float.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
        {
            return null;
        }

        return v is > 0 and <= 10 ? v : null;
    }

    public static string? ImdbId(string? url)
    {
        if (string.IsNullOrEmpty(url))
        {
            return null;
        }

        var m = ImdbRegex().Match(url);
        return m.Success ? m.Value : null;
    }

    /// <summary>
    /// Lower-cases, drops accents and punctuation and folds "&amp;" to "and" so
    /// "Alien ³ - The Legacy Cut" and "alien 3 the legacy cut" compare equal.
    /// </summary>
    public static string NormalizeTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return string.Empty;
        }

        var s = title.Replace("&", " and ", StringComparison.Ordinal)
            .Replace('³', '3').Replace('²', '2').Replace('¹', '1')
            .Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(s.Length);
        var space = false;
        foreach (var ch in s)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (cat == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(ch))
            {
                if (space && sb.Length > 0)
                {
                    sb.Append(' ');
                }

                sb.Append(char.ToLowerInvariant(ch));
                space = false;
            }
            else if (ch != '\'' && ch != '’')
            {
                space = true;
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// Turns a library name into something worth searching for: drops "(2024)", "[ifdbid-1]",
    /// "{tags}" and turns dots/underscores into spaces when the name has none.
    /// "Terminator.2.Dehanced.Edition.(2024)" becomes "Terminator 2 Dehanced Edition".
    /// </summary>
    public static string CleanSearchTitle(string? name, out int? year)
    {
        year = null;
        if (string.IsNullOrWhiteSpace(name))
        {
            return string.Empty;
        }

        var s = name.Trim();
        if (!s.Contains(' ', StringComparison.Ordinal) && (s.Contains('.', StringComparison.Ordinal) || s.Contains('_', StringComparison.Ordinal)))
        {
            s = s.Replace('.', ' ').Replace('_', ' ');
        }

        var y = BracketYearRegex().Match(s);
        if (y.Success)
        {
            year = int.Parse(y.Groups[1].Value, CultureInfo.InvariantCulture);
        }

        s = BracketRegex().Replace(s, " ");
        return HtmlTextUtil.Collapse(s).Trim(' ', '-', '.', ',');
    }

    /// <summary>Gets a similarity from 0 to 1 between two titles after normalising them.</summary>
    public static double TitleSimilarity(string? a, string? b)
    {
        var x = NormalizeTitle(a);
        var y = NormalizeTitle(b);
        if (x.Length == 0 || y.Length == 0)
        {
            return 0;
        }

        if (x == y)
        {
            return 1;
        }

        var distance = Levenshtein(x, y);
        return 1.0 - ((double)distance / Math.Max(x.Length, y.Length));
    }

    private static int Levenshtein(string a, string b)
    {
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++)
        {
            prev[j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
            }

            (prev, cur) = (cur, prev);
        }

        return prev[b.Length];
    }

    [GeneratedRegex(@"\b(18|19|20)\d{2}\b")]
    private static partial Regex YearRegex();

    [GeneratedRegex(@"\b(\d{1,2})(?:st|nd|rd|th)?\s+[A-Za-z]{3,}")]
    private static partial Regex DayRegex();

    [GeneratedRegex(@"(?:(?<h>\d+)\s*h)?\W*(?:(?<m>\d+)\s*m(?![a-z]{2}))?\W*(?:(?<s>\d+)\s*s)?", RegexOptions.IgnoreCase)]
    private static partial Regex HmsRegex();

    [GeneratedRegex(@"\d+")]
    private static partial Regex NumberRegex();

    [GeneratedRegex(@"\d+(?:\.\d+)?")]
    private static partial Regex DecimalRegex();

    [GeneratedRegex(@"[\(\[]((?:18|19|20)\d{2})[\)\]]")]
    private static partial Regex BracketYearRegex();

    [GeneratedRegex(@"\([^)]*\)|\[[^\]]*\]|\{[^}]*\}")]
    private static partial Regex BracketRegex();

    [GeneratedRegex(@"tt\d{5,10}")]
    private static partial Regex ImdbRegex();
}
