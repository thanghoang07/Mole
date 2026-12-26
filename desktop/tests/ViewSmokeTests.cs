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
        foreach (var field in typeof(Palette).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            if (Application.Current.TryFindResource(field.Name) is SolidColorBrush xaml)
                Assert.Equal(((SolidColorBrush)field.GetValue(null)!).Color, xaml.Color);
        }

        var semantic = new[]
        {
            nameof(Palette.Canvas), nameof(Palette.Ink), nameof(Palette.InkSoft),
            nameof(Palette.Used), nameof(Palette.Reclaimable), nameof(Palette.Free),
            nameof(Palette.Action), nameof(Palette.ActionHover),
            nameof(Palette.Danger), nameof(Palette.DangerHover), nameof(Palette.Line)
        };
        foreach (var name in semantic)
        {
            var xaml = Assert.IsType<SolidColorBrush>(Application.Current.TryFindResource(name));
            var expected = (SolidColorBrush)typeof(Palette).GetField(name, BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
            Assert.Equal(expected.Color, xaml.Color);
        }

        Assert.Equal(Palette.Canvas.Color, Assert.IsType<SolidColorBrush>(Application.Current.TryFindResource("WindowBackground")).Color);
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
            var host = new Border { Background = Palette.Canvas, Width = width, Child = bar };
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
                var host = new Border { Background = Palette.Canvas, Padding = new Thickness(24, 16, 24, 12), Child = view };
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
