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

    /// <summary>summary.retained as (reason, count), largest first; "not selected" is left out (the user chose it).</summary>
    public static System.Collections.Generic.List<(string Reason, long Count)> Retained(string resultLine)
    {
        const string marker = "===RESULT===";
        var rows = new System.Collections.Generic.List<(string, long)>();
        if (!resultLine.StartsWith(marker, StringComparison.Ordinal)) return rows;
        try
        {
            using var document = JsonDocument.Parse(resultLine.Substring(marker.Length));
            if (document.RootElement.TryObject("summary", out var summary) && summary.TryObject("retained", out var retained))
                foreach (var entry in retained.EnumerateObject())
                    if (entry.Name != "not selected" && entry.Value.ValueKind == JsonValueKind.Number && entry.Value.TryGetInt64(out var n) && n > 0)
                        rows.Add((entry.Name, n));
        }
        catch (JsonException) { }
        return rows.OrderByDescending(r => r.Item2).ToList();
    }

    /// <summary>The CLI's English retention reason in the user's words; an unknown one is shown as given.</summary>
    public static string DescribeRetained(string reason) => reason switch
    {
        "protected, excluded or protection could not be verified" => "Được bảo vệ, nằm trong danh sách loại trừ hoặc không xác minh được",
        "path identity unavailable" => "Không xác định được đường dẫn",
        "owner running or safety check unavailable" or "owner or safety check unavailable" or "owner or safety check refused"
            => "Ứng dụng sở hữu đang chạy hoặc chưa kiểm tra được",
        _ when reason.StartsWith("refused: ", StringComparison.Ordinal) => "Bị từ chối: " + reason.Substring(9),
        _ => reason
    };

    /// <summary>
    /// One row per group the user chose: what the preview expected against what the real run reported.
    /// A chosen group the real run did not report removed nothing.
    /// </summary>
    public static System.Collections.Generic.List<CleanResultRow> ReconcileClean(
        System.Collections.Generic.IEnumerable<CleanGroup> chosen, System.Collections.Generic.IEnumerable<CleanGroup> actual)
    {
        var done = actual.GroupBy(g => g.Id).ToDictionary(g => g.Key, g => g.Sum(x => x.SizeBytes));
        return chosen.Select(g =>
        {
            bool ran = done.TryGetValue(g.Id, out var bytes);
            string text;
            if (!ran) text = g.Owner ? "Không chạy: công cụ đang dùng hoặc không còn đủ điều kiện" : "Giữ lại: đang dùng, bị khóa hoặc đã thay đổi";
            else if (g.Owner) text = bytes > 0 ? $"Đã dọn {Format.Bytes(bytes)}" : "Đã chạy lệnh dọn của công cụ";
            else if (bytes < g.SizeBytes * 9 / 10) text = $"Đã xóa {Format.Bytes(bytes)} / dự kiến {Format.Bytes(g.SizeBytes)}, phần còn lại được giữ";
            else text = $"Đã xóa {Format.Bytes(bytes)}";
            return new CleanResultRow(g.Section, g.Label, text, Kept: !ran);
        }).ToList();
    }

    /// <summary>summary.size_bytes from a result line, or null when absent or unreadable.</summary>
    public static long? FreedBytes(string resultLine)
    {
        const string marker = "===RESULT===";
        if (string.IsNullOrEmpty(resultLine) || !resultLine.StartsWith(marker, StringComparison.Ordinal)) return null;
        try
        {
            using var document = JsonDocument.Parse(resultLine.Substring(marker.Length));
            if (document.RootElement.TryObject("summary", out var summary)
                && summary.TryGetProperty("size_bytes", out var value)
                && value.ValueKind == JsonValueKind.Number
                && value.TryGetInt64(out var bytes)
                && bytes >= 0)
            {
                return bytes;
            }
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>"➤ Developer tools" -> "Developer tools", or null for any other line.</summary>
    public static string? StepName(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        var trimmed = MoleProcess.StripAnsi(line).Trim();
        if (!trimmed.StartsWith(LogView.SectionMarker)) return null;
        var name = trimmed.Substring(1).Trim();
        return name.Length > 0 ? name : null;
    }

    /// <summary>"1.87GB, 133 mục" from clean's summary block, or null when it printed no totals.</summary>
    public static string? ExtractCleanTotals(string log)
    {
        var match = Totals.Matches(log).LastOrDefault();
        return match == null ? null : $"{match.Groups["size"].Value}, {match.Groups["items"].Value} mục";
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
