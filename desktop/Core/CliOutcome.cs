using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Text.Json;

namespace DonDia;

/// <summary>
/// Reads the versioned result emitted by the CLI bridge. Legacy console output is
/// accepted for older bridge callers that do not emit a result marker.
/// </summary>
internal static class CliOutcome
{
    public const string DryRunComplete = "Dry run complete";
    public const string CleanupComplete = "Cleanup complete";
    public const string CleanupError = "Cleanup error:";
    public const string PotentialSpace = "Potential space:";
    public const string Removed = "Removed:";

    private static readonly Regex Totals = new(
        @"(?:Potential space|Removed):\s*(?<size>\S+)\s*\|\s*Items:\s*(?<items>\d+)", RegexOptions.Compiled);

    /// <summary>clean / optimize preview run through the shared log (case-sensitive, as before).</summary>
    public static bool PreviewSucceeded(string log) =>
        StructuredSucceeded(log, preview: true) ??
        (log.Contains(DryRunComplete, StringComparison.Ordinal) && !log.Contains(CleanupError, StringComparison.Ordinal));

    public static bool CleanupSucceeded(string log) =>
        StructuredSucceeded(log, preview: false) ??
        (log.Contains(CleanupComplete, StringComparison.Ordinal) && !log.Contains(CleanupError, StringComparison.Ordinal));

    public static bool OperationSucceeded(string result, bool preview) =>
        StructuredSucceeded(result, preview) == true;

    /// <summary>The Optimize page's own background preview.</summary>
    public static bool OptimizePreviewSucceeded(string log) =>
        StructuredSucceeded(log, preview: true) ??
        log.Contains(DryRunComplete, StringComparison.OrdinalIgnoreCase);

    private static bool? StructuredSucceeded(string log, bool preview)
    {
        const string marker = "===RESULT===";
        var line = log.Split('\n').LastOrDefault(value => value.StartsWith(marker, StringComparison.Ordinal));
        if (line == null) return null;
        try
        {
            using var document = JsonDocument.Parse(line.Substring(marker.Length));
            var result = document.RootElement;
            return result.GetProperty("schema_version").GetInt32() == 1
                && result.GetProperty("status").GetString() == "complete"
                && result.GetProperty("dry_run").GetBoolean() == preview;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or System.Collections.Generic.KeyNotFoundException)
        {
            return false;
        }
    }

    /// <summary>The previewed clean groups (summary.groups) from a result line; empty when absent or unreadable.</summary>
    public static System.Collections.Generic.List<CleanGroup> CleanGroups(string resultLine)
    {
        const string marker = "===RESULT===";
        if (!resultLine.StartsWith(marker, StringComparison.Ordinal)) return new();
        try
        {
            using var document = JsonDocument.Parse(resultLine.Substring(marker.Length));
            if (!document.RootElement.TryObject("summary", out var summary) ||
                !summary.TryGetProperty("groups", out var groups)) return new();
            return groups.AsList()
                .Where(g => g.ValueKind == JsonValueKind.Object && g.Str("id").Length > 0)
                .Select(g => new CleanGroup(g.Str("id"), g.Str("section"), g.Str("label"),
                    g.Long("size_bytes"), (int)g.Long("items"), g.IsTrue("owner")))
                .ToList();
        }
        catch (JsonException)
        {
            return new();
        }
    }

    /// <summary>"1.87GB · 133 mục" from clean's summary block, or null when it printed no totals.</summary>
    public static string? ExtractCleanTotals(string log)
    {
        var match = Totals.Matches(log).LastOrDefault();
        return match == null ? null : $"{match.Groups["size"].Value} · {match.Groups["items"].Value} mục";
    }

    /// <summary>The last line that reads like a size or completion summary, for the result banner.</summary>
    public static string ExtractSummaryLine(string logText)
    {
        var lines = logText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var line in lines.Reverse())
        {
            var trimmed = line.Trim();
            if (trimmed.Contains("freed", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Contains("reclaim", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Contains(DryRunComplete, StringComparison.OrdinalIgnoreCase) ||
                trimmed.Contains("Total", StringComparison.OrdinalIgnoreCase))
            {
                return trimmed;
            }
        }
        return "";
    }
}
