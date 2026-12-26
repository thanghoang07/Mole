using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows.Media;
using Xunit;

namespace DonDia.Tests;

public class UiSourceTests
{
    private static readonly string[] IgnoredDirectories = { "tests", "bin", "obj" };

    private static readonly string[] ForbiddenPatterns =
    {
        "Bước 1",
        "Bước 2",
        "GiB",
        "tuyệt đối",
        "FontSize=\"10",
        "FontSize=\"11",
        "LinearGradientBrush"
    };

    [Fact]
    public void OldLookIsGone()
    {
        var desktopRoot = Path.Combine(RepoFiles.Root, "desktop");
        var sources = EnumerateDesktopSources(desktopRoot);
        Assert.NotEmpty(sources);

        var patternHits = new List<string>();
        foreach (var (relative, content) in sources)
        {
            foreach (var pattern in ForbiddenPatterns)
            {
                var comparison = pattern == "tuyệt đối"
                    ? StringComparison.OrdinalIgnoreCase
                    : StringComparison.Ordinal;
                if (content.Contains(pattern, comparison))
                    patternHits.Add($"{relative}: {pattern}");
            }
        }
        Assert.True(patternHits.Count == 0, "Forbidden patterns found:" + Environment.NewLine + string.Join(Environment.NewLine, patternHits));

        var csOutsidePalette = sources
            .Where(s => s.Relative.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
                && !s.Relative.Equals("Ui/Palette.cs", StringComparison.OrdinalIgnoreCase))
            .ToList();
        var xamlFiles = sources
            .Where(s => s.Relative.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var paletteBrushes = typeof(Palette).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => typeof(Brush).IsAssignableFrom(f.FieldType))
            .Select(f => f.Name)
            .ToList();
        Assert.NotEmpty(paletteBrushes);

        var unusedPalette = new List<string>();
        foreach (var name in paletteBrushes)
        {
            var codePattern = $@"\bPalette\.{Regex.Escape(name)}\b";
            var xamlPattern = $@"(?:StaticResource|DynamicResource)\s+{Regex.Escape(name)}\b";
            bool used = csOutsidePalette.Any(s => Regex.IsMatch(s.Content, codePattern))
                     || xamlFiles.Any(s => Regex.IsMatch(s.Content, xamlPattern));
            if (!used) unusedPalette.Add($"Ui/Palette.cs: unused brush Palette.{name}");
        }
        Assert.True(unusedPalette.Count == 0, "Unused Palette brushes:" + Environment.NewLine + string.Join(Environment.NewLine, unusedPalette));

        var stylesContent = RepoFiles.Read("desktop", "Ui", "Styles.xaml");
        var styleBrushes = Regex.Matches(stylesContent, @"<SolidColorBrush\s+[^>]*x:Key=""([^""]+)""")
            .Select(m => m.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        Assert.NotEmpty(styleBrushes);

        var unusedStyles = new List<string>();
        foreach (var key in styleBrushes)
        {
            var xamlPattern = $@"(?:StaticResource|DynamicResource)\s+{Regex.Escape(key)}\b";
            var codePattern = $@"(?:Try)?FindResource\(\s*""{Regex.Escape(key)}""\s*\)";
            bool used = xamlFiles.Any(s => Regex.IsMatch(s.Content, xamlPattern))
                     || csOutsidePalette.Any(s => Regex.IsMatch(s.Content, codePattern));
            if (!used) unusedStyles.Add($"Ui/Styles.xaml: unused brush {key}");
        }
        Assert.True(unusedStyles.Count == 0, "Unused Styles.xaml brushes:" + Environment.NewLine + string.Join(Environment.NewLine, unusedStyles));
    }

    private static List<(string Relative, string Content)> EnumerateDesktopSources(string desktopRoot)
    {
        var list = new List<(string Relative, string Content)>();
        foreach (var path in Directory.EnumerateFiles(desktopRoot, "*.*", SearchOption.AllDirectories))
        {
            if (!path.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase) &&
                !path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                continue;

            var relative = Path.GetRelativePath(desktopRoot, path).Replace('\\', '/');
            var segments = relative.Split('/');
            if (segments.Take(segments.Length - 1).Any(seg => IgnoredDirectories.Contains(seg, StringComparer.OrdinalIgnoreCase)))
                continue;

            list.Add((relative, File.ReadAllText(path)));
        }
        return list;
    }
}
