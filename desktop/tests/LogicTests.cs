using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using Xunit;

namespace DonDia.Tests;

public class ToolCommandTests
{
    [Theory]
    [InlineData(ToolCommand.Clean, ToolCommand.CleanApply)]
    [InlineData(ToolCommand.Optimize, ToolCommand.OptimizeApply)]
    [InlineData(ToolCommand.About, ToolCommand.Remove)]
    public void ApplyForMapsStepTwo(string page, string expected) => Assert.Equal(expected, ToolCommand.ApplyFor(page));

    [Fact]
    public void DestructiveTasksAreNotCancellable()
    {
        foreach (var task in new[] { ToolCommand.CleanApply, ToolCommand.OptimizeApply, ToolCommand.UninstallApply, ToolCommand.PurgeApply, ToolCommand.Remove, ToolCommand.Update })
            Assert.False(ToolCommand.IsCancellable(task), task);
    }
}

public class CliOutcomeTests
{
    [Theory]
    [InlineData("x\nDry run complete - no changes made\n", true)]
    [InlineData("Dry run complete\nCleanup error: boom", false)]
    [InlineData("dry run complete", false)] // the shared-log check is case-sensitive
    [InlineData("", false)]
    public void PreviewSucceeded(string log, bool expected) => Assert.Equal(expected, CliOutcome.PreviewSucceeded(log));

    [Fact]
    public void OptimizePreviewIgnoresCase() => Assert.True(CliOutcome.OptimizePreviewSucceeded("DRY RUN COMPLETE"));

    [Fact]
    public void CleanupSucceededNeedsCompletionWithoutErrors()
    {
        Assert.True(CliOutcome.CleanupSucceeded("Cleanup complete"));
        Assert.False(CliOutcome.CleanupSucceeded("Cleanup complete\nCleanup error: locked"));
    }

    [Fact]
    public void SummaryLineIsTheLastMatchingLine()
    {
        var log = "Total 1 GB\nsomething\n  Space freed: 2 GB  \nbye";
        Assert.Equal("Space freed: 2 GB", CliOutcome.ExtractSummaryLine(log));
        Assert.Equal("", CliOutcome.ExtractSummaryLine("nothing here"));
    }

    [Theory]
    [InlineData("Dry run complete - no changes made\nPotential space: 1.87GB | Items: 133\nFree space: 223GB", "1.87GB, 133 mục")]
    [InlineData("Cleanup complete\n  Removed: 512MB | Items: 7", "512MB, 7 mục")]
    [InlineData("Dry run complete - no changes made\nNo significant reclaimable space detected.", null)]
    public void CleanTotals(string log, string? expected) => Assert.Equal(expected, CliOutcome.ExtractCleanTotals(log));

    [Theory]
    [InlineData("===RESULT==={\"schema_version\":1,\"status\":\"complete\",\"dry_run\":false,\"summary\":{\"size_bytes\":3221225472}}", 3221225472L)]
    [InlineData("===RESULT==={\"schema_version\":1,\"status\":\"complete\",\"summary\":{}}", null)]
    [InlineData("===RESULT==={\"schema_version\":1,\"status\":\"complete\"}", null)]
    [InlineData("===RESULT==={\"schema_version\":1,\"summary\":{\"size_bytes\":\"3221225472\"}}", null)]
    [InlineData("===RESULT==={", null)]
    [InlineData("", null)]
    public void FreedBytes(string resultLine, long? expected) => Assert.Equal(expected, CliOutcome.FreedBytes(resultLine));

    [Theory]
    [InlineData("➤ Developer tools", "Developer tools")]
    [InlineData("  ➤ Browser caches  ", "Browser caches")]
    [InlineData("\x1b[36m➤ System logs\x1b[0m", "System logs")]
    [InlineData("➤   ", null)]
    [InlineData("  ○ pip cache", null)]
    [InlineData("", null)]
    public void StepName(string line, string? expected) => Assert.Equal(expected, CliOutcome.StepName(line));
}

public class UninstallCatalogTests
{
    // ConvertTo-Json writes a one-item array as a bare object.
    private const string SingleApp = """{"id":"reg:HKLM\\X","name":"Zip","publisher":"","version":"","source":"","size_kb":0,"size_text":"","method":""}""";

    private const string ThreeApps = """
        [
          {"id":"pkg:Foo_1.0","name":"Foo","publisher":"Contoso","version":"1.0","source":"","size_kb":1000,"size_text":"1 MB","method":"Remove-AppxPackage"},
          {"id":"reg:A","name":"alpha","publisher":"Beta Corp","version":"","source":"Registry","size_kb":10,"size_text":"10 KB","method":"msiexec"},
          {"id":"","name":"No id","size_kb":5},
          {"id":"reg:B","name":"Bravo","publisher":"Acme","version":"2","source":"Registry","size_kb":500,"size_text":"500 KB","method":"setup.exe"}
        ]
        """;

    [Fact]
    public void ParsesBareObjectWithDefaults()
    {
        var app = Assert.Single(UninstallCatalog.Parse(SingleApp));
        Assert.Equal("Không rõ", app.Publisher);
        Assert.Equal("—", app.Version);
        Assert.Equal("Không rõ nhà phát hành", app.PublisherLine);
        Assert.Equal("Trình gỡ mặc định", app.Method);
        Assert.Equal(0, app.SizePercent);
        Assert.False(app.IsStore);
        Assert.Same(Palette.Canvas, app.BadgeBg);
    }

    [Fact]
    public void SkipsRowsWithoutIdAndDetectsStoreApps()
    {
        var apps = UninstallCatalog.Parse(ThreeApps);
        Assert.Equal(3, apps.Count);
        var foo = apps.Single(a => a.Name == "Foo");
        Assert.True(foo.IsStore);
        Assert.Same(Palette.Selected, foo.BadgeBg);
        Assert.Same(Palette.Action, foo.BadgeFg);
        Assert.Equal("Contoso, v1.0", foo.PublisherLine);
        Assert.Equal(100, foo.SizePercent);
        Assert.Equal(3, apps.Single(a => a.Name == "alpha").SizePercent); // floor for tiny apps
    }

    [Fact]
    public void FiltersBySourceQueryAndSorts()
    {
        var apps = UninstallCatalog.Parse(ThreeApps);
        Assert.Equal(new[] { "Foo", "Bravo", "alpha" }, UninstallCatalog.Filter(apps, "", UninstallCatalog.SourceAll, UninstallCatalog.SortBySize).Select(a => a.Name));
        Assert.Equal(new[] { "alpha", "Bravo" }, UninstallCatalog.Filter(apps, "", UninstallCatalog.SourceDesktop, UninstallCatalog.SortByName).Select(a => a.Name));
        Assert.Equal(new[] { "Foo" }, UninstallCatalog.Filter(apps, " ", UninstallCatalog.SourceStore, UninstallCatalog.SortBySize).Select(a => a.Name));
        Assert.Equal(new[] { "alpha" }, UninstallCatalog.Filter(apps, " MSIEXEC ", UninstallCatalog.SourceAll, UninstallCatalog.SortBySize).Select(a => a.Name));
        Assert.Equal(new[] { "Bravo", "alpha", "Foo" }, UninstallCatalog.Filter(apps, "", UninstallCatalog.SourceAll, UninstallCatalog.SortByPublisher).Select(a => a.Name));
    }

    [Fact]
    public void FormatsPositiveSizesAndKeepsCliTextOnlyWhenSizeKbIsZero()
    {
        using var _ = new CultureScope("vi-VN");
        var apps = UninstallCatalog.Parse("""
            [
              {"id":"reg:A","name":"Big","size_kb":846746,"size_text":"826.9MB"},
              {"id":"reg:B","name":"Huge","size_kb":177199333,"size_text":"168.99GB"},
              {"id":"reg:C","name":"ZeroWithText","size_kb":0,"size_text":"< 1 MB"},
              {"id":"reg:D","name":"MissingWithText","size_text":"42 B"},
              {"id":"reg:E","name":"ZeroEmpty","size_kb":0,"size_text":""}
            ]
            """);

        Assert.Equal(Format.Bytes(846746L * 1024L), apps[0].SizeText);
        Assert.Equal(Format.Bytes(177199333L * 1024L), apps[1].SizeText);
        Assert.Equal("< 1 MB", apps[2].SizeText);
        Assert.Equal("42 B", apps[3].SizeText);
        Assert.Equal("—", apps[4].SizeText);
    }
}

public class PurgeCatalogTests
{
    [Theory]
    [InlineData("""{"config":"c","entries":[],"missing":[]}""", "chưa có đường dẫn nào")]
    [InlineData("""{"config":"c","entries":"D:\\x","missing":"D:\\x"}""", "Không tìm thấy đường dẫn nào trong tệp đường dẫn quét (D:\\x)")]
    [InlineData("""{"config":"c","entries":["D:\\a","D:\\b"],"missing":["D:\\b"]}""", "Bỏ qua đường dẫn không tồn tại: D:\\b.")]
    public void PathsWarningExplainsAFallbackOrASkip(string json, string expected) =>
        Assert.Contains(expected, PurgeCatalog.PathsWarning(json));

    [Fact]
    public void PathsWarningIsNullWhenEveryEntryIsUsed() =>
        Assert.Null(PurgeCatalog.PathsWarning("""{"config":"c","entries":["D:\\a"],"missing":[]}"""));

    private const string Projects = """
        [
          {"path":"C:\\src\\web","display_path":"~\\src\\web","total_size_kb":2048,"total_size":"","artifact_count":2,
           "artifacts":[{"path":"C:\\src\\web\\node_modules","size_kb":48,"size_text":"48 KB"},{"path":"C:\\src\\web\\dist","size_kb":2000,"size_text":"2 MB"}]},
          {"path":"C:\\src\\api\\","display_path":"","total_size_kb":10,"total_size":"10 KB",
           "artifacts":{"path":"D:\\elsewhere\\target","size_kb":10,"size_text":"10 KB"}}
        ]
        """;

    [Fact]
    public void ParsesProjectsAndArtifacts()
    {
        var projects = PurgeCatalog.Parse(Projects);
        var web = projects[0];
        Assert.Equal("web", web.Name);
        Assert.Equal(new[] { "dist", "node_modules" }, web.Artifacts.Select(a => a.RelativePath)); // largest first
        Assert.Equal(Format.Bytes(2048 * 1024L), web.TotalSizeText);
        Assert.Equal("2 thư mục", web.CountBadge);

        var api = projects[1];
        Assert.Equal("api", api.Name);
        Assert.Equal(api.Path, api.DisplayPath);
        Assert.Equal(4, api.SizePercent); // floor
        Assert.Equal("D:\\elsewhere\\target", Assert.Single(api.Artifacts).RelativePath); // outside the project: keep full path
    }

    [Fact]
    public void FiltersByArtifactName()
    {
        var projects = PurgeCatalog.Parse(Projects);
        Assert.Equal(new[] { "web" }, PurgeCatalog.Filter(projects, "NODE_", PurgeCatalog.SortBySize).Select(p => p.Name));
        Assert.Equal(new[] { "api", "web" }, PurgeCatalog.Filter(projects, "", PurgeCatalog.SortByName).Select(p => p.Name));
    }

    [Fact]
    public void FormatsPositiveSizesAndKeepsCliTextOnlyWhenSizeKbIsZero()
    {
        using var _ = new CultureScope("vi-VN");
        var projects = PurgeCatalog.Parse("""
            [
              {"path":"D:\\src\\big","total_size_kb":846746,"total_size":"826.9MB",
               "artifacts":[
                 {"path":"D:\\src\\big\\node_modules","size_kb":846746,"size_text":"826.9MB"},
                 {"path":"D:\\src\\big\\tiny","size_kb":0,"size_text":"512 B"}
               ]},
              {"path":"D:\\src\\zero","total_size_kb":0,"total_size":"512 B",
               "artifacts":[{"path":"D:\\src\\zero\\dist","size_text":"< 1 KB"}]}
            ]
            """);

        Assert.Equal(Format.Bytes(846746L * 1024L), projects[0].TotalSizeText);
        Assert.Equal(Format.Bytes(846746L * 1024L), projects[0].Artifacts[0].SizeText);
        Assert.Equal("512 B", projects[0].Artifacts[1].SizeText);
        Assert.Equal("512 B", projects[1].TotalSizeText);
        Assert.Equal("< 1 KB", Assert.Single(projects[1].Artifacts).SizeText);
    }
}

public class BreadcrumbTests
{
    private static string Show(string path) =>
        string.Join(" > ", AnalyzeReport.Breadcrumbs(path).Select(c => c.Path == null ? c.Label : $"{c.Label}={c.Path}"));

    [Fact]
    public void SplitsAShortPath() =>
        Assert.Equal(@"C:=C:\ > Users=C:\Users > DELL=C:\Users\DELL", Show(@"C:\Users\DELL\"));

    [Fact]
    public void DriveRootIsOneCrumb() => Assert.Equal(@"D:=D:\", Show(@"D:\"));

    [Fact]
    public void DeepPathKeepsRootAndLastThree() =>
        Assert.Equal(@"C:=C:\ > … > c=C:\a\b\c > d=C:\a\b\c\d > e=C:\a\b\c\d\e", Show(@"C:\a\b\c\d\e"));

    [Theory]
    [InlineData("")]
    [InlineData("Chọn ổ đĩa hoặc thư mục")]
    [InlineData(@"C:relative")]
    public void NonRootedTextHasNoCrumbs(string text) => Assert.Empty(AnalyzeReport.Breadcrumbs(text));
}

public class AnalyzeReportTests
{
    private const string Report = """
        {"path":"C:\\data","total_size":1000,"scan_status":"partial",
         "entries":[{"name":"big","path":"C:\\data\\big","size":600,"is_dir":true,"cleanable":true},
                    {"name":"mid.bin","path":"C:\\data\\mid.bin","size":300,"is_dir":false}],
         "large_files":[{"path":"C:\\data\\big\\x.iso","size":100}]}
        """;

    [Fact]
    public void ExtractsJsonFromEitherSource()
    {
        Assert.Equal("{}", AnalyzeReport.ExtractJson("  {}\r\n", fromNativeTool: true));
        Assert.Equal("{\"b\":1}", AnalyzeReport.ExtractJson("noise\n===JSON==={\"a\":1}\n===JSON==={\"b\":1}\n", fromNativeTool: false));
        Assert.Null(AnalyzeReport.ExtractJson("no marker", fromNativeTool: false));
        Assert.False(AnalyzeReport.LooksLikeReport("[1]"));
        Assert.False(AnalyzeReport.LooksLikeReport(null));
    }

    [Fact]
    public void ParsesEntriesWithShareColours()
    {
        var r = AnalyzeReport.Parse(Report);
        Assert.Equal("C:\\data", r.RootPath);
        Assert.Equal("Quét một phần (một số mục bị hạn chế quyền)", r.StatusText);

        var big = r.Entries[0];
        Assert.True(big.IsDir);
        Assert.Same(Palette.Reclaimable, big.BarBrush);
        Assert.Equal(Visibility.Visible, big.CleanableVisibility);
        Assert.Same(Palette.Used, r.Entries[1].BarBrush);
        Assert.Equal(Visibility.Collapsed, r.Entries[1].CleanableVisibility);
        Assert.Same(Palette.Used, r.LargeFiles[0].BarBrush);
        Assert.Equal("C:\\data\\big\\x.iso", r.LargeFiles[0].Name);

        // Percentage never changes the bar colour: only cleanable uses Reclaimable.
        var byMeaning = AnalyzeReport.Parse("""
            {"path":"C:\\data","total_size":1000,"scan_status":"complete",
             "entries":[{"name":"huge-user-data","path":"C:\\data\\huge-user-data","size":950,"is_dir":true,"cleanable":false},
                        {"name":"tiny-cache","path":"C:\\data\\tiny-cache","size":50,"is_dir":true,"cleanable":true}],
             "large_files":[{"path":"C:\\data\\huge.iso","size":900}]}
            """);
        Assert.Same(Palette.Used, byMeaning.Entries[0].BarBrush);
        Assert.Same(Palette.Reclaimable, byMeaning.Entries[1].BarBrush);
        Assert.Same(Palette.Used, byMeaning.LargeFiles[0].BarBrush);
    }

    [Fact]
    public void FilterKeepsSameListWhenQueryEmpty()
    {
        var rows = AnalyzeReport.Parse(Report).Entries;
        Assert.Same(rows, AnalyzeReport.Filter(rows, "  "));
        Assert.Equal("mid.bin", Assert.Single(AnalyzeReport.Filter(rows, "MID")).Name);
    }
}

public class OptimizeReportTests
{
    private const string Preview = """
        ====================
        ⚙ System: Windows 11 | RAM 16 GB
        ➤ Disk Health
          ✓ C: - Healthy
        ➤ DNS Cache
          ○ Would flush DNS cache
        ➤ Disk Optimization
          ⚠ Requires administrator privileges
        ➤ Windows Update
          Could not check Windows Update status
        ➤ Startup Programs
          12 startup programs
        Would apply 1 optimization
        Dry run complete - no changes made
        """;

    [Fact]
    public void BuildsOneCardPerSection()
    {
        var r = OptimizeReport.Parse(Preview, isApplied: false);
        Assert.Equal("System: Windows 11 | RAM 16 GB", r.SystemLine);
        Assert.Equal("Would apply 1 optimization", r.ApplySummary);
        Assert.Equal(1, r.ReadyCount);
        Assert.Equal(1, r.AdminCount);
        Assert.Equal(
            new[] { "Ổn định", "Sẽ thực thi", "Cần quyền Admin", "Chưa kiểm tra được", "Thông tin" },
            r.Cards.Select(c => c.BadgeText));
        Assert.Equal(new[] { false, false, true, false, false }, r.Cards.Select(c => c.NeedsAdmin));
        Assert.Equal("• Sẽ làm mới bộ nhớ đệm DNS (ipconfig /flushdns).", r.Cards[1].Details);
        Assert.Equal("Phát hiện 12 ứng dụng khởi động cùng Windows.", r.Cards[4].Details);
        Assert.Equal("✓ C: — Ổn định", r.Cards[0].Details);
        Assert.Same(Palette.Selected, r.Cards[0].BadgeBg);
        Assert.Same(Palette.Action, r.Cards[0].BadgeFg);
        Assert.Same(Palette.Selected, r.Cards[1].BadgeBg);
        Assert.Same(Palette.Action, r.Cards[1].BadgeFg);
    }

    [Fact]
    public void AppliedRunMarksStepsDone()
    {
        var r = OptimizeReport.Parse("➤ DNS Cache\n  ✓ Flushed DNS cache\n", isApplied: true);
        Assert.Equal("Đã hoàn tất", Assert.Single(r.Cards).BadgeText);
        Assert.Equal(0, r.ReadyCount);
    }
}

public class StatusSnapshotTests
{
    [Fact]
    public void MissingSectionsStayNull()
    {
        var s = StatusSnapshot.Parse("""{"host":"pc","platform":"windows","health_score":65}""");
        Assert.Equal("pc", s.HostText);
        Assert.Equal("windows", s.HardwareText);
        Assert.Null(s.CpuCoresText);
        Assert.Null(s.Memory);
        Assert.Null(s.DiskIoText);
        Assert.Equal("Ổn định", s.HealthMessage);
        Assert.Same(Palette.Amber800, s.HealthBrush);
        Assert.Equal("", s.CpuWarning);
        Assert.Equal("", s.RamWarning);
        Assert.Empty(s.Disks);
    }

    [Fact]
    public void ParsesFullSample()
    {
        var json = """
            {"host":"pc","uptime":"2h","procs":120,"hardware":{"model":"XPS","cpu_model":"i7","os_version":"11"},
             "cpu":{"usage":12.34,"core_count":8,"logical_cpu":16},
             "memory":{"used_percent":50,"used":1024,"total":2048,"available":1024,"cached":0},
             "health_score":90,"health_score_msg":"Excellent",
             "disk_io":{"read_rate":1.25,"write_rate":0},
             "disks":[{"device":"","mount":"C:","fstype":"NTFS","used_percent":92,"used":9,"total":10,"external":true}],
             "network":[{"name":"eth","ip":"","rx_rate_mbs":1,"tx_rate_mbs":2}],
             "top_processes":[{"pid":4,"name":"System","cpu":150,"memory_bytes":0}]}
            """;
        var s = StatusSnapshot.Parse(json);
        Assert.Equal("pc, XPS", s.HostText);
        Assert.Equal("i7, 11", s.HardwareText);
        Assert.Equal("Hoạt động: 2h, 120 tiến trình", s.UptimeText);
        Assert.DoesNotContain("·", s.Memory!.Extra);
        Assert.DoesNotContain("·", s.DiskIoText!);
        Assert.Equal("8 nhân / 16 luồng", s.CpuCoresText);
        Assert.Equal("", s.CpuWarning);
        Assert.Equal("", s.RamWarning);
        Assert.Equal("Rất tốt", s.HealthMessage);
        Assert.Same(Palette.Action, s.HealthBrush);
        Assert.Same(Palette.Selected, s.HealthBackground);
        var disk = Assert.Single(s.Disks);
        Assert.Equal("C:", disk.Mount);
        Assert.Same(Palette.Used, disk.BarBrush);
        Assert.Equal("Sắp đầy", disk.WarningText);
        Assert.Equal(Visibility.Visible, disk.ExternalVisibility);
        Assert.Equal("Chưa có IP", Assert.Single(s.Network).Ip);
        Assert.Equal(100, Assert.Single(s.TopProcesses).CpuClamped);
    }

    [Fact]
    public void DiskCpuAndRamWarningsFollowThresholds()
    {
        var high = StatusSnapshot.Parse("""
            {"host":"pc",
             "cpu":{"usage":90.0},
             "memory":{"used_percent":90.0,"used":9,"total":10,"available":1,"cached":0},
             "disks":[
               {"mount":"C:","used_percent":92,"used":92,"total":100},
               {"mount":"D:","used_percent":90,"used":90,"total":100},
               {"mount":"E:","used_percent":50,"used":50,"total":100}
             ]}
            """);

        Assert.Equal("Cao", high.CpuWarning);
        Assert.Equal("Cao", high.RamWarning);
        Assert.Equal(3, high.Disks.Count);
        Assert.All(high.Disks, d => Assert.Same(Palette.Used, d.BarBrush));
        Assert.Equal("Sắp đầy", high.Disks[0].WarningText);
        Assert.Equal("", high.Disks[1].WarningText);
        Assert.Equal("", high.Disks[2].WarningText);

        var below = StatusSnapshot.Parse("""
            {"host":"pc",
             "cpu":{"usage":89.9},
             "memory":{"used_percent":89.9,"used":899,"total":1000,"available":101,"cached":0}}
            """);
        Assert.Equal("", below.CpuWarning);
        Assert.Equal("", below.RamWarning);
    }
}

public class JsonTests
{
    [Fact]
    public void LenientReadersDefault()
    {
        using var doc = System.Text.Json.JsonDocument.Parse("""{"s":1,"n":"x","t":true}""");
        var el = doc.RootElement;
        Assert.Equal("", el.Str("s"));
        Assert.Equal(0, el.Long("n"));
        Assert.Equal(0, el.Double("missing"));
        Assert.True(el.IsTrue("t"));
        Assert.Empty(el.ArrayOf("s"));
        Assert.Single(el.AsList());
    }

    [Theory]
    [InlineData(512, "512 B")]
    [InlineData(1536, "2 KB")]
    [InlineData(1048576, "1.0 MB")]
    [InlineData(3221225472L, "3.00 GB")]
    public void FormatsBytes(long bytes, string expected)
    {
        using var _ = new CultureScope("en-US");
        Assert.Equal(expected, Format.Bytes(bytes));
    }

    [Theory]
    [InlineData(0L, "0 B")]
    [InlineData(3221225472L, "3.00 GB")]
    [InlineData(10737418240L, "10 GB")]
    [InlineData(255550554112L, "238 GB")]
    public void FormatsDriveBytes(long bytes, string expected)
    {
        using var _ = new CultureScope("en-US");
        Assert.Equal(expected, Format.DriveBytes(bytes));
    }
}

internal sealed class CultureScope : System.IDisposable
{
    private readonly System.Globalization.CultureInfo previous = System.Globalization.CultureInfo.CurrentCulture;
    public CultureScope(string name) => System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(name);
    public void Dispose() => System.Globalization.CultureInfo.CurrentCulture = previous;
}

public class StructuredOutcomeTests
{
    [Theory]
    [InlineData("complete", true)]
    [InlineData("partial", false)]
    [InlineData("failed", false)]
    public void UsesStructuredStatusInsteadOfConsoleWording(string status, bool expected)
    {
        var log = "Dry run complete\n===RESULT==={\"schema_version\":1,\"status\":\"" + status + "\",\"dry_run\":true}";
        Assert.Equal(expected, CliOutcome.PreviewSucceeded(log));
        Assert.Equal(expected, CliOutcome.OptimizePreviewSucceeded(log));
        Assert.False(CliOutcome.CleanupSucceeded(log));
    }

    [Theory]
    [InlineData("complete", false, true)]
    [InlineData("complete", true, false)]
    [InlineData("partial", false, false)]
    public void OperationNeedsCompleteStatusForTheRequestedMode(string status, bool dryRun, bool expected)
    {
        var line = "===RESULT==={\"schema_version\":1,\"command\":\"uninstall\",\"status\":\"" + status + "\",\"dry_run\":" + (dryRun ? "true" : "false") + "}";
        Assert.Equal(expected, CliOutcome.OperationSucceeded(line, preview: false));
        Assert.False(CliOutcome.OperationSucceeded("", preview: false));
    }

    [Fact]
    public void ReadsCleanGroupsFromThePreviewResult()
    {
        var line = "===RESULT==={\"schema_version\":1,\"status\":\"complete\",\"dry_run\":true,\"summary\":{\"groups\":[" +
                   "{\"id\":\"User essentials > Error reports\",\"section\":\"User essentials\",\"label\":\"Error reports\",\"size_bytes\":2048,\"items\":3,\"owner\":false}," +
                   "{\"id\":\"Developer tools > npm cache\",\"section\":\"Developer tools\",\"label\":\"npm cache\",\"size_bytes\":0,\"items\":0,\"owner\":true}," +
                   "{\"section\":\"no id\"}]}}";
        var groups = CliOutcome.CleanGroups(line);
        Assert.Equal(2, groups.Count);
        Assert.Equal("User essentials > Error reports", groups[0].Id);
        Assert.Equal("2 KB", groups[0].SizeText);
        Assert.Equal("3 mục", groups[0].ItemsText);
        Assert.True(groups[1].Owner);
        Assert.Equal("", groups[1].SizeText);
        Assert.Equal("Dọn bằng lệnh của chính công cụ", groups[1].ItemsText);
        Assert.All(groups, g => Assert.True(g.IsSelected));
        Assert.Empty(CliOutcome.CleanGroups("===RESULT==={"));
        Assert.Empty(CliOutcome.CleanGroups(""));
    }

    [Fact]
    public void ReconcilesEachChosenGroupWithTheRealRun()
    {
        var chosen = new[]
        {
            new CleanGroup("A > full", "A", "full", 1000, 1, false),
            new CleanGroup("A > part", "A", "part", 1000, 2, false),
            new CleanGroup("A > gone", "A", "gone", 1000, 1, false),
            new CleanGroup("B > npm", "B", "npm", 0, 0, true),
            new CleanGroup("B > pip", "B", "pip", 0, 0, true),
        };
        var actual = new[]
        {
            new CleanGroup("A > full", "A", "full", 1000, 1, false),
            new CleanGroup("A > part", "A", "part", 400, 1, false),
            new CleanGroup("B > npm", "B", "npm", 2048, 0, true),
        };
        var rows = CliOutcome.ReconcileClean(chosen, actual);
        Assert.Equal(new[] { false, false, true, false, true }, rows.Select(r => r.Kept));
        Assert.Equal("Đã xóa 1000 B", rows[0].Text);
        Assert.Contains("dự kiến", rows[1].Text);
        Assert.StartsWith("Giữ lại", rows[2].Text);
        Assert.Equal("Đã dọn 2 KB", rows[3].Text);
        Assert.StartsWith("Không chạy", rows[4].Text);
    }

    [Fact]
    public void ReadsRetainedReasonsWithoutTheUsersOwnChoice()
    {
        var line = "===RESULT==={\"schema_version\":1,\"summary\":{\"retained\":{\"not selected\":9,\"path identity unavailable\":2,\"owner or safety check refused\":5}}}";
        var rows = CliOutcome.Retained(line);
        Assert.Equal(new[] { ("owner or safety check refused", 5L), ("path identity unavailable", 2L) }, rows);
        Assert.Equal("Ứng dụng sở hữu đang chạy hoặc chưa kiểm tra được", CliOutcome.DescribeRetained(rows[0].Reason));
        Assert.Equal("Bị từ chối: tree too large", CliOutcome.DescribeRetained("refused: tree too large"));
        Assert.Equal("something new", CliOutcome.DescribeRetained("something new"));
        Assert.Empty(CliOutcome.Retained("no result"));
    }

    [Fact]
    public void RejectsMalformedStructuredResultEvenWithSuccessText()
    {
        Assert.False(CliOutcome.PreviewSucceeded("Dry run complete\n===RESULT==={"));
    }

    [Fact]
    public void ShowsIncompletePurgeScanInTheExistingWarningArea()
    {
        var warning = PurgeCatalog.PathsWarning("""{"entries":["D:\\Projects"],"missing":[],"scan_issues":[{"path":"D:\\Projects","reason":"time limit"}]}""");
        Assert.Contains("D:\\Projects", warning);
        Assert.Contains("time limit", warning);
    }
}

public class PaletteTests
{
    [Theory]
    [InlineData(nameof(Palette.Ink), nameof(Palette.Canvas))]
    [InlineData(nameof(Palette.Ink), "White")]
    [InlineData(nameof(Palette.InkSoft), nameof(Palette.Canvas))]
    [InlineData(nameof(Palette.InkSoft), "White")]
    [InlineData(nameof(Palette.Action), "White")]
    [InlineData(nameof(Palette.Ink), nameof(Palette.Reclaimable))]
    [InlineData("White", nameof(Palette.Action))]
    [InlineData("White", nameof(Palette.ActionHover))]
    [InlineData("White", nameof(Palette.Danger))]
    [InlineData("White", nameof(Palette.DangerHover))]
    [InlineData(nameof(Palette.Danger), nameof(Palette.Canvas))]
    [InlineData(nameof(Palette.Amber800), nameof(Palette.Amber50))]
    [InlineData(nameof(Palette.Action), nameof(Palette.Selected))]
    [InlineData(nameof(Palette.Ink), nameof(Palette.Selected))]
    [InlineData(nameof(Palette.InkSoft), nameof(Palette.Free))]
    [InlineData(nameof(Palette.Danger), "White")]
    public void TextPairsAreReadable(string foreground, string background)
    {
        var ratio = Contrast(ColorOf(foreground), ColorOf(background));
        Assert.True(ratio >= 4.5, $"{foreground} on {background} contrast is {ratio:F2}, expected >= 4.5");
    }

    private static Color ColorOf(string name) => name == "White"
        ? Colors.White
        : ((SolidColorBrush)typeof(Palette).GetField(name, BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!).Color;

    private static double Contrast(Color a, Color b)
    {
        double l1 = Luminance(a), l2 = Luminance(b);
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }

    private static double Luminance(Color c) =>
        0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);

    private static double Linear(byte channel)
    {
        double s = channel / 255d;
        return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
    }
}

public class MenuTests
{
    [Fact]
    public void MenuPagesHaveDistinctSingleCharacterIcons()
    {
        Assert.NotEmpty(MainWindow.Tools);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tool in MainWindow.Tools)
        {
            Assert.NotNull(tool.Icon);
            Assert.Equal(1, tool.Icon.Length);
            Assert.False(char.IsWhiteSpace(tool.Icon[0]), tool.ShortTitle);
            Assert.False(char.IsSurrogate(tool.Icon[0]), tool.ShortTitle);
            Assert.True(seen.Add(tool.Icon), $"Duplicate icon for {tool.ShortTitle}");
        }
    }
}

public class ModelToStringTests
{
    [Fact]
    public void ModelsReturnVisibleNamesForScreenReaders()
    {
        var app = Assert.Single(UninstallCatalog.Parse("""{"id":"reg:A","name":"Alpha","size_kb":10}"""));
        var project = Assert.Single(PurgeCatalog.Parse("""{"path":"D:\\src\\web","total_size_kb":10,"artifacts":[{"path":"D:\\src\\web\\dist","size_kb":10}]}"""));
        var group = new CleanGroup("A > Chrome", "A", "Chrome Cache", 1024, 2, false);
        var result = new CleanResultRow("A", "Chrome Cache", "Đã xóa 1 KB", false);
        var card = new OptimizeCardItem
        {
            Icon = "x",
            Title = "Bộ nhớ đệm DNS",
            Details = "d",
            BadgeText = "Sẽ thực thi",
            BadgeBg = Palette.Selected,
            BadgeFg = Palette.Action
        };
        var analyzeRow = AnalyzeReport.Parse("""{"path":"C:\\x","total_size":10,"entries":[{"name":"cache","path":"C:\\x\\cache","size":10,"is_dir":true}]}""").Entries[0];
        var snapshot = StatusSnapshot.Parse("""
            {"host":"pc",
             "disks":[{"mount":"C:","used_percent":50,"used":5,"total":10}],
             "network":[{"name":"Ethernet","ip":"127.0.0.1"}],
             "top_processes":[{"pid":4,"name":"System","cpu":1,"memory_bytes":100}]}
            """);

        Assert.Equal("Alpha", app.ToString());
        Assert.Equal("web", project.ToString());
        Assert.Equal("dist", project.Artifacts[0].ToString());
        Assert.Equal("Chrome Cache", group.ToString());
        Assert.Equal("Chrome Cache", result.ToString());
        Assert.Equal("Bộ nhớ đệm DNS", card.ToString());
        Assert.Equal("cache", analyzeRow.ToString());
        Assert.Equal("System", snapshot.TopProcesses[0].ToString());
        Assert.Equal("C:", snapshot.Disks[0].ToString());
        Assert.Equal("Ethernet", snapshot.Network[0].ToString());
    }
}
