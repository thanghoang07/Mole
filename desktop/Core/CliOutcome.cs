using System;
using System.Linq;

namespace DonDia;

/// <summary>
/// The English phrases in CLI output that decide whether step 2 unlocks. They are the
/// CLI's console text, not a stable API, so they live here once and CliOutcomeTests
/// checks they still occur in bin/*.ps1 after each upstream merge.
/// </summary>
internal static class CliOutcome
{
    public const string DryRunComplete = "Dry run complete";
    public const string CleanupComplete = "Cleanup complete";
    public const string CleanupError = "Cleanup error:";

    /// <summary>clean / optimize preview run through the shared log (case-sensitive, as before).</summary>
    public static bool PreviewSucceeded(string log) =>
        log.Contains(DryRunComplete, StringComparison.Ordinal) && !log.Contains(CleanupError, StringComparison.Ordinal);

    public static bool CleanupSucceeded(string log) =>
        log.Contains(CleanupComplete, StringComparison.Ordinal) && !log.Contains(CleanupError, StringComparison.Ordinal);

    /// <summary>The Optimize page's own background preview.</summary>
    public static bool OptimizePreviewSucceeded(string log) =>
        log.Contains(DryRunComplete, StringComparison.OrdinalIgnoreCase);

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
