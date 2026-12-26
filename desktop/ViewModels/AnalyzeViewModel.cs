using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace DonDia;

public sealed class AnalyzeViewModel : PageViewModel
{
    private const string EntriesMode = "entries";
    private const string LargeMode = "large";

    private readonly ScanSlot scan = new();
    private readonly Stack<string> history = new();
    private readonly PageAction[] browseSecondary;
    private bool loading;
    private string? rootPath;
    private List<AnalyzeRow> entries = new();
    private List<AnalyzeRow> largeFiles = new();
    private string mode = EntriesMode;
    private bool modeChosen;
    private bool canBack, canUp, canOpen;
    private bool showEmpty = true;
    private string searchText = "";
    private IReadOnlyList<AnalyzeRow> rows = Array.Empty<AnalyzeRow>();
    private IReadOnlyList<QuickTargetItem> quickTargets = Array.Empty<QuickTargetItem>();
    private IReadOnlyList<Crumb> breadcrumbs = Array.Empty<Crumb>();
    private string pathText = "Chọn ổ đĩa hoặc thư mục ở trên để bắt đầu phân tích";
    private string metaText = "Nhấn đúp vào thư mục để đi sâu, nhấn đúp tệp để mở trong Explorer";

    public AnalyzeViewModel(IAppHost host) : base(host)
    {
        QuickTargetCommand = Command(p => { if (p is string path && Directory.Exists(path)) _ = ScanAsync(path, pushHistory: true); });
        BrowseCommand = Command(Browse);
        BackCommand = Command(Back, () => canBack);
        UpCommand = Command(Up, () => canUp);
        CancelCommand = Command(Cancel);
        OpenCommand = Command(OpenInExplorer, () => canOpen);
        SwitchTabCommand = Command(p => { if (p is string tag) SwitchMode(tag); });
        NavigateCommand = Command(p => { if (p is string path && Directory.Exists(path) && !SamePath(path, rootPath)) _ = ScanAsync(path, pushHistory: true); });

        browseSecondary = new[] { new PageAction("Chọn thư mục…", BrowseCommand, ActionKind.Safe) };
    }

    public RelayCommand QuickTargetCommand { get; }
    public RelayCommand BrowseCommand { get; }
    public RelayCommand BackCommand { get; }
    public RelayCommand UpCommand { get; }
    public RelayCommand CancelCommand { get; }
    public RelayCommand OpenCommand { get; }
    public RelayCommand SwitchTabCommand { get; }
    public RelayCommand NavigateCommand { get; }
    public override System.Windows.Input.ICommand? CancelShortcut => loading ? CancelCommand : null;
    public override IReadOnlyList<PageAction> SecondaryActions => browseSecondary;

    public IReadOnlyList<QuickTargetItem> QuickTargets { get => quickTargets; private set => Set(ref quickTargets, value); }
    public IReadOnlyList<AnalyzeRow> Rows { get => rows; private set => Set(ref rows, value); }
    public AnalyzeRow? SelectedRow { get; set; }
    public string? RootPath => rootPath;
    public bool IsLoading { get => loading; private set => Set(ref loading, value); }
    public bool ShowEmptyState { get => showEmpty; private set => Set(ref showEmpty, value); }
    public string PathText
    {
        get => pathText;
        private set
        {
            if (!Set(ref pathText, value)) return;
            breadcrumbs = AnalyzeReport.Breadcrumbs(value);
            Raise(nameof(Breadcrumbs));
            Raise(nameof(HasBreadcrumbs));
        }
    }
    /// <summary>The path as clickable parts; the plain PathText shows while it is a prompt, not a path.</summary>
    public IReadOnlyList<Crumb> Breadcrumbs => breadcrumbs;
    public bool HasBreadcrumbs => breadcrumbs.Count > 0;
    public string MetaText { get => metaText; private set => Set(ref metaText, value); }
    public string SearchText { get => searchText; set { if (Set(ref searchText, value ?? "")) RefreshRows(); } }

    public string EntriesTabText => $"Thư mục & Tệp ({entries.Count})";
    public string LargeTabText => $"Tệp lớn nhất ({largeFiles.Count})";
    // Before the first refresh both tabs keep the button style's own weight.
    public FontWeight EntriesWeight => !modeChosen ? FontWeights.Medium : mode == EntriesMode ? FontWeights.Bold : FontWeights.Normal;
    public FontWeight LargeWeight => !modeChosen ? FontWeights.Medium : mode == LargeMode ? FontWeights.Bold : FontWeights.Normal;

    protected override void OnActivated()
    {
        if (loading) Host.Report("Đang phân tích dung lượng… (có thể chuyển tab tự do)", StatusKind.Busy);
        else if (!string.IsNullOrEmpty(rootPath)) Host.Report($"Đang xem phân tích: {rootPath}", StatusKind.Ready);
        else Host.Report("Chọn một ổ đĩa hoặc thư mục ở trên để phân tích.", StatusKind.Ready);
    }

    public override void Shutdown() => StopScan();

    public void LoadQuickTargets()
    {
        var items = new List<QuickTargetItem>();
        try
        {
            foreach (var d in DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType is DriveType.Fixed or DriveType.Removable).Take(6))
                items.Add(new QuickTargetItem { Label = $"Ổ {d.Name.TrimEnd('\\')}", TargetPath = d.RootDirectory.FullName });
        }
        catch { }

        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var folders = new (string Label, string Path)[]
        {
            ("Downloads", Path.Combine(profile, "Downloads")),
            ("Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),
            ("Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)),
            ("AppData", Path.Combine(profile, "AppData"))
        };
        foreach (var (label, path) in folders)
        {
            if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path))
                items.Add(new QuickTargetItem { Label = label, TargetPath = path });
        }
        QuickTargets = items;
    }

    /// <summary>Double-click: a folder drills down, a file is shown in Explorer.</summary>
    public void Open(AnalyzeRow? row)
    {
        if (row == null || string.IsNullOrWhiteSpace(row.FullPath)) return;
        if (row.IsDir && Directory.Exists(row.FullPath)) _ = ScanAsync(row.FullPath, pushHistory: true);
        else Host.OpenInExplorer(row.FullPath, selectItem: true);
    }

    private void Browse()
    {
        var folder = Host.PickFolder("Chọn thư mục hoặc ổ đĩa cần phân tích");
        if (folder != null && Directory.Exists(folder)) _ = ScanAsync(folder, pushHistory: true);
    }

    private void Back()
    {
        if (history.Count > 0) _ = ScanAsync(history.Pop(), pushHistory: false);
    }

    private void Up()
    {
        if (string.IsNullOrWhiteSpace(rootPath)) return;
        var parent = Directory.GetParent(rootPath.TrimEnd('\\', '/'));
        if (parent != null && parent.Exists) _ = ScanAsync(parent.FullName, pushHistory: true);
    }

    private void Cancel()
    {
        StopScan();
        MetaText = "Đã hủy quét.";
        ReportIfActive("Đã hủy phân tích dung lượng.", StatusKind.Info);
    }

    private void OpenInExplorer()
    {
        if (SelectedRow is { } row && !string.IsNullOrWhiteSpace(row.FullPath))
        {
            Host.OpenInExplorer(row.FullPath, selectItem: !row.IsDir);
            return;
        }
        if (!string.IsNullOrWhiteSpace(rootPath) && Directory.Exists(rootPath))
            Host.OpenInExplorer(rootPath, selectItem: false);
    }

    private static bool SamePath(string a, string? b) =>
        b != null && string.Equals(a.TrimEnd('\\', '/'), b.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    private void StopScan()
    {
        scan.Stop();
        IsLoading = false;
    }

    private void SetNavigation(bool back, bool up, bool open)
    {
        canBack = back;
        canUp = up;
        canOpen = open;
        RefreshCommands();
    }

    private async Task ScanAsync(string folder, bool pushHistory)
    {
        if (pushHistory && !string.IsNullOrWhiteSpace(rootPath) &&
            !string.Equals(rootPath, folder, StringComparison.OrdinalIgnoreCase))
        {
            history.Push(rootPath);
        }

        StopScan();
        int scanId = scan.Begin();
        IsLoading = true;
        ShowEmptyState = false;
        PathText = folder;
        MetaText = "Đang quét dung lượng thư mục… (có thể chuyển tab tự do)";
        _ = ShowElapsedAsync(() => loading && scan.IsCurrent(scanId),
            elapsed => MetaText = $"Đang quét dung lượng thư mục… {elapsed} (có thể chuyển tab tự do)");
        SetNavigation(history.Count > 0, Directory.GetParent(folder.TrimEnd('\\', '/')) != null, Directory.Exists(folder));
        ReportIfActive($"Đang phân tích {folder}… (có thể chuyển tab tự do)", StatusKind.Busy);

        try
        {
            var analyzeExe = MoleProcess.FindNativeTool("analyze.exe");
            bool directExe = analyzeExe != null;
            ProcessStartInfo start;
            if (directExe)
            {
                start = MoleProcess.Native(analyzeExe!, "--json");
                start.Environment["MO_ANALYZE_PATH"] = folder;
            }
            else
            {
                start = MoleProcess.Bridge(ToolCommand.Analyze, folder);
            }

            var process = MoleProcess.Start(start, "Không thể khởi chạy công cụ phân tích.");
            if (!scan.Attach(scanId, process)) return;

            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            var stdout = await stdoutTask;
            var errors = await stderrTask;
            if (!scan.IsCurrent(scanId)) return;

            var json = AnalyzeReport.ExtractJson(stdout, fromNativeTool: directExe);
            if (process.ExitCode == 0 && AnalyzeReport.LooksLikeReport(json))
            {
                // The scan is over before the empty state is decided.
                IsLoading = false;
                LoadJson(json!);
                ReportIfActive($"Đã phân tích xong: {rootPath}", StatusKind.Ready);
            }
            else
            {
                MetaText = string.IsNullOrWhiteSpace(errors) ? "Không đọc được kết quả phân tích." : errors.Trim();
                ReportIfActive("Phân tích dung lượng chưa hoàn tất.", StatusKind.Error);
            }
        }
        catch (Exception ex)
        {
            if (scan.IsCurrent(scanId))
            {
                MetaText = ex.Message;
                ReportIfActive("Lỗi khi phân tích dung lượng.", StatusKind.Error);
            }
        }
        finally
        {
            if (scan.IsCurrent(scanId))
            {
                scan.Complete(scanId);
                IsLoading = false;
            }
        }
    }

    internal void LoadJson(string json)
    {
        var report = AnalyzeReport.Parse(json);
        rootPath = report.RootPath;
        PathText = rootPath;
        MetaText = $"Tổng dung lượng: {Format.Bytes(report.TotalSize)}, {report.StatusText}";
        bool hasRoot = !string.IsNullOrWhiteSpace(rootPath);
        SetNavigation(history.Count > 0,
            hasRoot && Directory.GetParent(rootPath.TrimEnd('\\', '/')) != null,
            hasRoot && Directory.Exists(rootPath));

        entries = report.Entries;
        largeFiles = report.LargeFiles;
        mode = EntriesMode;
        searchText = "";
        Raise(nameof(SearchText));
        RefreshRows();
    }

    private void SwitchMode(string tag)
    {
        mode = tag;
        RefreshRows();
    }

    private void RefreshRows()
    {
        modeChosen = true;
        Rows = AnalyzeReport.Filter(mode == LargeMode ? largeFiles : entries, searchText);
        Raise(nameof(EntriesTabText));
        Raise(nameof(LargeTabText));
        Raise(nameof(EntriesWeight));
        Raise(nameof(LargeWeight));
        ShowEmptyState = string.IsNullOrEmpty(rootPath) && !loading;
    }
}
