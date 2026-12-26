using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DonDia.Views;
using Xunit;

namespace DonDia.Tests;

/// <summary>
/// Renders every page with its view model so binding errors that WPF throws at layout
/// time (e.g. TwoWay on a read-only property) fail here instead of crashing the app.
/// Page activation is never called, so no CLI process starts.
/// </summary>
public class ViewSmokeTests
{
    [Fact]
    public void XamlBrushesMatchPaletteColours() => RunSta(() =>
    {
        var paletteFields = typeof(Palette).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => typeof(SolidColorBrush).IsAssignableFrom(f.FieldType))
            .ToDictionary(f => f.Name, f => (SolidColorBrush)f.GetValue(null)!);

        foreach (var (name, expected) in paletteFields)
        {
            var xaml = Assert.IsType<SolidColorBrush>(Application.Current.TryFindResource(name));
            Assert.Equal(expected.Color, xaml.Color);
        }

        var styles = Application.Current.Resources.MergedDictionaries[0];
        foreach (System.Collections.DictionaryEntry entry in styles)
        {
            if (entry.Key is string key && entry.Value is SolidColorBrush brush)
            {
                Assert.True(paletteFields.TryGetValue(key, out var paletteBrush), $"Styles.xaml brush '{key}' missing from Palette.cs");
                Assert.Equal(paletteBrush!.Color, brush.Color);
            }
        }

        var semantic = new[]
        {
            nameof(Palette.Canvas), nameof(Palette.Ink), nameof(Palette.InkSoft),
            nameof(Palette.Used), nameof(Palette.Reclaimable), nameof(Palette.Free),
            nameof(Palette.Action), nameof(Palette.ActionHover),
            nameof(Palette.Danger), nameof(Palette.DangerHover), nameof(Palette.Line),
            nameof(Palette.Selected),
            nameof(Palette.Amber50), nameof(Palette.Amber200), nameof(Palette.Amber800)
        };
        foreach (var name in semantic)
            Assert.True(paletteFields.ContainsKey(name), name);

        Assert.Null(Application.Current.TryFindResource("WindowBackground"));
        Assert.Null(Application.Current.TryFindResource("AccentBtn"));
    });

    [Fact]
    public void SharedStylesAndComboBoxTemplateLoad() => RunSta(() =>
    {
        foreach (var key in new[] { "FocusRing", "PageTitle", "BodyText", "Caption", "SizeText", "SizeHero" })
            Assert.IsType<Style>(Application.Current.TryFindResource(key));

        var combo = new ComboBox { ItemsSource = new[] { "A", "B" }, SelectedIndex = 0 };
        var window = new Window { Content = combo, Width = 300, Height = 120, ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None, Left = -20000 };
        try
        {
            window.Show();
            window.UpdateLayout();
            Assert.NotNull(combo.Template.FindName("PART_Popup", combo));
            Assert.NotNull(combo.FocusVisualStyle);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public void LogKeepsPlainTextAndBoldsSectionHeaders() => RunSta(() =>
    {
        var log = new LogView();
        log.AppendText("Clean\r\n");
        log.AppendText("➤ Developer tools\n  ○ pip cache\n");
        Assert.Equal("Clean\r\n➤ Developer tools\n  ○ pip cache\n", log.Text);

        var lines = log.Document.Blocks.OfType<System.Windows.Documents.Paragraph>()
            .Select(p => p.Inlines.OfType<System.Windows.Documents.Run>().FirstOrDefault()).ToList();
        Assert.Equal(FontWeights.Normal, lines[0]!.FontWeight);
        Assert.Equal(FontWeights.Bold, lines[1]!.FontWeight);
        Assert.Equal(FontWeights.Normal, lines[2]!.FontWeight);

        log.Text = "x";
        Assert.Equal("x", log.Text);
        Assert.Single(log.Document.Blocks);
    });

    [Fact]
    public void EveryPageRendersWithItsViewModel() => RunSta(() =>
    {
        // Set DONDIA_SNAPSHOT_DIR to save each render as PNG, e.g. to diff a XAML refactor.
        var snapshotDir = Environment.GetEnvironmentVariable("DONDIA_SNAPSHOT_DIR");
        var host = new FakeHost();
        var uninstall = new UninstallViewModel(host);
        uninstall.LoadJson("""[{"id":"reg:A","name":"Alpha","size_kb":10,"size_text":"10 KB"}]""");
        var analyze = new AnalyzeViewModel(host);
        analyze.LoadJson("""{"path":"C:\\x","total_size":10,"entries":[{"name":"a","path":"C:\\x\\a","size":10,"is_dir":true}]}""");
        var purge = new PurgeViewModel(host);
        var issue = """{"path":"D:\\Documents\\project\\Library\\PackageCache\\nested","reason":"depth limit"}""";
        purge.ApplyPathsReport("{\"entries\":[\"D:\\\\\"],\"missing\":[],\"scan_issues\":[" + string.Join(",", Enumerable.Repeat(issue, 12)) + "]}");
        var status = new StatusViewModel(host);
        status.ApplyJson("""{"host":"pc","cpu":{"usage":5},"memory":{"used_percent":40},"health_score":80,"disks":[{"mount":"C:","used_percent":50}],"network":[{"name":"eth"}],"top_processes":[{"pid":1,"name":"x"}]}""");

        var pages = new List<(UserControl View, object Model)>
        {
            (new OverviewPage(), new OverviewViewModel(host)),
            (new UninstallPage(), uninstall),
            (new PurgePage(), purge),
            (new OptimizePage(), new OptimizeViewModel(host, isAdministrator: false)),
            (new AnalyzePage(), analyze),
            (new StatusPage(), status),
        };
        foreach (var (view, model) in pages)
        {
            view.DataContext = model;
            var window = new Window { Content = view, Width = 1000, Height = 700, ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None, Left = -20000 };
            window.Show();
            window.UpdateLayout();
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            if (snapshotDir != null) Snapshot(view, Path.Combine(snapshotDir, view.GetType().Name + ".png"));
            window.Close();
        }
    });

    [Fact]
    public void DiskBarRendersAt640And880() => RunSta(() =>
    {
        using var _ = new CultureScope("vi-VN");
        var snapshotDir = Environment.GetEnvironmentVariable("DONDIA_SNAPSHOT_DIR");
        const long gb = 1024L * 1024 * 1024;
        var drive = new DriveSpace("C:", 238L * gb, 37L * gb);
        var segments = new[]
        {
            new DiskSegment("Bộ nhớ đệm trình duyệt", (long)(1.20 * gb), Selected: true),
            new DiskSegment("Công cụ lập trình", (long)(0.90 * gb), Selected: true),
            new DiskSegment("Tệp tạm hệ thống", (long)(0.60 * gb), Selected: false),
            new DiskSegment("Nhật ký và báo cáo lỗi", (long)(0.45 * gb), Selected: true),
            new DiskSegment("Khác", (long)(0.12 * gb), Selected: true),
        };

        foreach (var width in new[] { 640, 880 })
        {
            var bar = new DiskBar { Drive = drive, Segments = segments };
            var host = new Border { Background = Brushes.White, Width = width, Child = bar };
            var window = new Window
            {
                Content = host,
                SizeToContent = SizeToContent.WidthAndHeight,
                ShowInTaskbar = false,
                ShowActivated = false,
                WindowStyle = WindowStyle.None,
                Left = -20000
            };
            try
            {
                window.Show();
                window.UpdateLayout();
                window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                Assert.Equal(width, bar.ActualWidth);
                Assert.Equal(72, bar.ActualHeight);
                if (snapshotDir != null)
                {
                    Directory.CreateDirectory(snapshotDir);
                    Snapshot(host, Path.Combine(snapshotDir, $"DiskBar-{width}.png"));
                }
            }
            finally
            {
                window.Close();
            }
        }
    });

    [Fact]
    public void DiskBarRoundsAllFourOuterCornersOfBothTiers() => RunSta(() =>
    {
        using var _ = new CultureScope("vi-VN");
        const int width = 640;
        const int height = 72;
        const long gb = 1024L * 1024 * 1024;
        var drive = new DriveSpace("C:", 238L * gb, 37L * gb);

        byte[] RenderPixels(IReadOnlyList<DiskSegment> segments)
        {
            var bar = new DiskBar { Drive = drive, Segments = segments, Width = width };
            var window = new Window
            {
                Content = bar,
                SizeToContent = SizeToContent.WidthAndHeight,
                ShowInTaskbar = false,
                ShowActivated = false,
                WindowStyle = WindowStyle.None,
                Left = -20000
            };
            try
            {
                window.Show();
                window.UpdateLayout();
                window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                Assert.Equal(width, bar.ActualWidth);
                Assert.Equal(height, bar.ActualHeight);

                var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(bar);
                var pixels = new byte[width * height * 4];
                bitmap.CopyPixels(pixels, width * 4, 0);
                return pixels;
            }
            finally
            {
                window.Close();
            }
        }

        static byte Alpha(byte[] pixels, int x, int y) => pixels[(y * width + x) * 4 + 3];

        static void AssertOuterCornersTransparent(byte[] pixels)
        {
            // Top bar: y = 0..17
            Assert.Equal(0, Alpha(pixels, 0, 0));
            Assert.Equal(0, Alpha(pixels, width - 1, 0));
            Assert.Equal(0, Alpha(pixels, 0, 17));
            Assert.Equal(0, Alpha(pixels, width - 1, 17));

            // Lower tier: y = 34..71
            Assert.Equal(0, Alpha(pixels, 0, 34));
            Assert.Equal(0, Alpha(pixels, width - 1, 34));
            Assert.Equal(0, Alpha(pixels, 0, 71));
            Assert.Equal(0, Alpha(pixels, width - 1, 71));
        }

        var selectedOnly = RenderPixels(new[]
        {
            new DiskSegment("Bộ nhớ đệm trình duyệt", (long)(1.20 * gb), Selected: true),
            new DiskSegment("Công cụ lập trình", (long)(0.90 * gb), Selected: true),
        });
        AssertOuterCornersTransparent(selectedOnly);
        Assert.True(Alpha(selectedOnly, 0, 9) > 0, "Top bar middle of left edge should be filled");
        Assert.True(Alpha(selectedOnly, 0, 53) > 0, "Lower tier middle of left edge should be filled");

        var unselectedEnds = RenderPixels(new[]
        {
            new DiskSegment("Tệp tạm hệ thống", (long)(0.80 * gb), Selected: false),
            new DiskSegment("Bộ nhớ đệm trình duyệt", (long)(1.20 * gb), Selected: true),
            new DiskSegment("Nhật ký và báo cáo lỗi", (long)(0.60 * gb), Selected: false),
        });
        AssertOuterCornersTransparent(unselectedEnds);
        Assert.True(Alpha(unselectedEnds, 0, 9) > 0, "Top bar middle of left edge should be filled");
        Assert.True(Enumerable.Range(40, 26).Any(y => Alpha(unselectedEnds, 0, y) > 0), "Lower tier unselected left edge should show dashed outline");
        Assert.True(Enumerable.Range(40, 26).Any(y => Alpha(unselectedEnds, width - 1, y) > 0), "Lower tier unselected right edge should show dashed outline");
    });

    [Fact]
    public void OverviewPageRendersStatesAt880And680() => RunSta(() =>
    {
        using var _ = new CultureScope("vi-VN");
        var snapshotDir = Environment.GetEnvironmentVariable("DONDIA_SNAPSHOT_DIR");
        const long gb = 1024L * 1024 * 1024;
        var drive = new DriveSpace("C:", 238L * gb, 37L * gb);

        CleanGroup[] SampleGroups() => new[]
        {
            new CleanGroup("Bộ nhớ đệm trình duyệt > Bộ nhớ đệm Chrome", "Bộ nhớ đệm trình duyệt", "Bộ nhớ đệm Chrome", (long)Math.Round(1.20 * gb), 133, false),
            new CleanGroup("Công cụ lập trình > Bộ nhớ đệm pip và gói Python", "Công cụ lập trình", "Bộ nhớ đệm pip và gói Python", (long)Math.Round(0.90 * gb), 42, false),
            new CleanGroup("Công cụ lập trình > npm cache", "Công cụ lập trình", "npm cache", 0, 0, true),
        };

        var states = new (string Name, Func<OverviewViewModel> Build)[]
        {
            ("NotScanned", () => new OverviewViewModel(new FakeHost()) { Drive = drive }),
            ("Ready-Partial", () =>
            {
                var vm = new OverviewViewModel(new FakeHost()) { Drive = drive };
                var groups = SampleGroups();
                vm.SetPreviewResult(true, null, groups);
                groups[1].IsSelected = false;
                return vm;
            }),
            ("Ready-None", () =>
            {
                var vm = new OverviewViewModel(new FakeHost()) { Drive = drive };
                vm.SetPreviewResult(true, null, SampleGroups());
                vm.SelectNoneCommand.Execute(null);
                return vm;
            }),
            ("Cleaned", () =>
            {
                var vm = new OverviewViewModel(new FakeHost(), _ => Task.CompletedTask) { Drive = drive };
                vm.SetPreviewResult(true, null, SampleGroups());
                vm.SetCleanResults(
                    new[]
                    {
                        new CleanResultRow("Bộ nhớ đệm trình duyệt", "Bộ nhớ đệm Chrome", "Đã xóa 1,20 GB", false),
                        new CleanResultRow("Công cụ lập trình", "Bộ nhớ đệm pip và gói Python", "Đã xóa 921,6 MB", false),
                        new CleanResultRow("Công cụ lập trình", "npm cache", "Đã chạy lệnh dọn của công cụ", false),
                    },
                    new[] { ("path identity unavailable", 1L) });
                vm.SetCleaned(true, (long)Math.Round(2.10 * gb));
                vm.Drive = new DriveSpace("C:", 238L * gb, 39L * gb);
                return vm;
            }),
        };

        var sizes = new[] { (Width: 880, Height: 640), (Width: 680, Height: 480) };
        foreach (var (name, build) in states)
        {
            foreach (var (width, height) in sizes)
            {
                var view = new OverviewPage { DataContext = build() };
                var host = new Border { Background = Brushes.White, Padding = new Thickness(24, 16, 24, 12), Child = view };
                var window = new Window
                {
                    Content = host,
                    Width = width,
                    Height = height,
                    ShowInTaskbar = false,
                    ShowActivated = false,
                    WindowStyle = WindowStyle.None,
                    ResizeMode = ResizeMode.NoResize,
                    Left = -20000
                };
                try
                {
                    window.Show();
                    window.UpdateLayout();
                    window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    Assert.Equal(width, host.ActualWidth);
                    Assert.Equal(height, host.ActualHeight);
                    if (snapshotDir != null)
                    {
                        Directory.CreateDirectory(snapshotDir);
                        Snapshot(host, Path.Combine(snapshotDir, $"OverviewPage-{name}-{width}x{height}.png"));
                    }
                }
                finally
                {
                    window.Close();
                }
            }
        }
    });

    [Fact]
    public void UninstallPageRendersStatesAt880And680() => RunSta(() =>
    {
        using var _ = new CultureScope("vi-VN");
        var snapshotDir = Environment.GetEnvironmentVariable("DONDIA_SNAPSHOT_DIR");
        const string sampleApps = """
            [
              {"id":"reg:A","name":"Alpha Studio Professional Edition With A Very Long Name","publisher":"Acme Software Corporation International","version":"2026.4.1","source":"Registry","size_kb":1250000,"size_text":"1,19 GB","method":"msiexec /x {12345678-90AB-CDEF-1234-567890ABCDEF}"},
              {"id":"pkg:B_1","name":"Bravo","publisher":"Contoso","version":"2.1","source":"Microsoft Store","size_kb":420000,"size_text":"410,2 MB","method":"Remove-AppxPackage"},
              {"id":"reg:C","name":"Charlie","publisher":"Example","version":"1.0","source":"Registry","size_kb":18432,"size_text":"18,0 MB","method":"uninstall.exe"}
            ]
            """;

        UninstallViewModel BaseModel()
        {
            var vm = new UninstallViewModel(new FakeHost());
            vm.LoadJson(sampleApps);
            return vm;
        }

        var states = new (string Name, Func<UninstallViewModel> Build)[]
        {
            ("None", BaseModel),
            ("Selected", () =>
            {
                var vm = BaseModel();
                vm.SelectedApp = vm.Apps[0];
                return vm;
            }),
            ("Previewed", () =>
            {
                var vm = BaseModel();
                vm.SelectedApp = vm.Apps[0];
                vm.MarkPreviewed(vm.Apps[0].Id);
                return vm;
            }),
        };

        var sizes = new[] { (Width: 880, Height: 640), (Width: 680, Height: 480) };
        foreach (var (name, build) in states)
        {
            foreach (var (width, height) in sizes)
            {
                var view = new UninstallPage { DataContext = build() };
                var host = new Border { Background = Brushes.White, Padding = new Thickness(24, 16, 24, 12), Child = view };
                var window = new Window
                {
                    Content = host,
                    Width = width,
                    Height = height,
                    ShowInTaskbar = false,
                    ShowActivated = false,
                    WindowStyle = WindowStyle.None,
                    ResizeMode = ResizeMode.NoResize,
                    Left = -20000
                };
                try
                {
                    window.Show();
                    window.UpdateLayout();
                    window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    Assert.Equal(width, host.ActualWidth);
                    Assert.Equal(height, host.ActualHeight);
                    var logBox = Assert.IsType<TextBox>(view.FindName("PreviewLogBox"));
                    Assert.True(logBox.ActualHeight >= 90d, $"UninstallPage {name} {width}x{height} PreviewLog height was {logBox.ActualHeight}");
                    if (snapshotDir != null)
                    {
                        Directory.CreateDirectory(snapshotDir);
                        Snapshot(host, Path.Combine(snapshotDir, $"UninstallPage-{name}-{width}x{height}.png"));
                    }
                }
                finally
                {
                    window.Close();
                }
            }
        }
    });

    [Fact]
    public void PurgePageRendersStatesAt880And680() => RunSta(() =>
    {
        using var _ = new CultureScope("vi-VN");
        var snapshotDir = Environment.GetEnvironmentVariable("DONDIA_SNAPSHOT_DIR");
        const long gb = 1024L * 1024 * 1024;
        var drive = new DriveSpace("D:", 500L * gb, 92L * gb);
        const string sampleProjects = """
            [
              {"path":"D:\\Documents\\Workspace\\alpha-enterprise-monorepo-frontend","display_path":"~\\Workspace\\alpha-enterprise-monorepo-frontend","total_size_kb":191488,"total_size":"187,0 MB","artifact_count":9,
               "artifacts":[
                 {"path":"D:\\Documents\\Workspace\\alpha-enterprise-monorepo-frontend\\node_modules","size_kb":80000,"size_text":"78,1 MB"},
                 {"path":"D:\\Documents\\Workspace\\alpha-enterprise-monorepo-frontend\\apps\\web\\.next","size_kb":32000,"size_text":"31,3 MB"},
                 {"path":"D:\\Documents\\Workspace\\alpha-enterprise-monorepo-frontend\\apps\\admin\\dist","size_kb":24000,"size_text":"23,4 MB"},
                 {"path":"D:\\Documents\\Workspace\\alpha-enterprise-monorepo-frontend\\packages\\ui\\dist","size_kb":18000,"size_text":"17,6 MB"},
                 {"path":"D:\\Documents\\Workspace\\alpha-enterprise-monorepo-frontend\\packages\\core\\build","size_kb":14000,"size_text":"13,7 MB"},
                 {"path":"D:\\Documents\\Workspace\\alpha-enterprise-monorepo-frontend\\.turbo","size_kb":10000,"size_text":"9,8 MB"},
                 {"path":"D:\\Documents\\Workspace\\alpha-enterprise-monorepo-frontend\\coverage","size_kb":7000,"size_text":"6,8 MB"},
                 {"path":"D:\\Documents\\Workspace\\alpha-enterprise-monorepo-frontend\\.cache","size_kb":4000,"size_text":"3,9 MB"},
                 {"path":"D:\\Documents\\Workspace\\alpha-enterprise-monorepo-frontend\\tmp","size_kb":2488,"size_text":"2,4 MB"}
               ]},
              {"path":"D:\\Documents\\Workspace\\bravo-api","display_path":"~\\Workspace\\bravo-api","total_size_kb":48000,"total_size":"46,9 MB","artifact_count":2,
               "artifacts":[
                 {"path":"D:\\Documents\\Workspace\\bravo-api\\bin","size_kb":30000,"size_text":"29,3 MB"},
                 {"path":"D:\\Documents\\Workspace\\bravo-api\\obj","size_kb":18000,"size_text":"17,6 MB"}
               ]}
            ]
            """;

        PurgeViewModel BaseModel()
        {
            var vm = new PurgeViewModel(new FakeHost(), _ => drive);
            vm.LoadJson(sampleProjects);
            return vm;
        }

        var states = new (string Name, Func<PurgeViewModel> Build)[]
        {
            ("None", BaseModel),
            ("Selected", () =>
            {
                var vm = BaseModel();
                vm.SelectedProject = vm.Projects[0];
                return vm;
            }),
            ("Previewed", () =>
            {
                var vm = BaseModel();
                vm.SelectedProject = vm.Projects[0];
                vm.MarkPreviewed(vm.Projects[0].Path, 187L * 1024 * 1024);
                return vm;
            }),
        };

        var sizes = new[] { (Width: 880, Height: 640), (Width: 680, Height: 480) };
        foreach (var (name, build) in states)
        {
            foreach (var (width, height) in sizes)
            {
                var model = build();
                var view = new PurgePage { DataContext = model };
                var host = new Border { Background = Brushes.White, Padding = new Thickness(24, 16, 24, 12), Child = view };
                var window = new Window
                {
                    Content = host,
                    Width = width,
                    Height = height,
                    ShowInTaskbar = false,
                    ShowActivated = false,
                    WindowStyle = WindowStyle.None,
                    ResizeMode = ResizeMode.NoResize,
                    Left = -20000
                };
                try
                {
                    window.Show();
                    window.UpdateLayout();
                    window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    Assert.Equal(width, host.ActualWidth);
                    Assert.Equal(height, host.ActualHeight);
                    var driveSection = Assert.IsType<Grid>(view.FindName("DriveSection"));
                    Assert.Equal(Visibility.Visible, driveSection.Visibility);
                    if (model.HasDrive) Assert.True(driveSection.ActualHeight > 0d, $"PurgePage {name} {width}x{height} should show the drive bar");
                    else Assert.Equal(0d, driveSection.ActualHeight);
                    var logBox = Assert.IsType<TextBox>(view.FindName("PreviewLogBox"));
                    Assert.True(logBox.ActualHeight >= 90d, $"PurgePage {name} {width}x{height} PreviewLog height was {logBox.ActualHeight}");
                    if (snapshotDir != null)
                    {
                        Directory.CreateDirectory(snapshotDir);
                        Snapshot(host, Path.Combine(snapshotDir, $"PurgePage-{name}-{width}x{height}.png"));
                    }
                }
                finally
                {
                    window.Close();
                }
            }
        }
    });

    [Fact]
    public void UninstallAndPurgePagesKeepPreviewLogAt680x340() => RunSta(() =>
    {
        using var _ = new CultureScope("vi-VN");
        var snapshotDir = Environment.GetEnvironmentVariable("DONDIA_SNAPSHOT_DIR");
        const long gb = 1024L * 1024 * 1024;
        var drive = new DriveSpace("D:", 500L * gb, 92L * gb);

        var uninstall = new UninstallViewModel(new FakeHost());
        uninstall.LoadJson("""
            [
              {"id":"reg:A","name":"Alpha Studio Professional","publisher":"Acme Corp","version":"2026.4","source":"Registry","size_kb":1250000,"size_text":"1,19 GB","method":"msiexec /x {12345678}"}
            ]
            """);
        uninstall.SelectedApp = uninstall.Apps[0];

        var purge = new PurgeViewModel(new FakeHost(), _ => drive);
        purge.ApplyPathsReport("""{"config":"c","entries":["D:\\Projects","D:\\Missing"],"missing":["D:\\Missing"]}""");
        purge.LoadJson("""
            [
              {"path":"D:\\Projects\\alpha-web","display_path":"~\\Projects\\alpha-web","total_size_kb":191488,"total_size":"187,0 MB","artifact_count":3,
               "artifacts":[
                 {"path":"D:\\Projects\\alpha-web\\node_modules","size_kb":150000,"size_text":"146,5 MB"},
                 {"path":"D:\\Projects\\alpha-web\\dist","size_kb":30000,"size_text":"29,3 MB"},
                 {"path":"D:\\Projects\\alpha-web\\.cache","size_kb":11488,"size_text":"11,2 MB"}
               ]}
            ]
            """);
        purge.SelectedProject = purge.Projects[0];
        Assert.True(purge.HasDrive);
        Assert.True(purge.HasPathsWarning);

        var cases = new (string SnapshotName, UserControl View, bool CheckDriveHidden)[]
        {
            ("UninstallPage-Compact-680x340.png", new UninstallPage { DataContext = uninstall }, false),
            ("PurgePage-Compact-680x340.png", new PurgePage { DataContext = purge }, true),
        };

        foreach (var (snapshotName, view, checkDriveHidden) in cases)
        {
            var host = new Border { Background = Brushes.White, Padding = new Thickness(24, 16, 24, 12), Child = view };
            var window = new Window
            {
                Content = host,
                Width = 680,
                Height = 340,
                ShowInTaskbar = false,
                ShowActivated = false,
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                Left = -20000
            };
            try
            {
                window.Show();
                window.UpdateLayout();
                window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                Assert.Equal(680d, host.ActualWidth);
                Assert.Equal(340d, host.ActualHeight);

                var logBox = Assert.IsType<TextBox>(view.FindName("PreviewLogBox"));
                Assert.True(logBox.ActualHeight >= 90d, $"{snapshotName} PreviewLog height was {logBox.ActualHeight}");

                if (checkDriveHidden)
                {
                    var driveSection = Assert.IsType<Grid>(view.FindName("DriveSection"));
                    Assert.Equal(Visibility.Collapsed, driveSection.Visibility);
                    Assert.Equal(0d, driveSection.ActualHeight);
                }

                if (snapshotDir != null)
                {
                    Directory.CreateDirectory(snapshotDir);
                    Snapshot(host, Path.Combine(snapshotDir, snapshotName));
                }
            }
            finally
            {
                window.Close();
            }
        }
    });

    [Fact]
    public void AnalyzeStatusAndOptimizePagesRenderAt880And680() => RunSta(() =>
    {
        using var _ = new CultureScope("vi-VN");
        var snapshotDir = Environment.GetEnvironmentVariable("DONDIA_SNAPSHOT_DIR");
        var sizes = new[] { (Width: 880, Height: 640), (Width: 680, Height: 480) };

        foreach (var (width, height) in sizes)
        {
            var pages = new (string Name, UserControl View, Action<UserControl> Verify)[]
            {
                ("AnalyzePage", new AnalyzePage { DataContext = BuildSampleAnalyze() }, view =>
                {
                    var grid = Assert.IsType<DataGrid>(view.FindName("EntriesGrid"));
                    Assert.True(grid.ActualHeight >= 90d, $"AnalyzePage {width}x{height} EntriesGrid height was {grid.ActualHeight}");
                }),
                ("StatusPage", new StatusPage { DataContext = BuildSampleStatus() }, view =>
                {
                    var scroll = Assert.IsType<ScrollViewer>(view.FindName("PageScroll"));
                    Assert.True(scroll.ActualHeight >= 90d, $"StatusPage {width}x{height} PageScroll height was {scroll.ActualHeight}");
                    Assert.Equal(ScrollBarVisibility.Auto, scroll.VerticalScrollBarVisibility);
                }),
                ("OptimizePage", new OptimizePage { DataContext = BuildSampleOptimize() }, view =>
                {
                    var footerSub = Assert.IsType<TextBlock>(view.FindName("FooterSubText"));
                    Assert.Equal(Visibility.Visible, footerSub.Visibility);
                    Assert.True(footerSub.ActualHeight > 0d, $"OptimizePage {width}x{height} FooterSub should be visible");
                    var scroll = Assert.IsType<ScrollViewer>(view.FindName("StepsScroll"));
                    Assert.True(scroll.ActualHeight >= 90d, $"OptimizePage {width}x{height} StepsScroll height was {scroll.ActualHeight}");
                    Assert.Equal(ScrollBarVisibility.Auto, scroll.VerticalScrollBarVisibility);
                }),
            };

            foreach (var (name, view, verify) in pages)
            {
                var host = new Border { Background = Brushes.White, Padding = new Thickness(24, 16, 24, 12), Child = view };
                var window = new Window
                {
                    Content = host,
                    Width = width,
                    Height = height,
                    ShowInTaskbar = false,
                    ShowActivated = false,
                    WindowStyle = WindowStyle.None,
                    ResizeMode = ResizeMode.NoResize,
                    Left = -20000
                };
                try
                {
                    window.Show();
                    window.UpdateLayout();
                    window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    Assert.Equal(width, host.ActualWidth);
                    Assert.Equal(height, host.ActualHeight);
                    verify(view);
                    if (snapshotDir != null)
                    {
                        Directory.CreateDirectory(snapshotDir);
                        Snapshot(host, Path.Combine(snapshotDir, $"{name}-{width}x{height}.png"));
                    }
                }
                finally
                {
                    window.Close();
                }
            }
        }
    });

    [Fact]
    public void AnalyzeStatusAndOptimizePagesFitAt680x340() => RunSta(() =>
    {
        using var _ = new CultureScope("vi-VN");
        var snapshotDir = Environment.GetEnvironmentVariable("DONDIA_SNAPSHOT_DIR");

        var cases = new (string SnapshotName, UserControl View, Action<UserControl> Verify)[]
        {
            ("AnalyzePage-Compact-680x340.png", new AnalyzePage { DataContext = BuildSampleAnalyze() }, view =>
            {
                var grid = Assert.IsType<DataGrid>(view.FindName("EntriesGrid"));
                Assert.True(grid.ActualHeight >= 90d, $"AnalyzePage 680x340 EntriesGrid height was {grid.ActualHeight}");
            }),
            ("StatusPage-Compact-680x340.png", new StatusPage { DataContext = BuildSampleStatus() }, view =>
            {
                var scroll = Assert.IsType<ScrollViewer>(view.FindName("PageScroll"));
                Assert.True(scroll.ActualHeight >= 90d, $"StatusPage 680x340 PageScroll height was {scroll.ActualHeight}");
                Assert.Equal(ScrollBarVisibility.Auto, scroll.VerticalScrollBarVisibility);
            }),
            ("OptimizePage-Compact-680x340.png", new OptimizePage { DataContext = BuildSampleOptimize() }, view =>
            {
                var footerSub = Assert.IsType<TextBlock>(view.FindName("FooterSubText"));
                Assert.Equal(Visibility.Visible, footerSub.Visibility);
                Assert.True(footerSub.ActualHeight > 0d, "OptimizePage 680x340 FooterSub should be visible");
                var scroll = Assert.IsType<ScrollViewer>(view.FindName("StepsScroll"));
                Assert.True(scroll.ActualHeight >= 90d, $"OptimizePage 680x340 StepsScroll height was {scroll.ActualHeight}");
                Assert.Equal(ScrollBarVisibility.Auto, scroll.VerticalScrollBarVisibility);
            }),
        };

        foreach (var (snapshotName, view, verify) in cases)
        {
            var host = new Border { Background = Brushes.White, Padding = new Thickness(24, 16, 24, 12), Child = view };
            var window = new Window
            {
                Content = host,
                Width = 680,
                Height = 340,
                ShowInTaskbar = false,
                ShowActivated = false,
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                Left = -20000
            };
            try
            {
                window.Show();
                window.UpdateLayout();
                window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                Assert.Equal(680d, host.ActualWidth);
                Assert.Equal(340d, host.ActualHeight);
                verify(view);
                if (snapshotDir != null)
                {
                    Directory.CreateDirectory(snapshotDir);
                    Snapshot(host, Path.Combine(snapshotDir, snapshotName));
                }
            }
            finally
            {
                window.Close();
            }
        }
    });

    private static AnalyzeViewModel BuildSampleAnalyze()
    {
        var vm = new AnalyzeViewModel(new FakeHost());
        vm.LoadQuickTargets();
        vm.LoadJson("""
            {"path":"C:\\Users\\Developer\\Documents\\LongWorkspaceFolder\\ProjectAlpha",
             "total_size":10737418240,
             "scan_status":"partial",
             "entries":[
               {"name":"node_modules-and-very-long-cached-build-artifacts-directory-name","path":"C:\\Users\\Developer\\Documents\\LongWorkspaceFolder\\ProjectAlpha\\node_modules","size":6442450944,"is_dir":true,"cleanable":true},
               {"name":"assets-high-resolution-media-and-uncompressed-video-archive","path":"C:\\Users\\Developer\\Documents\\LongWorkspaceFolder\\ProjectAlpha\\assets","size":3221225472,"is_dir":true,"cleanable":false},
               {"name":"database-production-backup-2026-12-26-full-snapshot.bak","path":"C:\\Users\\Developer\\Documents\\LongWorkspaceFolder\\ProjectAlpha\\database.bak","size":1073741824,"is_dir":false,"cleanable":false}
             ],
             "large_files":[
               {"path":"C:\\Users\\Developer\\Documents\\LongWorkspaceFolder\\ProjectAlpha\\assets\\recording-full-4k.mp4","size":2147483648}
             ]}
            """);
        return vm;
    }

    private static StatusViewModel BuildSampleStatus()
    {
        var vm = new StatusViewModel(new FakeHost());
        vm.ApplyJson("""{"host":"WORKSTATION-DEV","cpu":{"usage":42.0,"core_count":8,"logical_cpu":16},"memory":{"used_percent":74.0,"used":11811160064,"total":17179869184,"available":5368709120,"cached":1073741824},"health_score":82}""");
        vm.ApplyJson("""{"host":"WORKSTATION-DEV","cpu":{"usage":68.5,"core_count":8,"logical_cpu":16},"memory":{"used_percent":85.0,"used":14602888806,"total":17179869184,"available":2576980378,"cached":1073741824},"health_score":76}""");
        vm.ApplyJson("""
            {"host":"WORKSTATION-DEV","uptime":"4d 6h","procs":184,
             "hardware":{"model":"ThinkPad X1 Carbon Gen 12","cpu_model":"Intel Core Ultra 7 155U","os_version":"Windows 11 Pro 24H2"},
             "cpu":{"usage":92.5,"core_count":12,"logical_cpu":14},
             "memory":{"used_percent":91.2,"used":15668040695,"total":17179869184,"available":1511828489,"cached":1073741824},
             "health_score":84,"health_score_msg":"Excellent",
             "disk_io":{"read_rate":14.2,"write_rate":6.8},
             "disks":[
               {"device":"C:","mount":"C:","fstype":"NTFS","used_percent":92.5,"used":236404490240,"total":255550554112,"external":false},
               {"device":"D:","mount":"D:","fstype":"exFAT","used_percent":48.0,"used":257698037760,"total":536870912000,"external":true}
             ],
             "network":[
               {"name":"Intel Wi-Fi 6E AX211 160MHz Wireless Network Adapter","ip":"192.168.1.42","rx_rate_mbs":4.25,"tx_rate_mbs":1.10},
               {"name":"Ethernet","ip":"","rx_rate_mbs":0,"tx_rate_mbs":0}
             ],
             "top_processes":[
               {"pid":4120,"name":"devenv-enterprise-background-analyzer.exe","cpu":45.2,"memory_bytes":2415919104},
               {"pid":8812,"name":"chrome.exe","cpu":22.8,"memory_bytes":1610612736},
               {"pid":1204,"name":"dotnet.exe","cpu":14.0,"memory_bytes":805306368}
             ]}
            """);
        return vm;
    }

    private static OptimizeViewModel BuildSampleOptimize()
    {
        var vm = new OptimizeViewModel(new FakeHost(), isAdministrator: false);
        vm.CompletePreview("""
            ====================
            ⚙ System: Windows 11 Pro | RAM 16 GB
            ➤ Disk Health
              ✓ C: - Healthy
            ➤ DNS Cache
              ○ Would flush DNS cache
            ➤ Disk Optimization
              ⚠ Requires administrator privileges
            ➤ Network Optimization
              ⚠ Requires administrator privileges
            ➤ Windows Update
              Could not check Windows Update status
            ➤ Startup Programs
              12 startup programs
            Would apply 1 optimization
            Dry run complete - no changes made
            """, ok: true);
        return vm;
    }

    [Fact]
    public void PurgeSelectionKeepsListTopAndScrollsSelectedRowIntoView() => RunSta(() =>
    {
        using var _ = new CultureScope("vi-VN");
        const long gb = 1024L * 1024 * 1024;
        var drive = new DriveSpace("D:", 500L * gb, 92L * gb);
        var entries = string.Join(",", Enumerable.Range(1, 20).Select(i =>
            $$"""{"path":"D:\\Projects\\proj-{{i:D2}}","display_path":"~\\Projects\\proj-{{i:D2}}","total_size_kb":{{(25 - i) * 1000}},"artifact_count":2,"artifacts":[{"path":"D:\\Projects\\proj-{{i:D2}}\\node_modules","size_kb":{{(25 - i) * 700}}},{"path":"D:\\Projects\\proj-{{i:D2}}\\dist","size_kb":{{(25 - i) * 300}}}]}"""));

        var vm = new PurgeViewModel(new FakeHost(), _ => drive);
        vm.LoadJson("[" + entries + "]");

        var view = new PurgePage { DataContext = vm };
        var host = new Border { Background = Brushes.White, Padding = new Thickness(24, 16, 24, 12), Child = view };
        var window = new Window
        {
            Content = host,
            Width = 880,
            Height = 640,
            ShowInTaskbar = false,
            ShowActivated = false,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            Left = -20000
        };
        try
        {
            window.Show();
            window.UpdateLayout();
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);

            var projectsList = Assert.IsType<ListBox>(view.FindName("ProjectsList"));
            var driveSection = Assert.IsType<Grid>(view.FindName("DriveSection"));
            Assert.Equal(0d, driveSection.ActualHeight);

            double topBefore = projectsList.TransformToAncestor(view).Transform(new Point(0, 0)).Y;
            double heightBefore = projectsList.ActualHeight;

            ProjectItem? lastVisible = null;
            int lastVisibleIndex = -1;
            for (int i = 0; i < vm.Projects.Count; i++)
            {
                if (projectsList.ItemContainerGenerator.ContainerFromIndex(i) is not ListBoxItem container) continue;
                double y = container.TransformToAncestor(projectsList).Transform(new Point(0, 0)).Y;
                if (y >= -0.5d && y + container.ActualHeight <= projectsList.ActualHeight + 0.5d)
                {
                    lastVisible = vm.Projects[i];
                    lastVisibleIndex = i;
                }
            }

            Assert.NotNull(lastVisible);
            Assert.InRange(lastVisibleIndex, 1, vm.Projects.Count - 2);
            var beforeContainer = Assert.IsType<ListBoxItem>(projectsList.ItemContainerGenerator.ContainerFromItem(lastVisible));
            Assert.Equal(lastVisible!.Name, System.Windows.Automation.AutomationProperties.GetName(beforeContainer));

            vm.SelectedProject = lastVisible;
            window.UpdateLayout();
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            window.UpdateLayout();
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);

            Assert.True(driveSection.ActualHeight > 0d);
            Assert.True(projectsList.ActualHeight < heightBefore,
                $"Expected ProjectsList to shorten from {heightBefore:F1} when DriveSection appeared, got {projectsList.ActualHeight:F1}");

            double topAfter = projectsList.TransformToAncestor(view).Transform(new Point(0, 0)).Y;
            Assert.Equal(topBefore, topAfter, precision: 1);

            var selectedContainer = Assert.IsType<ListBoxItem>(projectsList.ItemContainerGenerator.ContainerFromItem(lastVisible));
            double itemTop = selectedContainer.TransformToAncestor(projectsList).Transform(new Point(0, 0)).Y;
            double itemBottom = itemTop + selectedContainer.ActualHeight;
            Assert.True(itemTop >= -0.5d && itemBottom <= projectsList.ActualHeight + 0.5d,
                $"Selected row [{itemTop:F1}..{itemBottom:F1}] is outside list viewport [0..{projectsList.ActualHeight:F1}]");
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public void DataGridColumnsSortByRowProperties() => RunSta(() =>
    {
        static bool IsNumeric(Type type) =>
            type == typeof(int) || type == typeof(long) || type == typeof(double) || type == typeof(float) || type == typeof(decimal);

        static void VerifyGrid(DataGrid grid, Type rowType, string[] numericHeaders)
        {
            var checkedHeaders = new List<string>();
            foreach (var column in grid.Columns)
            {
                if (column.Header is not string header || string.IsNullOrWhiteSpace(header))
                    continue;
                checkedHeaders.Add(header);
                Assert.False(string.IsNullOrWhiteSpace(column.SortMemberPath),
                    $"{rowType.Name} column '{header}' has no SortMemberPath");
                var prop = rowType.GetProperty(column.SortMemberPath, BindingFlags.Public | BindingFlags.Instance);
                Assert.NotNull(prop);
                if (numericHeaders.Contains(header, StringComparer.Ordinal))
                    Assert.True(IsNumeric(prop!.PropertyType),
                        $"{rowType.Name} column '{header}' sorts by '{column.SortMemberPath}' ({prop.PropertyType.Name}), expected numeric");
            }

            Assert.NotEmpty(checkedHeaders);
            foreach (var expected in numericHeaders)
                Assert.Contains(expected, checkedHeaders);
        }

        var analyze = new AnalyzePage();
        var entriesGrid = Assert.IsType<DataGrid>(analyze.FindName("EntriesGrid"));
        VerifyGrid(entriesGrid, typeof(AnalyzeRow), new[] { "Tỷ lệ", "Dung lượng" });

        var status = new StatusPage();
        var processesGrid = Assert.IsType<DataGrid>(status.FindName("ProcessesGrid"));
        VerifyGrid(processesGrid, typeof(ProcessRow), new[] { "PID", "CPU", "RAM" });
    });

    /// <summary>Runs body on an STA thread with the app's shared styles loaded.</summary>
    private static void RunSta(Action body)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                if (Application.Current == null)
                {
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    app.Resources.MergedDictionaries.Add(new ResourceDictionary
                    {
                        Source = new Uri("pack://application:,,,/DonDia;component/Ui/Styles.xaml")
                    });
                }
                body();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }

    private static void Snapshot(FrameworkElement view, string path)
    {
        var bitmap = new RenderTargetBitmap((int)view.ActualWidth, (int)view.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(view);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(path);
        encoder.Save(file);
    }
}
