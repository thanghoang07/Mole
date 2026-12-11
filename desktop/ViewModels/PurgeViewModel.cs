using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace DonDia;

public sealed class PurgeViewModel : PageViewModel
{
    private readonly ScanSlot scan = new();
    private bool loaded;
    private bool loading;
    private bool listEnabled = true;
    private bool showEmpty;
    private List<ProjectItem> all = new();
    private IReadOnlyList<ProjectItem> projects = Array.Empty<ProjectItem>();
    private ProjectItem? selected;
    private string? previewedPath;
    private string searchText = "";
    private int sortIndex = PurgeCatalog.SortBySize;
    private string summaryCount = "Đang tìm thư mục build trong các dự án…";
    private string summarySize = "";
    private string? pathsWarning;
    private string previewLog = "Chọn dự án rồi nhấn 'Bước 1 · Xem trước' để kiểm tra chi tiết trước khi xóa.";

    public PurgeViewModel(IAppHost host) : base(host)
    {
        RefreshCommand = Command(() => _ = LoadAsync(forceRefresh: true), () => !loading && !Gate.IsBusy);
        PathsCommand = Command(() => _ = Host.RunLoggedAsync(ToolCommand.Paths), () => !Gate.IsBusy);
        OpenFolderCommand = Command(() => Host.OpenInExplorer(selected!.Path, selectItem: false),
            () => selected != null && Directory.Exists(selected.Path));
        PreviewCommand = Command(() => _ = RunAsync(ToolCommand.PurgePreview), () => selected != null && !Gate.IsBusy);
        ApplyCommand = Command(Apply, () => selected != null && !Gate.IsBusy && previewedPath == selected.Path);
    }

    public RelayCommand RefreshCommand { get; }
    public override System.Windows.Input.ICommand RefreshShortcut => RefreshCommand;
    public RelayCommand PathsCommand { get; }
    public RelayCommand OpenFolderCommand { get; }
    public RelayCommand PreviewCommand { get; }
    public RelayCommand ApplyCommand { get; }

    public IReadOnlyList<ProjectItem> Projects { get => projects; private set => Set(ref projects, value); }
    public int TotalCount => all.Count;
    public bool IsLoading { get => loading; private set { if (Set(ref loading, value)) RefreshCommands(); } }
    public bool IsListEnabled { get => listEnabled; private set => Set(ref listEnabled, value); }
    public bool ShowEmptyState { get => showEmpty; private set => Set(ref showEmpty, value); }
    public string SummaryCount { get => summaryCount; private set => Set(ref summaryCount, value); }
    public string SummarySize { get => summarySize; private set => Set(ref summarySize, value); }
    public string PreviewLog { get => previewLog; private set => Set(ref previewLog, value); }
    /// <summary>Why the scan used the default folders or skipped one; null when the paths file is fine.</summary>
    public string? PathsWarning { get => pathsWarning; private set { if (Set(ref pathsWarning, value)) Raise(nameof(HasPathsWarning)); } }
    public bool HasPathsWarning => pathsWarning != null;

    public string SearchText { get => searchText; set { if (Set(ref searchText, value ?? "")) ApplyFilter(); } }
    public int SortIndex { get => sortIndex; set { if (Set(ref sortIndex, value)) ApplyFilter(); } }

    public ProjectItem? SelectedProject
    {
        get => selected;
        set
        {
            if (!Set(ref selected, value)) return;
            Raise(nameof(DetailName));
            Raise(nameof(DetailPath));
            Raise(nameof(Artifacts));
            RefreshCommands();
            if (value != null && previewedPath != value.Path && !Gate.IsBusy)
                PreviewLog = $"Nhấn 'Bước 1 · Xem trước' để kiểm tra chi tiết trước khi xóa {value.ArtifactCount} thư mục build của {value.Name}.";
        }
    }

    public string DetailName => selected == null ? "Chọn một dự án" : $"{selected.Name}  ({selected.TotalSizeText})";
    public string DetailPath => selected?.Path ?? "Nhấp vào dự án bên trái để xem các thư mục build/cache sẽ bị xóa.";
    public IReadOnlyList<ArtifactItem>? Artifacts => selected?.Artifacts;

    protected override void OnActivated()
    {
        if (!loaded && !loading) _ = LoadAsync(forceRefresh: false);
        else if (loading) Host.Report("Đang quét thư mục build trong các dự án… (có thể chuyển tab tự do)", StatusKind.Busy);
        else Host.Report($"Đã sẵn sàng ({all.Count} dự án).", StatusKind.Ready);
    }

    public override void Shutdown()
    {
        scan.Stop();
        IsLoading = false;
    }

    private async Task LoadAsync(bool forceRefresh)
    {
        int scanId = scan.Begin();
        IsLoading = true;
        ShowEmptyState = false;
        PathsWarning = null;
        if (forceRefresh || !loaded)
        {
            SummaryCount = "Đang quét thư mục build trong các dự án…";
            SummarySize = "";
            _ = ShowElapsedAsync(() => loading && scan.IsCurrent(scanId),
                elapsed => SummaryCount = $"Đang quét thư mục build trong các dự án… {elapsed}");
        }
        ReportIfActive("Đang quét thư mục build trong các dự án… (có thể chuyển tab tự do)", StatusKind.Busy);

        try
        {
            var process = MoleProcess.Start(MoleProcess.Bridge(ToolCommand.PurgeList));
            if (!scan.Attach(scanId, process)) return;

            string? json = null;
            var errors = await MoleProcess.PumpAsync(process, line =>
            {
                if (line.StartsWith(MoleProcess.JsonMarker, StringComparison.Ordinal))
                    json = line.Substring(MoleProcess.JsonMarker.Length);
                else if (line.StartsWith(MoleProcess.PathsMarker, StringComparison.Ordinal))
                    ApplyPathsReport(line.Substring(MoleProcess.PathsMarker.Length));
            }, () => scan.IsCurrent(scanId));
            if (!scan.IsCurrent(scanId)) return;

            if (process.ExitCode == 0 && !string.IsNullOrWhiteSpace(json))
            {
                // The scan is over before the empty state is decided.
                IsLoading = false;
                LoadJson(json);
                loaded = true;
                ReportIfActive($"Đã tìm thấy {all.Count} dự án có thể dọn.", StatusKind.Ready);
            }
            else
            {
                SummaryCount = "Không thể quét danh sách dự án.";
                SummarySize = string.IsNullOrWhiteSpace(errors) ? "" : errors.Trim();
                ReportIfActive("Không thể quét danh sách dự án.", StatusKind.Error);
            }
        }
        catch (Exception ex)
        {
            if (scan.IsCurrent(scanId))
            {
                SummaryCount = "Lỗi khi quét dự án.";
                SummarySize = ex.Message;
                ReportIfActive("Lỗi khi quét dự án.", StatusKind.Error);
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

    internal void ApplyPathsReport(string json)
    {
        try { PathsWarning = PurgeCatalog.PathsWarning(json); }
        catch (System.Text.Json.JsonException) { PathsWarning = null; }
    }

    internal void LoadJson(string json)
    {
        all = PurgeCatalog.Parse(json);
        previewedPath = null;
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        // While scanning, keep the scan message; LoadJson applies the typed filter to the finished list.
        if (loading) return;
        var list = PurgeCatalog.Filter(all, searchText, sortIndex);
        Projects = list;
        ShowEmptyState = list.Count == 0;
        long totalBytes = list.Sum(p => p.TotalSizeKb) * 1024L;
        SummaryCount = list.Count == all.Count
            ? $"{list.Count} dự án có thể dọn"
            : $"Hiển thị {list.Count} / {all.Count} dự án";
        SummarySize = totalBytes > 0 ? $"·  Có thể giải phóng {Format.Bytes(totalBytes)}" : "";
        Raise(nameof(TotalCount));
    }

    private void Apply()
    {
        if (selected is not { } proj) return;
        if (!Host.Confirm($"Xóa vĩnh viễn {proj.ArtifactCount} thư mục build ({proj.TotalSizeText}) trong dự án '{proj.Name}'?")) return;
        _ = RunAsync(ToolCommand.PurgeApply);
    }

    private async Task RunAsync(string command)
    {
        if (selected is not { } proj) return;
        bool isApply = command == ToolCommand.PurgeApply;
        if (!Gate.TryEnter(cancellable: !isApply, lockNavigation: isApply)) return;
        IsListEnabled = !isApply;

        PreviewLog = (isApply ? $"Đang xóa thư mục build của {proj.Name}…" : $"Đang xem trước dọn dự án {proj.Name}…") + Environment.NewLine;
        Host.Report(isApply ? $"Đang dọn dự án {proj.Name}…" : $"Đang xem trước {proj.Name}…", StatusKind.Busy);

        try
        {
            using var process = MoleProcess.Start(MoleProcess.Bridge(command, proj.Path));
            Gate.Attach(process);

            string resultLine = "";
            var errors = await MoleProcess.PumpAsync(process,
                line => {
                    if (line.StartsWith("===RESULT===", StringComparison.Ordinal)) resultLine = line;
                    else PreviewLog += MoleProcess.StripAnsi(line) + Environment.NewLine;
                });
            if (!string.IsNullOrWhiteSpace(errors)) PreviewLog += errors + Environment.NewLine;

            bool ok = !Gate.Stopped && process.ExitCode == 0 && string.IsNullOrWhiteSpace(errors);
            ok &= CliOutcome.OperationSucceeded(resultLine, preview: !isApply);
            if (!isApply && ok)
            {
                previewedPath = proj.Path;
                Host.Report($"Đã xem trước '{proj.Name}'. Bạn có thể bấm Bước 2 · Xóa thư mục build.", StatusKind.Success);
            }
            else if (isApply && ok)
            {
                previewedPath = null;
                all.RemoveAll(p => p.Path == proj.Path);
                ApplyFilter();
                Host.DiskChanged();
                PreviewLog += Environment.NewLine + $"✓ Đã dọn sạch thư mục build của '{proj.Name}'.";
                Host.Report($"Đã dọn dự án '{proj.Name}' thành công.", StatusKind.Success);
            }
            else
            {
                Host.Report("Thao tác chưa hoàn tất. Xem chi tiết trong khung nhật ký bên phải.", StatusKind.Error);
            }
        }
        catch (Exception ex)
        {
            PreviewLog += ex.Message + Environment.NewLine;
            Host.Report("Không thể hoàn tất thao tác.", StatusKind.Error);
        }
        finally
        {
            IsListEnabled = true;
            Gate.Exit();
        }
    }
}
