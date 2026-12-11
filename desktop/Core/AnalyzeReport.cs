using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Windows;

namespace DonDia;

/// <summary>One Analyze result (analyze.exe --json, or the bridge's ===JSON=== line).</summary>
internal sealed record AnalyzeReport(
    string RootPath,
    long TotalSize,
    string StatusText,
    List<AnalyzeRow> Entries,
    List<AnalyzeRow> LargeFiles)
{
    private const string FolderIcon = "", FileIcon = "";

    /// <summary>
    /// The JSON document in a finished run's stdout: all of it from the native tool,
    /// the last marker line from the PowerShell bridge. Null when there is none.
    /// </summary>
    public static string? ExtractJson(string stdout, bool fromNativeTool)
    {
        if (fromNativeTool) return stdout.Trim();
        string? payload = null;
        foreach (var line in stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.StartsWith(MoleProcess.JsonMarker, StringComparison.Ordinal))
                payload = line.Substring(MoleProcess.JsonMarker.Length);
        }
        return payload;
    }

    public static bool LooksLikeReport(string? payload) =>
        !string.IsNullOrWhiteSpace(payload) && payload.StartsWith("{", StringComparison.Ordinal);

    public static AnalyzeReport Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        long totalSize = root.Long("total_size");
        string scanStatus = root.Str("scan_status");
        string statusText = scanStatus switch
        {
            "complete" => "Hoàn tất",
            "partial" => "Quét một phần (một số mục bị hạn chế quyền)",
            _ => scanStatus
        };

        double Share(long size) => totalSize > 0 ? Math.Min(100, Math.Max(0, 100d * size / totalSize)) : 0;

        var entries = root.ArrayOf("entries").Select(e =>
        {
            long size = e.Long("size");
            bool isDir = e.IsTrue("is_dir");
            double pct = Share(size);
            return new AnalyzeRow
            {
                TypeIcon = isDir ? FolderIcon : FileIcon,
                IconBrush = isDir ? Palette.Amber600 : Palette.Slate500,
                BarBrush = Palette.ForShare(pct),
                CleanableVisibility = e.IsTrue("cleanable") ? Visibility.Visible : Visibility.Collapsed,
                Name = e.Str("name"),
                FullPath = e.Str("path"),
                IsDir = isDir,
                Size = size,
                SizeText = Format.Bytes(size),
                Percent = pct,
                PercentText = $"{pct:N1}%"
            };
        }).ToList();

        var largeFiles = root.ArrayOf("large_files").Select(f =>
        {
            long size = f.Long("size");
            double pct = Share(size);
            return new AnalyzeRow
            {
                TypeIcon = FileIcon,
                IconBrush = Palette.Slate500,
                BarBrush = Palette.ForShare(pct),
                CleanableVisibility = Visibility.Collapsed,
                Name = f.Str("path"),
                FullPath = f.Str("path"),
                IsDir = false,
                Size = size,
                SizeText = Format.Bytes(size),
                Percent = pct,
                PercentText = $"{pct:N1}%"
            };
        }).ToList();

        return new AnalyzeReport(root.Str("path"), totalSize, statusText, entries, largeFiles);
    }

    public static List<AnalyzeRow> Filter(List<AnalyzeRow> rows, string query)
    {
        var q = query.Trim();
        return string.IsNullOrEmpty(q) ? rows : rows.Where(r => r.Name.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
    }
}
