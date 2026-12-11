using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;

namespace DonDia.Tests;

/// <summary>Records what a page asked of the window; dialogs answer with the preset values.</summary>
internal sealed class FakeHost : IAppHost
{
    public TaskGate Gate { get; } = new();
    public List<(string Message, StatusKind Kind)> Reports { get; } = new();
    public List<string> Logged { get; } = new();
    public bool ConfirmAnswer { get; set; }
    public string? Shown { get; private set; }

    public void Report(string message, StatusKind kind) => Reports.Add((message, kind));
    public bool Confirm(string message) => ConfirmAnswer;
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
}

public class PurgeViewModelTests
{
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
    private static CleanGroup[] TwoGroups() => new[]
    {
        new CleanGroup("Browser caches > Chrome Cache", "Browser caches", "Chrome Cache", 2048, 2, false),
        new CleanGroup("Developer tools > npm cache", "Developer tools", "npm cache", 0, 0, true),
    };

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
        Assert.Equal("Đã chọn 1/2 nhóm · khoảng 0 B", vm.SelectionText);
    }

    [Fact]
    public void ResultsStayUntilTheNextPreview()
    {
        var vm = new OverviewViewModel(new FakeHost());
        vm.SetCleanResults(new[] { new CleanResultRow("A", "x", "Đã xóa 1 KiB", false), new CleanResultRow("A", "y", "Giữ lại", true) },
            new[] { ("path identity unavailable", 2L) });
        Assert.True(vm.HasResults);
        Assert.Equal("Kết quả lần dọn gần nhất · 1/2 nhóm đã xử lý", vm.ResultsTitle);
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

        vm.LockApply();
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

    [Theory]
    [InlineData(0, false)]
    [InlineData(0.1, false)]
    [InlineData(40, true)]
    [InlineData(100, true)]
    public void RingArcIsEmptyOnlyNearZero(double percent, bool drawn) =>
        Assert.Equal(drawn, OverviewViewModel.Arc(percent) != null);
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
