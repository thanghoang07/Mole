using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace DonDia.Tests;

/// <summary>Records what a page asked of the window; dialogs answer with the preset values.</summary>
internal sealed class FakeHost : IAppHost
{
    public TaskGate Gate { get; } = new();
    public List<(string Message, StatusKind Kind)> Reports { get; } = new();
    public List<string> Logged { get; } = new();
    public List<string> Confirms { get; } = new();
    public bool ConfirmAnswer { get; set; }
    public string? Shown { get; private set; }

    public void Report(string message, StatusKind kind) => Reports.Add((message, kind));
    public bool Confirm(string message)
    {
        Confirms.Add(message);
        return ConfirmAnswer;
    }
    public string? PickFolder(string title) => null;
    public void OpenInExplorer(string path, bool selectItem) { }
    public void DiskChanged() { }
    public void ShowLog(string text) => Shown = text;
    public void ToggleLog() { }
    public Task RunLoggedAsync(string command)
    {
        Logged.Add(command);
        return Task.CompletedTask;
    }
    public Task RunApplyAsync(string pageCommand) => RunLoggedAsync(ToolCommand.ApplyFor(pageCommand));
    public void RelaunchAsAdmin() { }
}

public class TaskGateTests
{
    [Fact]
    public void AllowsOneTaskAtATime()
    {
        var gate = new TaskGate();
        Assert.True(gate.TryEnter(cancellable: true, lockNavigation: false));
        Assert.False(gate.TryEnter(cancellable: false, lockNavigation: true));
        Assert.True(gate.Cancellable);
        Assert.False(gate.LocksNavigation);
        Assert.False(gate.Cancel()); // nothing attached

        gate.Exit();
        Assert.False(gate.IsBusy);
        Assert.False(gate.Cancellable);
        Assert.True(gate.TryEnter(cancellable: false, lockNavigation: true));
    }
}

public class UninstallViewModelTests
{
    private const string Apps = """
        [
          {"id":"reg:A","name":"Alpha","publisher":"Acme","version":"1","source":"Registry","size_kb":10,"size_text":"10 KB","method":"msiexec"},
          {"id":"pkg:B_1","name":"Bravo","publisher":"Contoso","version":"2","source":"","size_kb":1000,"size_text":"1 MB","method":"Remove-AppxPackage"}
        ]
        """;

    [Fact]
    public void FiltersAndSummarises()
    {
        var vm = new UninstallViewModel(new FakeHost());
        vm.LoadJson(Apps);
        Assert.Equal(2, vm.Apps.Count);
        Assert.Equal("Bravo", vm.Apps[0].Name); // largest first
        Assert.Equal("2 ứng dụng đã cài", vm.SummaryCount);

        vm.SearchText = "alp";
        Assert.Single(vm.Apps);
        Assert.Equal("Hiển thị 1 / 2 ứng dụng", vm.SummaryCount);
    }

    [Fact]
    public void TypingDuringAScanKeepsTheScanMessageAndFiltersTheResult()
    {
        var vm = new UninstallViewModel(new FakeHost());
        var isLoading = typeof(UninstallViewModel).GetProperty(nameof(UninstallViewModel.IsLoading))!;
        isLoading.SetValue(vm, true);
        var scanning = vm.SummaryCount;

        vm.SearchText = "alp";
        Assert.Equal(scanning, vm.SummaryCount);
        Assert.Empty(vm.Apps);

        isLoading.SetValue(vm, false);
        vm.LoadJson(Apps);
        Assert.Equal("Hiển thị 1 / 2 ứng dụng", vm.SummaryCount);
    }

    [Fact]
    public void ApplyStaysLockedUntilTheSelectedAppIsPreviewed()
    {
        var host = new FakeHost();
        var vm = new UninstallViewModel(host);
        vm.LoadJson(Apps);
        Assert.False(vm.PreviewCommand.CanExecute(null));

        vm.SelectedApp = vm.Apps[0];
        Assert.Equal("Bravo", vm.DetailName);
        Assert.Equal("Microsoft Store (AppX)", vm.DetailSource);
        Assert.Contains("Bravo", vm.PreviewLog);
        Assert.True(vm.PreviewCommand.CanExecute(null));
        Assert.False(vm.ApplyCommand.CanExecute(null));

        host.Gate.TryEnter(cancellable: false, lockNavigation: true);
        Assert.False(vm.PreviewCommand.CanExecute(null));
        Assert.False(vm.RefreshCommand.CanExecute(null));
    }

    [Fact]
    public void StateTableMatchesEverySelectionAndPreviewState()
    {
        var vm = new UninstallViewModel(new FakeHost());
        var isLoading = typeof(UninstallViewModel).GetProperty(nameof(UninstallViewModel.IsLoading))!;

        // Loading, nothing selected
        isLoading.SetValue(vm, true);
        Assert.Null(vm.PrimaryAction);
        Assert.Empty(vm.SecondaryActions);
        Assert.Equal("Đang quét…", vm.ActionHint);

        // Loaded, nothing selected
        isLoading.SetValue(vm, false);
        vm.LoadJson("""
            [
              {"id":"reg:A","name":"Alpha","publisher":"Acme","version":"1","source":"Registry","size_kb":10,"size_text":"10 KB","method":"msiexec"},
              {"id":"pkg:B_1","name":"Bravo","publisher":"Contoso","version":"2","source":"","size_kb":1000,"size_text":"1 MB","method":"Remove-AppxPackage"},
              {"id":"reg:Z","name":"ZeroApp","publisher":"Acme","version":"1","source":"Registry","size_kb":0,"size_text":"","method":"msiexec"}
            ]
            """);
        Assert.Null(vm.PrimaryAction);
        Assert.Empty(vm.SecondaryActions);
        Assert.Equal("Chọn một ứng dụng ở danh sách", vm.ActionHint);
        Assert.DoesNotContain("·", vm.SummarySize);
        Assert.DoesNotContain("Bước 1", vm.PreviewLog);

        // Selected, not previewed
        var alpha = vm.Apps.Single(a => a.Name == "Alpha");
        var bravo = vm.Apps.Single(a => a.Name == "Bravo");
        var zero = vm.Apps.Single(a => a.Name == "ZeroApp");
        vm.SelectedApp = alpha;
        Assert.Equal(new PageAction("Xem trước", vm.PreviewCommand, ActionKind.Safe), vm.PrimaryAction);
        Assert.Empty(vm.SecondaryActions);
        Assert.Equal("Xem trước không thay đổi gì trên máy", vm.ActionHint);
        Assert.DoesNotContain("Bước 1", vm.PreviewLog);

        // Previewed the selected item
        vm.MarkPreviewed(alpha.Id);
        Assert.Equal(new PageAction("Gỡ Alpha…", vm.ApplyCommand, ActionKind.Danger), vm.PrimaryAction);
        Assert.Same(vm.ApplyCommand, vm.PrimaryAction!.Command);
        Assert.Equal(new PageAction("Xem trước lại", vm.PreviewCommand, ActionKind.Safe), Assert.Single(vm.SecondaryActions));
        Assert.Equal("Đã xem trước Alpha", vm.ActionHint);
        Assert.True(vm.ApplyCommand.CanExecute(null));

        // Zero-size app still gets a sensible danger label
        vm.SelectedApp = zero;
        vm.MarkPreviewed(zero.Id);
        Assert.Equal(new PageAction("Gỡ ZeroApp…", vm.ApplyCommand, ActionKind.Danger), vm.PrimaryAction);

        // A late preview of Alpha after selecting Bravo leaves Bravo on "Xem trước"
        vm.SelectedApp = bravo;
        vm.MarkPreviewed(alpha.Id);
        Assert.Equal(new PageAction("Xem trước", vm.PreviewCommand, ActionKind.Safe), vm.PrimaryAction);
        Assert.Empty(vm.SecondaryActions);
        Assert.False(vm.ApplyCommand.CanExecute(null));

        // LoadJson clears preview and notifies action properties
        vm.SelectedApp = alpha;
        Assert.Equal(ActionKind.Danger, vm.PrimaryAction!.Kind);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.LoadJson(Apps);
        Assert.Contains(nameof(PageViewModel.PrimaryAction), changed);
        Assert.Contains(nameof(PageViewModel.ActionHint), changed);
        Assert.Null(vm.PrimaryAction);
        Assert.False(vm.ApplyCommand.CanExecute(null));
    }

    [Fact]
    public void ChoosingAnotherItemGoesBackToPreview()
    {
        var vm = new UninstallViewModel(new FakeHost());
        vm.LoadJson(Apps);
        var alpha = vm.Apps.Single(a => a.Name == "Alpha");
        var bravo = vm.Apps.Single(a => a.Name == "Bravo");

        vm.SelectedApp = alpha;
        vm.MarkPreviewed(alpha.Id);
        Assert.Equal(new PageAction("Gỡ Alpha…", vm.ApplyCommand, ActionKind.Danger), vm.PrimaryAction);

        vm.SelectedApp = bravo;
        Assert.Equal(new PageAction("Xem trước", vm.PreviewCommand, ActionKind.Safe), vm.PrimaryAction);
        Assert.Empty(vm.SecondaryActions);
        Assert.Equal("Xem trước không thay đổi gì trên máy", vm.ActionHint);
        Assert.False(vm.ApplyCommand.CanExecute(null));

        vm.SelectedApp = alpha;
        Assert.Equal(new PageAction("Gỡ Alpha…", vm.ApplyCommand, ActionKind.Danger), vm.PrimaryAction);
        Assert.Equal(new PageAction("Xem trước lại", vm.PreviewCommand, ActionKind.Safe), Assert.Single(vm.SecondaryActions));
        Assert.Equal("Đã xem trước Alpha", vm.ActionHint);
        Assert.True(vm.ApplyCommand.CanExecute(null));
    }
}

public class PurgeViewModelTests
{
    private const string SampleProjects = """
        [
          {"path":"D:\\src\\Alpha","display_path":"D:\\src\\Alpha","total_size_kb":191488,"total_size":"187 MB","artifact_count":2,
           "artifacts":[{"path":"D:\\src\\Alpha\\node_modules","size_kb":150000,"size_text":"146.5 MB"},{"path":"D:\\src\\Alpha\\dist","size_kb":41488,"size_text":"40.5 MB"}]},
          {"path":"D:\\src\\Bravo","display_path":"D:\\src\\Bravo","total_size_kb":1024,"total_size":"1 MB","artifact_count":1,
           "artifacts":[{"path":"D:\\src\\Bravo\\target","size_kb":1024,"size_text":"1 MB"}]},
          {"path":"D:\\src\\EmptySize","display_path":"D:\\src\\EmptySize","total_size_kb":0,"total_size":"","artifact_count":1,
           "artifacts":[{"path":"D:\\src\\EmptySize\\dist","size_kb":0,"size_text":"0 B"}]}
        ]
        """;

    [Fact]
    public void EmptyScanShowsTheEmptyState()
    {
        var vm = new PurgeViewModel(new FakeHost());
        Assert.False(vm.ShowEmptyState);
        vm.LoadJson("[]");
        Assert.True(vm.ShowEmptyState);
        Assert.Equal("0 dự án có thể dọn", vm.SummaryCount);
    }

    [Fact]
    public void PathsReportSetsOrClearsTheWarning()
    {
        var vm = new PurgeViewModel(new FakeHost());
        vm.ApplyPathsReport("""{"config":"c","entries":[],"missing":[]}""");
        Assert.True(vm.HasPathsWarning);
        vm.ApplyPathsReport("""{"config":"c","entries":["D:\\a"],"missing":[]}""");
        Assert.False(vm.HasPathsWarning);
        vm.ApplyPathsReport("not json");
        Assert.Null(vm.PathsWarning);
    }

    [Fact]
    public void PathsGoThroughTheSharedLog()
    {
        var host = new FakeHost();
        var vm = new PurgeViewModel(host);
        vm.PathsCommand.Execute(null);
        Assert.Equal(new[] { ToolCommand.Paths }, host.Logged);
    }

    [Fact]
    public void StateTableMatchesEverySelectionAndPreviewState()
    {
        using var _ = new CultureScope("vi-VN");
        var vm = new PurgeViewModel(new FakeHost(), _ => null);
        var isLoading = typeof(PurgeViewModel).GetProperty(nameof(PurgeViewModel.IsLoading))!;

        // Loading, nothing selected
        isLoading.SetValue(vm, true);
        Assert.Null(vm.PrimaryAction);
        Assert.Empty(vm.SecondaryActions);
        Assert.Equal("Đang quét…", vm.ActionHint);

        // Loaded, nothing selected
        isLoading.SetValue(vm, false);
        vm.LoadJson(SampleProjects);
        Assert.Null(vm.PrimaryAction);
        Assert.Empty(vm.SecondaryActions);
        Assert.Equal("Chọn một dự án ở danh sách", vm.ActionHint);
        Assert.DoesNotContain("·", vm.SummarySize);
        Assert.DoesNotContain("Bước 1", vm.PreviewLog);

        var alpha = vm.Projects.Single(p => p.Name == "Alpha");
        var bravo = vm.Projects.Single(p => p.Name == "Bravo");
        var zero = vm.Projects.Single(p => p.Name == "EmptySize");

        // Selected, not previewed
        vm.SelectedProject = alpha;
        Assert.Equal(new PageAction("Xem trước", vm.PreviewCommand, ActionKind.Safe), vm.PrimaryAction);
        Assert.Empty(vm.SecondaryActions);
        Assert.Equal("Xem trước không thay đổi gì trên máy", vm.ActionHint);
        Assert.DoesNotContain("Bước 1", vm.PreviewLog);

        // Previewed the selected project (187,0 MB from preview)
        vm.MarkPreviewed(alpha.Path, 187L * 1024 * 1024);
        Assert.Equal(new PageAction("Xóa 187,0 MB…", vm.ApplyCommand, ActionKind.Danger), vm.PrimaryAction);
        Assert.Same(vm.ApplyCommand, vm.PrimaryAction!.Command);
        Assert.Equal(new PageAction("Xem trước lại", vm.PreviewCommand, ActionKind.Safe), Assert.Single(vm.SecondaryActions));
        Assert.Equal("Đã xem trước Alpha", vm.ActionHint);
        Assert.True(vm.ApplyCommand.CanExecute(null));

        // Zero or absent preview size uses fallback label (never falls back to scan size)
        vm.MarkPreviewed(alpha.Path, null);
        Assert.Equal(new PageAction("Xóa thư mục build…", vm.ApplyCommand, ActionKind.Danger), vm.PrimaryAction);
        vm.SelectedProject = zero;
        vm.MarkPreviewed(zero.Path, 0L);
        Assert.Equal(new PageAction("Xóa thư mục build…", vm.ApplyCommand, ActionKind.Danger), vm.PrimaryAction);

        // Late preview of Alpha after selecting Bravo leaves Bravo on "Xem trước"
        vm.SelectedProject = bravo;
        vm.MarkPreviewed(alpha.Path, 187L * 1024 * 1024);
        Assert.Equal(new PageAction("Xem trước", vm.PreviewCommand, ActionKind.Safe), vm.PrimaryAction);
        Assert.Empty(vm.SecondaryActions);
        Assert.False(vm.ApplyCommand.CanExecute(null));

        // LoadJson clears preview and notifies action properties
        vm.SelectedProject = alpha;
        Assert.Equal(ActionKind.Danger, vm.PrimaryAction!.Kind);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.LoadJson(SampleProjects);
        Assert.Contains(nameof(PageViewModel.PrimaryAction), changed);
        Assert.Contains(nameof(PageViewModel.ActionHint), changed);
        Assert.Null(vm.PrimaryAction);
        Assert.False(vm.ApplyCommand.CanExecute(null));
    }

    [Fact]
    public void ChoosingAnotherItemGoesBackToPreview()
    {
        using var _ = new CultureScope("vi-VN");
        var vm = new PurgeViewModel(new FakeHost(), _ => null);
        vm.LoadJson(SampleProjects);
        var alpha = vm.Projects.Single(p => p.Name == "Alpha");
        var bravo = vm.Projects.Single(p => p.Name == "Bravo");

        vm.SelectedProject = alpha;
        vm.MarkPreviewed(alpha.Path, 187L * 1024 * 1024);
        Assert.Equal(new PageAction("Xóa 187,0 MB…", vm.ApplyCommand, ActionKind.Danger), vm.PrimaryAction);

        vm.SelectedProject = bravo;
        Assert.Equal(new PageAction("Xem trước", vm.PreviewCommand, ActionKind.Safe), vm.PrimaryAction);
        Assert.Empty(vm.SecondaryActions);
        Assert.Equal("Xem trước không thay đổi gì trên máy", vm.ActionHint);
        Assert.False(vm.ApplyCommand.CanExecute(null));

        vm.SelectedProject = alpha;
        Assert.Equal(new PageAction("Xóa 187,0 MB…", vm.ApplyCommand, ActionKind.Danger), vm.PrimaryAction);
        Assert.Equal(new PageAction("Xem trước lại", vm.PreviewCommand, ActionKind.Safe), Assert.Single(vm.SecondaryActions));
        Assert.Equal("Đã xem trước Alpha", vm.ActionHint);
        Assert.True(vm.ApplyCommand.CanExecute(null));
    }

    [Fact]
    public void ButtonAndConfirmDialogUsePreviewSizeNotScanSize()
    {
        using var _ = new CultureScope("vi-VN");
        var host = new FakeHost { ConfirmAnswer = false };
        var vm = new PurgeViewModel(host, _ => null);
        vm.LoadJson(SampleProjects);
        var alpha = vm.Projects.Single(p => p.Name == "Alpha"); // scan size is 187,0 MB (191488 KB)

        vm.SelectedProject = alpha;
        vm.MarkPreviewed(alpha.Path, 42L * 1024 * 1024); // preview measured 42,0 MB instead of 187,0 MB

        Assert.Equal(new PageAction("Xóa 42,0 MB…", vm.ApplyCommand, ActionKind.Danger), vm.PrimaryAction);
        vm.ApplyCommand.Execute(null);
        Assert.Equal("Xóa vĩnh viễn các thư mục build (42,0 MB) trong dự án 'Alpha'?", Assert.Single(host.Confirms));

        // When preview reports no size (null or 0), both button and dialog omit size and never fall back to scan size
        vm.MarkPreviewed(alpha.Path, null);
        Assert.Equal(new PageAction("Xóa thư mục build…", vm.ApplyCommand, ActionKind.Danger), vm.PrimaryAction);
        vm.ApplyCommand.Execute(null);
        Assert.Equal("Xóa vĩnh viễn các thư mục build trong dự án 'Alpha'?", host.Confirms[^1]);

        vm.MarkPreviewed(alpha.Path, 0L);
        Assert.Equal(new PageAction("Xóa thư mục build…", vm.ApplyCommand, ActionKind.Danger), vm.PrimaryAction);
        vm.ApplyCommand.Execute(null);
        Assert.Equal("Xóa vĩnh viễn các thư mục build trong dự án 'Alpha'?", host.Confirms[^1]);
    }

    [Fact]
    public void SelectedProjectFillsTheBar()
    {
        const long gb = 1024L * 1024 * 1024;
        var expectedDrive = new DriveSpace("D:", Total: 500L * gb, Free: 120L * gb);
        string? requestedPath = null;
        var vm = new PurgeViewModel(new FakeHost(), path =>
        {
            requestedPath = path;
            return expectedDrive;
        });

        var tenArtifacts = string.Join(",", Enumerable.Range(1, 10)
            .Select(i => $$"""{"path":"D:\\src\\Many\\dir{{i}}","size_kb":{{i * 100}},"size_text":"{{i * 100}} KB"}"""));
        var eightArtifacts = string.Join(",", Enumerable.Range(1, 8)
            .Select(i => $$"""{"path":"D:\\src\\Eight\\dir{{i}}","size_kb":{{i * 100}},"size_text":"{{i * 100}} KB"}"""));
        vm.LoadJson($$"""
            [
              {"path":"D:\\src\\Small","total_size_kb":450,"artifacts":[
                {"path":"D:\\src\\Small\\a50","size_kb":50,"size_text":"50 KB"},
                {"path":"D:\\src\\Small\\a300","size_kb":300,"size_text":"300 KB"},
                {"path":"D:\\src\\Small\\a100","size_kb":100,"size_text":"100 KB"}
              ]},
              {"path":"D:\\src\\Eight","total_size_kb":3600,"artifacts":[{{eightArtifacts}}]},
              {"path":"D:\\src\\Many","total_size_kb":5500,"artifacts":[{{tenArtifacts}}]}
            ]
            """);

        // 3 artifacts: largest first, Bytes == SizeKb * 1024, Selected == true
        var small = vm.Projects.Single(p => p.Name == "Small");
        vm.SelectedProject = small;
        Assert.Equal(small.Path, requestedPath);
        Assert.True(vm.HasDrive);
        Assert.Equal(expectedDrive, vm.Drive);
        Assert.Equal(new[]
        {
            new DiskSegment("a300", 300L * 1024, Selected: true),
            new DiskSegment("a100", 100L * 1024, Selected: true),
            new DiskSegment("a50", 50L * 1024, Selected: true),
        }, vm.Segments);

        // Exactly 8 artifacts: keeps all 8 without collapsing
        vm.SelectedProject = vm.Projects.Single(p => p.Name == "Eight");
        Assert.Equal(8, vm.Segments.Count);
        Assert.DoesNotContain(vm.Segments, s => s.Label.StartsWith("Khác", StringComparison.Ordinal));
        Assert.All(vm.Segments, s => Assert.True(s.Selected));

        // 10 artifacts (> 8): keeps 7 largest and collapses the remaining 3 into "Khác (3)"
        vm.SelectedProject = vm.Projects.Single(p => p.Name == "Many");
        Assert.Equal(8, vm.Segments.Count);
        Assert.Equal(new[]
        {
            new DiskSegment("dir10", 1000L * 1024, Selected: true),
            new DiskSegment("dir9", 900L * 1024, Selected: true),
            new DiskSegment("dir8", 800L * 1024, Selected: true),
            new DiskSegment("dir7", 700L * 1024, Selected: true),
            new DiskSegment("dir6", 600L * 1024, Selected: true),
            new DiskSegment("dir5", 500L * 1024, Selected: true),
            new DiskSegment("dir4", 400L * 1024, Selected: true),
            new DiskSegment("Khác (3)", (300L + 200L + 100L) * 1024, Selected: true),
        }, vm.Segments);
    }

    [Fact]
    public void NoDriveInfoHidesTheBar()
    {
        var vm = new PurgeViewModel(new FakeHost(), _ => null);
        vm.LoadJson(SampleProjects);

        // Nothing selected -> HasDrive is false
        Assert.False(vm.HasDrive);
        Assert.Null(vm.Drive);
        Assert.Empty(vm.Segments);

        // Selected project whose drive cannot be read (e.g. UNC share) -> HasDrive stays false, preview still works
        vm.SelectedProject = vm.Projects[0];
        Assert.False(vm.HasDrive);
        Assert.Null(vm.Drive);
        Assert.True(vm.PreviewCommand.CanExecute(null));
        Assert.Equal(new PageAction("Xem trước", vm.PreviewCommand, ActionKind.Safe), vm.PrimaryAction);

        // Local drive: HasDrive is false before selection, true when selected, false when cleared
        var local = new PurgeViewModel(new FakeHost(), _ => new DriveSpace("D:", Total: 1000, Free: 200));
        local.LoadJson(SampleProjects);
        Assert.False(local.HasDrive);
        local.SelectedProject = local.Projects[0];
        Assert.True(local.HasDrive);
        local.SelectedProject = null;
        Assert.False(local.HasDrive);
        Assert.Empty(local.Segments);

        // Zero-total drive does not throw
        var zeroDrive = new PurgeViewModel(new FakeHost(), _ => new DriveSpace("E:", Total: 0, Free: 0));
        zeroDrive.LoadJson(SampleProjects);
        zeroDrive.SelectedProject = zeroDrive.Projects[0];
        Assert.True(zeroDrive.HasDrive);
        Assert.Equal("0 B", zeroDrive.DriveTotalSize);
        Assert.Equal("0 B", zeroDrive.DriveUsedSize);
        Assert.Equal("0 B", zeroDrive.DriveFreeSize);
    }
}

public class AnalyzeViewModelTests
{
    private const string Report = """
        {"path":"C:\\data","total_size":1000,"scan_status":"partial",
         "entries":[{"name":"big","path":"C:\\data\\big","size":600,"is_dir":true},
                    {"name":"mid.bin","path":"C:\\data\\mid.bin","size":300,"is_dir":false}],
         "large_files":[{"path":"C:\\data\\big\\x.iso","size":100}]}
        """;

    [Fact]
    public void LoadsFiltersAndSwitchesTabs()
    {
        var vm = new AnalyzeViewModel(new FakeHost());
        Assert.True(vm.ShowEmptyState);
        vm.SearchText = "stale";

        vm.LoadJson(Report);
        Assert.Equal("C:\\data", vm.PathText);
        Assert.Equal("", vm.SearchText); // a new result clears the filter
        Assert.Equal(2, vm.Rows.Count);
        Assert.False(vm.ShowEmptyState);
        Assert.Equal("Thư mục & Tệp (2)", vm.EntriesTabText);
        Assert.Equal(System.Windows.FontWeights.Bold, vm.EntriesWeight);

        vm.SearchText = "mid";
        Assert.Single(vm.Rows);

        vm.SwitchTabCommand.Execute("large");
        Assert.Empty(vm.Rows); // "mid" filter still applies
        vm.SearchText = "";
        Assert.Single(vm.Rows);
        Assert.Equal(System.Windows.FontWeights.Bold, vm.LargeWeight);
    }
}

public class OptimizeViewModelTests
{
    [Fact]
    public void BannerFollowsPrivilege()
    {
        var user = new OptimizeViewModel(new FakeHost(), isAdministrator: false);
        var admin = new OptimizeViewModel(new FakeHost(), isAdministrator: true);
        Assert.True(user.CanRelaunch);
        Assert.False(admin.CanRelaunch);
        Assert.Same(Palette.Amber50, user.BannerBackground);
        Assert.Same(Palette.Emerald50, admin.BannerBackground);
    }

    [Fact]
    public void PreviewRenderSetsFooterAndCards()
    {
        var vm = new OptimizeViewModel(new FakeHost(), isAdministrator: false);
        Assert.Null(vm.LogText);
        vm.Render("➤ DNS Cache\n  ○ Would flush DNS cache\nWould apply 1 optimization\n", isApplied: false);
        Assert.Single(vm.Cards);
        Assert.Equal("Sẽ thực thi 1 tác vụ tối ưu với quyền hiện tại", vm.FooterTitle);
        Assert.False(vm.ApplyCommand.CanExecute(null)); // only a finished, successful preview unlocks it
    }
}

public class OverviewViewModelTests
{
    private const long GB = 1024L * 1024 * 1024;

    private static CleanGroup[] TwoGroups() => new[]
    {
        new CleanGroup("Browser caches > Chrome Cache", "Browser caches", "Chrome Cache", 2048, 2, false),
        new CleanGroup("Developer tools > npm cache", "Developer tools", "npm cache", 0, 0, true),
    };

    private static CleanGroup[] ThreeGroups() => new[]
    {
        new CleanGroup("Browser caches > Chrome Cache", "Browser caches", "Chrome Cache", (long)Math.Round(1.20 * GB), 10, false),
        new CleanGroup("Developer tools > pip cache", "Developer tools", "pip cache", (long)Math.Round(0.90 * GB), 5, false),
        new CleanGroup("Developer tools > npm cache", "Developer tools", "npm cache", 0, 0, true),
    };

    [Fact]
    public void StateTableMatchesEveryPhaseAndSelection()
    {
        using var _ = new CultureScope("vi-VN");
        var pendingDelays = new List<(TimeSpan Duration, TaskCompletionSource Done)>();
        var vm = new OverviewViewModel(new FakeHost(), d =>
        {
            var tcs = new TaskCompletionSource();
            pendingDelays.Add((d, tcs));
            return tcs.Task;
        });

        // NotScanned
        Assert.Equal(CleanPhase.NotScanned, vm.Phase);
        Assert.Equal(new PageAction("Quét", vm.ScanCommand, ActionKind.Safe), vm.PrimaryAction);
        Assert.Equal(new PageAction("Thư mục bảo vệ", vm.ProtectCommand, ActionKind.Safe), Assert.Single(vm.SecondaryActions));
        Assert.Equal("Quét không thay đổi gì trên máy", vm.ActionHint);
        Assert.Equal("Quét để biết có thể lấy lại bao nhiêu", vm.HeadlineText);
        Assert.Equal("", vm.HeadlineSize);

        // Ready, tick hết
        var groups = ThreeGroups();
        vm.SetPreviewResult(true, null, groups);
        Assert.Equal(CleanPhase.Ready, vm.Phase);
        Assert.Equal(new PageAction("Dọn 2,10 GB…", vm.CleanCommand, ActionKind.Danger), vm.PrimaryAction);
        Assert.Equal(new PageAction("Quét lại", vm.ScanCommand, ActionKind.Safe), Assert.Single(vm.SecondaryActions));
        Assert.Equal("Đã chọn 3/3 nhóm", vm.ActionHint);
        Assert.Equal("Có thể lấy lại", vm.HeadlineText);
        Assert.Equal("2,10 GB", vm.HeadlineSize);

        // Ready, chỉ tick Owner
        groups[0].IsSelected = false;
        groups[1].IsSelected = false;
        Assert.Equal(CleanPhase.Ready, vm.Phase);
        Assert.Equal(new PageAction("Dọn 1 nhóm…", vm.CleanCommand, ActionKind.Danger), vm.PrimaryAction);
        Assert.Same(vm.CleanCommand, vm.PrimaryAction!.Command);
        Assert.Equal(new PageAction("Quét lại", vm.ScanCommand, ActionKind.Safe), Assert.Single(vm.SecondaryActions));
        Assert.Equal("Đã chọn 1/3 nhóm", vm.ActionHint);
        Assert.Equal("Chưa ước tính được dung lượng", vm.HeadlineText);
        Assert.Equal("", vm.HeadlineSize);

        // Ready, không tick
        vm.SelectNoneCommand.Execute(null);
        Assert.Equal(CleanPhase.Ready, vm.Phase);
        Assert.Null(vm.PrimaryAction);
        Assert.Equal(new PageAction("Quét lại", vm.ScanCommand, ActionKind.Safe), Assert.Single(vm.SecondaryActions));
        Assert.Equal("Chọn ít nhất một nhóm để dọn", vm.ActionHint);
        Assert.Equal("Chưa chọn nhóm nào", vm.HeadlineText);
        Assert.Equal("", vm.HeadlineSize);

        // Empty
        vm.SetPreviewResult(true, null, Array.Empty<CleanGroup>());
        Assert.Equal(CleanPhase.Empty, vm.Phase);
        Assert.Null(vm.PrimaryAction);
        Assert.Equal(new PageAction("Quét lại", vm.ScanCommand, ActionKind.Safe), Assert.Single(vm.SecondaryActions));
        Assert.Equal("Không có mục nào cần dọn", vm.ActionHint);
        Assert.Equal("Không có mục nào cần dọn", vm.HeadlineText);
        Assert.Equal("", vm.HeadlineSize);

        // Failed
        vm.SetPreviewResult(false);
        Assert.Equal(CleanPhase.Failed, vm.Phase);
        Assert.Equal(new PageAction("Quét lại", vm.ScanCommand, ActionKind.Safe), vm.PrimaryAction);
        Assert.Empty(vm.SecondaryActions);
        Assert.Equal("Quét chưa hoàn tất. Mở nhật ký để xem lỗi", vm.ActionHint);
        Assert.Equal("Chưa quét xong", vm.HeadlineText);
        Assert.Equal("", vm.HeadlineSize);

        // Cancelled
        vm.SetCancelled();
        Assert.Equal(CleanPhase.Cancelled, vm.Phase);
        Assert.Equal(new PageAction("Quét", vm.ScanCommand, ActionKind.Safe), vm.PrimaryAction);
        Assert.Equal(new PageAction("Thư mục bảo vệ", vm.ProtectCommand, ActionKind.Safe), Assert.Single(vm.SecondaryActions));
        Assert.Equal("Đã hủy quét", vm.ActionHint);
        Assert.Equal("Quét để biết có thể lấy lại bao nhiêu", vm.HeadlineText);
        Assert.Equal("", vm.HeadlineSize);

        // Cleaned
        vm.SetPreviewResult(true, null, ThreeGroups());
        vm.SetCleaned(true, 3L * GB);
        Assert.Equal(CleanPhase.Cleaned, vm.Phase);
        Assert.Equal(new PageAction("Quét lại", vm.ScanCommand, ActionKind.Safe), vm.PrimaryAction);
        Assert.Empty(vm.SecondaryActions);
        Assert.Equal("Đã dọn xong", vm.ActionHint);
        Assert.Equal("Đã lấy lại", vm.HeadlineText);
        Assert.Equal("3,00 GB", vm.HeadlineSize);
        Assert.True(vm.IsReleased);
        Assert.True(vm.HasGroups);
        Assert.Equal(TimeSpan.FromMilliseconds(400), Assert.Single(pendingDelays).Duration);
        pendingDelays[0].Done.SetResult();
        Assert.False(vm.IsReleased);
        Assert.False(vm.HasGroups);

        // CleanFailed with bytes (immediate, no delay)
        vm.SetPreviewResult(true, null, ThreeGroups());
        vm.SetCleaned(false, 1L * GB);
        Assert.Equal(CleanPhase.CleanFailed, vm.Phase);
        Assert.Equal(new PageAction("Quét lại", vm.ScanCommand, ActionKind.Safe), vm.PrimaryAction);
        Assert.Empty(vm.SecondaryActions);
        Assert.Equal("Dọn chưa hoàn tất. Mở nhật ký để xem lỗi", vm.ActionHint);
        Assert.Equal("Đã lấy lại", vm.HeadlineText);
        Assert.Equal("1,00 GB", vm.HeadlineSize);
        Assert.False(vm.IsReleased);
        Assert.False(vm.HasGroups);
        Assert.Single(pendingDelays);

        // CleanFailed without bytes
        vm.SetCleaned(false, null);
        Assert.Equal(CleanPhase.CleanFailed, vm.Phase);
        Assert.Equal(new PageAction("Quét lại", vm.ScanCommand, ActionKind.Safe), vm.PrimaryAction);
        Assert.Empty(vm.SecondaryActions);
        Assert.Equal("Dọn chưa hoàn tất. Mở nhật ký để xem lỗi", vm.ActionHint);
        Assert.Equal("Dọn chưa hoàn tất", vm.HeadlineText);
        Assert.Equal("", vm.HeadlineSize);
    }

    [Fact]
    public void SegmentsMergeBySectionAndSelection()
    {
        var vm = new OverviewViewModel(new FakeHost());
        var groups = new[]
        {
            new CleanGroup("Browser caches > Chrome", "Browser caches", "Chrome", 1200, 10, false),
            new CleanGroup("Browser caches > Edge", "Browser caches", "Edge", 800, 5, false),
            new CleanGroup("Developer tools > npm", "Developer tools", "npm", 0, 0, true),
        };
        vm.SetPreviewResult(true, null, groups);

        var merged = Assert.Single(vm.Segments);
        Assert.Equal(new DiskSegment("Browser caches", 2000, Selected: true), merged);
        Assert.Equal("và 1 nhóm chưa ước tính được", vm.UnsizedText);

        groups[1].IsSelected = false;
        Assert.Equal(2, vm.Segments.Count);
        Assert.Contains(new DiskSegment("Browser caches", 1200, Selected: true), vm.Segments);
        Assert.Contains(new DiskSegment("Browser caches", 800, Selected: false), vm.Segments);
        Assert.DoesNotContain(vm.Segments, s => s.Label == "Developer tools");
        Assert.Equal("và 1 nhóm chưa ước tính được", vm.UnsizedText);
    }

    [Fact]
    public void EditingTheProtectListNeedsANewScan()
    {
        var vm = new OverviewViewModel(new FakeHost());
        vm.SetPreviewResult(true, null, TwoGroups());
        Assert.Equal(CleanPhase.Ready, vm.Phase);
        Assert.True(vm.HasGroups);

        vm.BeginRun(ToolCommand.Protect);
        Assert.Equal(CleanPhase.NotScanned, vm.Phase);
        Assert.False(vm.HasGroups);
        Assert.Empty(vm.Segments);
        Assert.False(vm.CleanCommand.CanExecute(null));
    }

    [Fact]
    public void CleaningKeepsTheGroupsUntilItEnds()
    {
        var vm = new OverviewViewModel(new FakeHost());
        vm.SetPreviewResult(true, null, TwoGroups());
        Assert.True(vm.CleanCommand.CanExecute(null));

        vm.BeginRun(ToolCommand.CleanApply);
        Assert.Equal(CleanPhase.Cleaning, vm.Phase);
        Assert.True(vm.HasGroups);
        Assert.False(vm.CleanCommand.CanExecute(null));
        Assert.Null(vm.PrimaryAction);
    }

    [Fact]
    public void AScanStartedDuringTheReleaseKeepsItsState()
    {
        var tcs = new TaskCompletionSource();
        TimeSpan? waited = null;
        var fakeDrive = new DriveSpace("Z:", Total: 1, Free: 0);
        var vm = new OverviewViewModel(new FakeHost(), d =>
        {
            waited = d;
            return tcs.Task;
        }) { Drive = fakeDrive };

        vm.SetPreviewResult(true, null, TwoGroups());
        Assert.Equal(fakeDrive, vm.Drive);
        vm.SetCleaned(true, 1024);
        Assert.Equal(TimeSpan.FromMilliseconds(400), waited);
        Assert.True(vm.IsReleased);
        Assert.Equal(fakeDrive, vm.Drive);

        vm.BeginRun(ToolCommand.Clean);
        Assert.Equal(CleanPhase.Scanning, vm.Phase);
        Assert.False(vm.IsReleased);
        Assert.Null(vm.PrimaryAction);
        Assert.NotEqual(fakeDrive, vm.Drive);

        tcs.SetResult();
        Assert.Equal(CleanPhase.Scanning, vm.Phase);
        Assert.False(vm.IsReleased);
    }

    [Fact]
    public void OwnerOnlyCleanupWithZeroBytesHidesSize()
    {
        using var _ = new CultureScope("vi-VN");
        var tcs = new TaskCompletionSource();
        var vm = new OverviewViewModel(new FakeHost(), _ => tcs.Task);
        var groups = ThreeGroups();
        vm.SetPreviewResult(true, null, groups);
        groups[0].IsSelected = false;
        groups[1].IsSelected = false;

        vm.SetCleaned(true, 0L);
        Assert.Equal(CleanPhase.Cleaned, vm.Phase);
        Assert.Equal("Đã dọn xong", vm.HeadlineText);
        Assert.Equal("", vm.HeadlineSize);
        Assert.Equal("", vm.UnsizedText);

        tcs.SetResult();
        Assert.Equal("Đã dọn xong", vm.HeadlineText);
        Assert.Equal("", vm.HeadlineSize);
        Assert.Equal("", vm.UnsizedText);

        var failGroups = ThreeGroups();
        vm.SetPreviewResult(true, null, failGroups);
        failGroups[0].IsSelected = false;
        failGroups[1].IsSelected = false;
        vm.SetCleaned(false, 0L);
        Assert.Equal(CleanPhase.CleanFailed, vm.Phase);
        Assert.Equal("Dọn chưa hoàn tất", vm.HeadlineText);
        Assert.Equal("", vm.HeadlineSize);
        Assert.Equal("", vm.UnsizedText);
    }

    [Fact]
    public void MixedCleanupKeepsUnsizedNoteAfterRelease()
    {
        using var _ = new CultureScope("vi-VN");
        var tcs = new TaskCompletionSource();
        var vm = new OverviewViewModel(new FakeHost(), _ => tcs.Task);
        vm.SetPreviewResult(true, null, ThreeGroups());

        vm.SetCleaned(true, 3L * GB);
        Assert.Equal("Đã lấy lại", vm.HeadlineText);
        Assert.Equal("3,00 GB", vm.HeadlineSize);
        Assert.Equal("và 1 nhóm không đo được dung lượng", vm.UnsizedText);

        tcs.SetResult();
        Assert.False(vm.HasGroups);
        Assert.Equal("Đã lấy lại", vm.HeadlineText);
        Assert.Equal("3,00 GB", vm.HeadlineSize);
        Assert.Equal("và 1 nhóm không đo được dung lượng", vm.UnsizedText);

        vm.SetPreviewResult(true, null, ThreeGroups());
        vm.SetCleaned(false, 1L * GB);
        Assert.Equal("Đã lấy lại", vm.HeadlineText);
        Assert.Equal("1,00 GB", vm.HeadlineSize);
        Assert.Equal("và 1 nhóm không đo được dung lượng", vm.UnsizedText);

        vm.BeginRun(ToolCommand.Clean);
        Assert.Equal("", vm.UnsizedText);
    }

    [Fact]
    public void UnownedCleanupWithZeroBytesShowsZero()
    {
        using var _ = new CultureScope("vi-VN");
        var vm = new OverviewViewModel(new FakeHost(), _ => Task.CompletedTask);
        var groups = ThreeGroups();
        vm.SetPreviewResult(true, null, groups);
        groups[2].IsSelected = false;

        vm.SetCleaned(true, 0L);
        Assert.Equal("Đã lấy lại", vm.HeadlineText);
        Assert.Equal("0 B", vm.HeadlineSize);
        Assert.Equal("", vm.UnsizedText);
    }

    [Fact]
    public void StepTwoNeedsAtLeastOneCheckedGroup()
    {
        var vm = new OverviewViewModel(new FakeHost());
        var groups = TwoGroups();
        vm.SetPreviewResult(true, null, groups);
        Assert.True(vm.HasGroups);
        Assert.Equal(new[] { groups[0].Id, groups[1].Id }, vm.SelectedIds);

        vm.SelectNoneCommand.Execute(null);
        Assert.False(vm.CleanCommand.CanExecute(null));
        Assert.Empty(vm.SelectedIds);

        groups[1].IsSelected = true;
        Assert.True(vm.CleanCommand.CanExecute(null));
        Assert.Equal(new[] { groups[1].Id }, vm.SelectedIds);
        Assert.Equal("Đã chọn 1/2 nhóm", vm.SelectionText);
    }

    [Fact]
    public void ResultsStayUntilTheNextPreview()
    {
        var vm = new OverviewViewModel(new FakeHost());
        vm.SetCleanResults(new[] { new CleanResultRow("A", "x", "Đã xóa 1 KB", false), new CleanResultRow("A", "y", "Giữ lại", true) },
            new[] { ("path identity unavailable", 2L) });
        Assert.True(vm.HasResults);
        Assert.Equal("Kết quả lần dọn gần nhất: 1/2 nhóm đã xử lý", vm.ResultsTitle);
        Assert.Contains("Không xác định được đường dẫn: 2 lần", vm.RetainedText);
        vm.SetPreviewResult(null);
        Assert.True(vm.HasResults);
        vm.SetPreviewResult(true, null, TwoGroups());
        Assert.False(vm.HasResults);
        Assert.Equal("", vm.RetainedText);
    }

    [Fact]
    public void AFailedOrClearedPreviewDropsItsGroups()
    {
        var vm = new OverviewViewModel(new FakeHost());
        vm.SetPreviewResult(true, null, TwoGroups());
        vm.SetPreviewResult(false, null, TwoGroups());
        Assert.False(vm.HasGroups);
        vm.SetPreviewResult(true, null, TwoGroups());
        vm.SetPreviewResult(null);
        Assert.False(vm.HasGroups);
    }

    [Fact]
    public void StepTwoUnlocksOnlyAfterASuccessfulPreview()
    {
        var host = new FakeHost();
        var vm = new OverviewViewModel(host);
        Assert.False(vm.CleanCommand.CanExecute(null));

        vm.SetPreviewResult(true, null, TwoGroups());
        Assert.True(vm.CleanCommand.CanExecute(null));
        host.Gate.TryEnter(cancellable: true, lockNavigation: true);
        Assert.False(vm.CleanCommand.CanExecute(null));
        host.Gate.Exit();

        vm.BeginRun(ToolCommand.Clean);
        Assert.False(vm.CleanCommand.CanExecute(null));

        vm.SetPreviewResult(true, null, TwoGroups());
        vm.Activate(); // revisiting the page relocks step 2
        Assert.False(vm.CleanCommand.CanExecute(null));
        Assert.Equal(("Sẵn sàng.", StatusKind.Ready), host.Reports[^1]);
    }

    [Fact]
    public void CleanRunsApplyThroughTheHost()
    {
        var host = new FakeHost();
        var vm = new OverviewViewModel(host);
        vm.SetPreviewResult(true, null, TwoGroups());
        vm.CleanCommand.Execute(null);
        Assert.Equal(new[] { ToolCommand.CleanApply }, host.Logged);
    }
}

public class StatusViewModelTests
{
    [Fact]
    public void AppliesSamplesAndSkipsMalformedOnes()
    {
        using var _ = new CultureScope("en-US");
        var vm = new StatusViewModel(new FakeHost());
        vm.ApplyJson("""{"host":"pc","cpu":{"usage":12.34,"core_count":8,"logical_cpu":16},"memory":{"used_percent":50},"health_score":90}""");
        Assert.Equal("12.3%", vm.CpuText);
        Assert.Equal(new[] { 12.34 }, vm.CpuHistory);

        vm.ApplyJson("{not json");
        Assert.Single(vm.CpuHistory);
    }

    [Fact]
    public void PauseToggles()
    {
        var host = new FakeHost();
        var vm = new StatusViewModel(host);
        Assert.Equal("Tạm dừng", vm.PauseLabel);
        vm.PauseCommand.Execute(null);
        Assert.Equal("Tiếp tục", vm.PauseLabel);
        Assert.Equal("Tạm dừng", vm.LiveLabel);
        Assert.Equal(StatusKind.Info, host.Reports[^1].Kind);
    }
}

public class SparklineTests
{
    [Fact]
    public void SinglePointIsAFlatLineAndManyAreRightAligned()
    {
        var flat = Sparkline.Build(new[] { 50d }, 100, 40);
        Assert.Equal(2, flat.Count);
        Assert.Equal(flat[0].Y, flat[1].Y);

        var two = Sparkline.Build(new[] { 0d, 100d }, 290, 40);
        Assert.Equal(290, two[1].X);
        Assert.Equal(38, two[0].Y);
        Assert.Equal(2, two[1].Y);
    }
}
