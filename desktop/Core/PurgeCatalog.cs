using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace DonDia;

/// <summary>Turns the bridge's purge-list JSON into project rows, and filters/sorts them.</summary>
internal static class PurgeCatalog
{
    public const int SortBySize = 0, SortByName = 1, SortByCount = 2;

    /// <summary>
    /// A warning when the purge paths file (the bridge's ===PATHS=== report) leaves the CLI
    /// scanning its default folders or skipping a folder; null when every entry is used.
    /// </summary>
    public static string? PathsWarning(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return null;
        if (root.TryGetProperty("scan_issues", out var issues) && issues.ValueKind == JsonValueKind.Array && issues.GetArrayLength() > 0)
        {
            var paths = issues.EnumerateArray().Take(10).Select(issue => $"{issue.Str("path")} ({issue.Str("reason")})");
            return $"Quét chưa đầy đủ tại {issues.GetArrayLength()} vị trí. Thêm thư mục cần kiểm tra vào đường dẫn quét rồi quét lại. " + string.Join(", ", paths);
        }
        List<string> Strings(string prop) => root.TryGetProperty(prop, out var v)
            ? v.AsList().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).ToList()
            : new List<string>();

        var entries = Strings("entries");
        var missing = Strings("missing");
        if (entries.Count == 0)
            return "Tệp đường dẫn quét chưa có đường dẫn nào (dòng bắt đầu bằng # bị bỏ qua), nên đang quét các thư mục mặc định.";
        if (missing.Count == entries.Count)
            return $"Không tìm thấy đường dẫn nào trong tệp đường dẫn quét ({string.Join(", ", missing)}), nên đang quét các thư mục mặc định.";
        if (missing.Count > 0)
            return $"Bỏ qua đường dẫn không tồn tại: {string.Join(", ", missing)}.";
        return null;
    }

    public static List<ProjectItem> Parse(string json)
    {
        var raw = new List<(string path, string displayPath, long sizeKb, string sizeText, List<ArtifactItem> artifacts)>();
        using var doc = JsonDocument.Parse(json);
        long maxSizeKb = 1;

        foreach (var el in doc.RootElement.AsList())
        {
            if (el.ValueKind != JsonValueKind.Object) continue;
            var path = el.Str("path");
            if (string.IsNullOrWhiteSpace(path)) continue;
            var displayPath = el.Str("display_path");
            long sizeKb = el.Long("total_size_kb");
            if (sizeKb > maxSizeKb) maxSizeKb = sizeKb;

            var arts = new List<ArtifactItem>();
            if (el.TryGetProperty("artifacts", out var artsEl))
            {
                foreach (var a in artsEl.AsList())
                {
                    if (a.ValueKind != JsonValueKind.Object) continue;
                    var aPath = a.Str("path");
                    string rel = aPath.StartsWith(path, StringComparison.OrdinalIgnoreCase)
                        ? aPath.Substring(path.Length).TrimStart('\\', '/')
                        : aPath;
                    if (string.IsNullOrWhiteSpace(rel)) rel = Path.GetFileName(aPath);
                    long aSizeKb = a.Long("size_kb");
                    var aSizeText = a.Str("size_text");
                    arts.Add(new ArtifactItem
                    {
                        FullPath = aPath,
                        RelativePath = rel,
                        SizeKb = aSizeKb,
                        SizeText = aSizeKb > 0 ? Format.Bytes(ToBytes(aSizeKb)) : aSizeText
                    });
                }
            }
            raw.Add((path, string.IsNullOrWhiteSpace(displayPath) ? path : displayPath, sizeKb, el.Str("total_size"), arts));
        }

        return raw.Select(r => new ProjectItem
        {
            Path = r.path,
            Name = Path.GetFileName(r.path.TrimEnd('\\', '/')) is { Length: > 0 } n ? n : r.path,
            DisplayPath = r.displayPath,
            TotalSizeKb = r.sizeKb,
            TotalSizeText = r.sizeKb > 0
                ? Format.Bytes(ToBytes(r.sizeKb))
                : (string.IsNullOrWhiteSpace(r.sizeText) ? Format.Bytes(0L) : r.sizeText),
            SizePercent = r.sizeKb > 0 ? Math.Max(4, Math.Min(100, 100d * r.sizeKb / maxSizeKb)) : 0,
            ArtifactCount = r.artifacts.Count,
            CountBadge = $"{r.artifacts.Count} thư mục",
            Artifacts = r.artifacts.OrderByDescending(a => a.SizeKb).ToList()
        }).ToList();
    }

    public static List<ProjectItem> Filter(IEnumerable<ProjectItem> projects, string query, int sort)
    {
        var q = query.Trim();
        IEnumerable<ProjectItem> filtered = projects;
        if (!string.IsNullOrEmpty(q))
        {
            filtered = filtered.Where(p =>
                p.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                p.DisplayPath.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                p.Artifacts.Any(a => a.RelativePath.Contains(q, StringComparison.OrdinalIgnoreCase)));
        }

        return (sort switch
        {
            SortByName => filtered.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase),
            SortByCount => filtered.OrderByDescending(p => p.ArtifactCount).ThenByDescending(p => p.TotalSizeKb),
            _ => filtered.OrderByDescending(p => p.TotalSizeKb).ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
        }).ToList();
    }

    private static long ToBytes(long sizeKb) =>
        sizeKb >= long.MaxValue / 1024L ? long.MaxValue : sizeKb * 1024L;
}
