using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace DonDia;

/// <summary>Turns the bridge's uninstall-list JSON into list rows, and filters/sorts them.</summary>
internal static class UninstallCatalog
{
    public const int SourceAll = 0, SourceDesktop = 1, SourceStore = 2;
    public const int SortBySize = 0, SortByName = 1, SortByPublisher = 2;

    public static List<AppItem> Parse(string json)
    {
        var raw = new List<(string id, string name, string pub, string ver, bool isStore, long sizeKb, string sizeText, string method)>();
        using var doc = JsonDocument.Parse(json);
        long maxSizeKb = 1;
        foreach (var el in doc.RootElement.AsList())
        {
            if (el.ValueKind != JsonValueKind.Object) continue;
            var id = el.Str("id");
            if (string.IsNullOrWhiteSpace(id)) continue;
            var src = el.Str("source");
            bool isStore = id.StartsWith("pkg:", StringComparison.OrdinalIgnoreCase)
                        || src.Contains("Store", StringComparison.OrdinalIgnoreCase)
                        || src.Contains("Appx", StringComparison.OrdinalIgnoreCase);
            long sizeKb = el.Long("size_kb");
            if (sizeKb > maxSizeKb) maxSizeKb = sizeKb;
            raw.Add((id, el.Str("name"), el.Str("publisher"), el.Str("version"), isStore, sizeKb, el.Str("size_text"), el.Str("method")));
        }

        return raw.Select(r => new AppItem
        {
            Id = r.id,
            Name = r.name,
            Publisher = string.IsNullOrWhiteSpace(r.pub) ? "Không rõ" : r.pub,
            Version = string.IsNullOrWhiteSpace(r.ver) ? "—" : r.ver,
            PublisherLine = string.IsNullOrWhiteSpace(r.pub)
                ? (string.IsNullOrWhiteSpace(r.ver) ? "Không rõ nhà phát hành" : $"Phiên bản {r.ver}")
                : (string.IsNullOrWhiteSpace(r.ver) ? r.pub : $"{r.pub}, v{r.ver}"),
            IsStore = r.isStore,
            SourceLabel = r.isStore ? "Store" : "Desktop",
            BadgeBg = r.isStore ? Palette.Selected : Palette.Canvas,
            BadgeFg = r.isStore ? Palette.Action : Palette.InkSoft,
            SizeKb = r.sizeKb,
            SizeText = r.sizeKb > 0
                ? Format.Bytes(ToBytes(r.sizeKb))
                : (string.IsNullOrWhiteSpace(r.sizeText) ? "—" : r.sizeText),
            SizePercent = r.sizeKb > 0 ? Math.Max(3, Math.Min(100, 100d * r.sizeKb / maxSizeKb)) : 0,
            Method = string.IsNullOrWhiteSpace(r.method) ? "Trình gỡ mặc định" : r.method
        }).ToList();
    }

    public static List<AppItem> Filter(IEnumerable<AppItem> apps, string query, int source, int sort)
    {
        var q = query.Trim();
        IEnumerable<AppItem> filtered = apps;
        if (source == SourceDesktop) filtered = filtered.Where(a => !a.IsStore);
        else if (source == SourceStore) filtered = filtered.Where(a => a.IsStore);

        if (!string.IsNullOrEmpty(q))
        {
            filtered = filtered.Where(a =>
                a.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                a.Publisher.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                a.Method.Contains(q, StringComparison.OrdinalIgnoreCase));
        }

        return (sort switch
        {
            SortByName => filtered.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase),
            SortByPublisher => filtered.OrderBy(a => a.Publisher, StringComparer.CurrentCultureIgnoreCase).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase),
            _ => filtered.OrderByDescending(a => a.SizeKb).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
        }).ToList();
    }

    private static long ToBytes(long sizeKb) =>
        sizeKb >= long.MaxValue / 1024L ? long.MaxValue : sizeKb * 1024L;
}
