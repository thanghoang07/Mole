using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Media;

namespace DonDia;

/// <summary>
/// The Optimize page's checklist, read from `mo optimize` console output: one card per
/// "➤ Section", with a badge for what the step will do at the current privilege level.
/// </summary>
internal sealed partial record OptimizeReport(
    string SystemLine,
    string ApplySummary,
    List<OptimizeCardItem> Cards,
    int ReadyCount,
    int AdminCount)
{
    [GeneratedRegex(@"^\d+\s+startup programs$", RegexOptions.IgnoreCase)]
    private static partial Regex StartupCount();

    public static OptimizeReport Parse(string output, bool isApplied)
    {
        var sections = new List<(string Header, List<string> Body)>();
        string? currentHeader = null;
        var currentBody = new List<string>();
        string sysLine = "";
        string applySummary = "";

        foreach (var raw in output.Split(new[] { '\r', '\n' }, StringSplitOptions.None))
        {
            var trimmed = raw.Trim();
            if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith("====", StringComparison.Ordinal)) continue;
            if (trimmed.Contains("System", StringComparison.Ordinal) && trimmed.Contains("RAM", StringComparison.Ordinal))
            {
                sysLine = trimmed.TrimStart('⚙', ' ');
                continue;
            }
            if (trimmed.StartsWith("Would apply ", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("Applied ", StringComparison.OrdinalIgnoreCase))
            {
                applySummary = trimmed;
                continue;
            }
            if (trimmed.StartsWith("➤ ", StringComparison.Ordinal))
            {
                if (currentHeader != null) sections.Add((currentHeader, currentBody));
                currentHeader = trimmed.Substring(2).Trim();
                currentBody = new List<string>();
                continue;
            }
            if (currentHeader != null &&
                !trimmed.StartsWith(CliOutcome.DryRunComplete, StringComparison.OrdinalIgnoreCase) &&
                !trimmed.StartsWith("System optimization complete", StringComparison.OrdinalIgnoreCase))
            {
                currentBody.Add(trimmed);
            }
        }
        if (currentHeader != null) sections.Add((currentHeader, currentBody));

        var cards = new List<OptimizeCardItem>();
        int readyCount = 0;
        int adminCount = 0;

        foreach (var (header, body) in sections)
        {
            var (title, icon) = header switch
            {
                "Disk Health" => ("Sức khỏe ổ cứng", ""),
                "Disk Optimization" => ("Tối ưu ổ đĩa (TRIM / Defrag)", ""),
                "DNS Cache" => ("Bộ nhớ đệm DNS", ""),
                "Network Optimization" => ("Tối ưu mạng (ARP)", ""),
                "Startup Programs" => ("Ứng dụng khởi động", ""),
                "Windows Update" => ("Cập nhật Windows", ""),
                "System Image" => ("Tệp hệ thống (SFC)", ""),
                _ => (header, "")
            };

            string joined = string.Join("\n", body);
            bool needsAdmin = joined.Contains("Requires administrator privileges", StringComparison.OrdinalIgnoreCase);
            string badgeText;
            SolidColorBrush bg, fg;
            string details;

            if (needsAdmin)
            {
                adminCount++;
                (badgeText, bg, fg) = ("Cần quyền Admin", Palette.Amber100, Palette.Amber700);
                details = "Bỏ qua ở quyền hiện tại. Mở lại ứng dụng bằng quyền Quản trị viên để thực thi bước này.";
            }
            else if (!isApplied && joined.Contains("Would ", StringComparison.OrdinalIgnoreCase))
            {
                readyCount++;
                (badgeText, bg, fg) = ("Sẽ thực thi", Palette.Sky100, Palette.Sky700);
                details = TranslateDetails(body);
            }
            else if (joined.Contains("Could not", StringComparison.OrdinalIgnoreCase) ||
                     joined.Contains("Failed", StringComparison.OrdinalIgnoreCase) ||
                     joined.Contains("Warning", StringComparison.OrdinalIgnoreCase))
            {
                (badgeText, bg, fg) = ("Chưa kiểm tra được", Palette.Red50, Palette.Red700);
                details = TranslateDetails(body);
            }
            else if (header == "Disk Health" || joined.Contains("✓", StringComparison.Ordinal) ||
                     joined.Contains("Healthy", StringComparison.OrdinalIgnoreCase) || isApplied)
            {
                badgeText = header == "Disk Health" ? "Ổn định" : (isApplied ? "Đã hoàn tất" : "Sẵn sàng");
                (bg, fg) = (Palette.Emerald50, Palette.Emerald600);
                details = TranslateDetails(body);
            }
            else
            {
                (badgeText, bg, fg) = ("Thông tin", Palette.Gray100, Palette.Gray600);
                details = TranslateDetails(body);
            }

            cards.Add(new OptimizeCardItem
            {
                Icon = icon,
                Title = title,
                Details = string.IsNullOrWhiteSpace(details) ? "Không có chi tiết bổ sung." : details,
                BadgeText = badgeText,
                BadgeBg = bg,
                BadgeFg = fg,
                NeedsAdmin = needsAdmin
            });
        }

        return new OptimizeReport(sysLine, applySummary, cards, readyCount, adminCount);
    }

    internal static string TranslateDetails(List<string> lines) =>
        string.Join(Environment.NewLine, lines.Select(l =>
        {
            var t = l.TrimStart('○', '●', '✓', ' ');
            if (t.Equals("Would flush DNS cache", StringComparison.OrdinalIgnoreCase))
                return "• Sẽ làm mới bộ nhớ đệm DNS (ipconfig /flushdns).";
            if (t.Equals("Could not check Windows Update status", StringComparison.OrdinalIgnoreCase))
                return "Không thể truy vấn trạng thái Windows Update lúc này.";
            if (StartupCount().IsMatch(t))
                return $"Phát hiện {t.Split(' ')[0]} ứng dụng khởi động cùng Windows.";
            if (t.EndsWith(" - Healthy", StringComparison.OrdinalIgnoreCase))
                return "✓ " + t.Substring(0, t.Length - " - Healthy".Length) + " — Ổn định";
            return l;
        }));
}
