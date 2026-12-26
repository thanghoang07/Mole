using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace DonDia;

public sealed class PurgeViewModel : PageViewModel
{
    private readonly ScanSlot scan = new();
    private readonly Func<string, DriveSpace?> readDrive;
    private readonly PageAction previewAction;
    private readonly PageAction[] repreviewSecondary;
    private bool loaded;
    private bool loading;
    private bool listEnabled = true;
    private bool showEmpty;
    private List<ProjectItem> all = new();
    private IReadOnlyList<ProjectItem> projects = Array.Empty<ProjectItem>();
    private ProjectItem? selected;
    private string? previewedPath;
    private long? previewedBytes;
    private DriveSpace? drive;
    private IReadOnlyList<DiskSegment> segments = Array.Empty<DiskSegment>();
    private string searchText = "";
    private int sortIndex = PurgeCatalog.SortBySize;
    private string summaryCount = "Đang tìm thư mục build trong các dự án…";
    private string summarySize = "";
    private string? pathsWarning;
    private string previewLog = "Chọn dự án rồi nhấn 'Xem trước' để kiểm tra chi tiết trước khi xóa.";

    public PurgeViewModel(IAppHost host, Func<string, DriveSpace?>? readDrive = null) : base(host)
    {
        this.readDrive = readDrive ?? DriveSpace.TryRead;

        RefreshCommand = Command(() => _ = LoadAsync(forceRefresh: true), () => !loading && !Gate.IsBusy);
        PathsCommand = Command(() => _ = Host.RunLoggedAsync(ToolCommand.Paths), () => !Gate.IsBusy);
        OpenFolderCommand = Command(() => Host.OpenInExplorer(selected!.Path, selectItem: false),
            () => selected != null && Directory.Exists(selected.Path));
        PreviewCommand = Command(() => _ = RunAsync(ToolCommand.PurgePreview), () => selected != null && !Gate.IsBusy);
        ApplyCommand = Command(Apply, () => selected != null && !Gate.IsBusy && previewedPath == selected.Path);

        previewAction = new PageAction("Xem trước", PreviewCommand, ActionKind.Safe);
        repreviewSecondary = new[] { new PageAction("Xem trước lại", PreviewCommand, ActionKind.Safe) };
    }

    public RelayCommand RefreshCommand { get; }
    public override System.Windows.Input.ICommand RefreshShortcut => RefreshCommand;
    public RelayCommand PathsCommand { get; }
    public RelayCommand OpenFolderCommand { get; }
    public RelayCommand PreviewCommand { get; }
    public RelayCommand ApplyCommand { get; }

    public IReadOnlyList<ProjectItem> Projects { get => projects; private set => Set(ref projects, value); }
    public int TotalCount => all.Count;
    public bool IsLoading
    {
        get => loading;
        private set
        {
            if (!Set(ref loading, value)) return;
            RefreshCommands();
            ActionsChanged();
        }
    }
    public bool IsListEnabled { get => listEnabled; private set => Set(ref listEnabled, value); }
    public bool ShowEmptyState { get => showEmpty; private set => Set(ref showEmpty, value); }
    public string SummaryCount { get => summaryCount; private set => Set(ref summaryCount, value); }
    public string SummarySize { get => summarySize; private set => Set(ref summarySize, value); }
    public string PreviewLog { get => previewLog; private set => Set(ref previewLog, value); }
    /// <summary>Why the scan used the default folders or skipped one; null when the paths file is fine.</summary>
    public string? PathsWarning { get => pathsWarning; private set { if (Set(ref pathsWarning, value)) Raise(nameof(HasPathsWarning)); } }
    public bool HasPathsWarning => pathsWarning != null;

    public DriveSpace? Drive
    {
        get => drive;
        private set
        {
            if (!Set(ref drive, value)) return;
            Raise(nameof(HasDrive));
            Raise(nameof(IsNearlyFull));
            Raise(nameof(DriveUsedPrefix));
            Raise(nameof(DriveUsedSize));
            Raise(nameof(DriveFreeSize));
            Raise(nameof(DriveTotalSize));
            Raise(nameof(DriveUsedTooltip));
        }
    }

    public IReadOnlyList<DiskSegment> Segments
    {
        get => segments;
        private set => Set(ref segments, value);
    }

    public bool HasDrive => drive != null;
    public bool IsNearlyFull => drive?.NearlyFull == true;
    public string DriveUsedPrefix => drive == null ? "" : $"Ổ {drive.Name.TrimEnd('\\')} đang dùng ";
    public string DriveUsedSize => drive == null ? "" : Format.DriveBytes(Math.Max(0L, drive.Used));
    public string DriveFreeSize => drive == null ? "" : Format.DriveBytes(Math.Max(0L, drive.Free));
    public string DriveTotalSize => drive == null ? "" : Format.DriveBytes(Math.Max(0L, drive.Total));
    public string DriveUsedTooltip => drive == null ? "" : $"{DriveUsedPrefix}{DriveUsedSize}";

    public string SearchText { get => searchText; set { if (Set(ref searchText, value ?? "")) ApplyFilter(); } }
    public int SortIndex { get => sortIndex; set { if (Set(ref sortIndex, value)) ApplyFilter(); } }

    private bool IsSelectedPreviewed => selected != null && previewedPath == selected.Path;

    public override PageAction? PrimaryAction
    {
        get
        {
            if (selected == null) return null;
            if (!IsSelectedPreviewed) return previewAction;
            var label = previewedBytes is > 0L
                ? $"Xóa {Format.Bytes(previewedBytes.Value)}…"
                : "Xóa thư mục build…";
            return new PageAction(label, ApplyCommand, ActionKind.Danger);
        }
    }

    public override IReadOnlyList<PageAction> SecondaryActions =>
        IsSelectedPreviewed ? repreviewSecondary : Array.Empty<PageAction>();

    public override string? ActionHint => selected switch
    {
        null when loading => "Đang quét…",
        null => "Chọn một dự án ở danh sách",
        _ when IsSelectedPreviewed => $"Đã xem trước {selected.Name}",
        _ => "Xem trước không thay đổi gì trên máy"
    };

    public ProjectItem? SelectedProject
    {
        get => selected;
        set
        {
            if (!Set(ref selected, value)) return;
            Raise(nameof(DetailName));
            Raise(nameof(DetailPath));
            Raise(nameof(Artifacts));
            RefreshDrive();
            RefreshCommands();
            ActionsChanged();
            if (value != null && previewedPath != value.Path && !Gate.IsBusy)
                PreviewLog = $"Nhấn 'Xem trước' để kiểm tra chi tiết trước khi xóa {value.ArtifactCount} thư mục build của {value.Name}.";
        }
    }

    public string DetailName => selected == null ? "Chọn một dự án" : $"{selected.Name} ({selected.TotalSizeText})";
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

    internal void MarkPreviewed(string id, long? previewedBytes = null)
    {
        previewedPath = id;
        this.previewedBytes = previewedBytes is > 0L ? previewedBytes : null;
        RefreshSegments();
        RefreshCommands();
        ActionsChanged();
    }

    internal void ClearPreview()
    {
        previewedPath = null;
        previewedBytes = null;
        RefreshSegments();
        RefreshCommands();
        ActionsChanged();
    }

    private async Task LoadAsync(bool forceRefresh)
    {
        int scanId = scan.Begin();
        ClearPreview();
        IsLoading = true;
        RefreshCommands();
        ActionsChanged();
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
        ClearPreview();
        ApplyFilter();
        RefreshCommands();
        ActionsChanged();
    }

    private void ApplyFilter()
    {
        // While scanning, keep the scan message; LoadJson applies the typed filter to the finished list.
        if (loading) return;
        var list = PurgeCatalog.Filter(all, searchText, sortIndex);
        Projects = list;
        if (selected != null && !list.Contains(selected))
            SelectedProject = null;
        ShowEmptyState = list.Count == 0;
        long totalBytes = list.Sum(p => p.TotalSizeKb) * 1024L;
        SummaryCount = list.Count == all.Count
            ? $"{list.Count} dự án có thể dọn"
            : $"Hiển thị {list.Count} / {all.Count} dự án";
        SummarySize = totalBytes > 0 ? $"Có thể giải phóng {Format.Bytes(totalBytes)}" : "";
        Raise(nameof(TotalCount));
        RefreshCommands();
        ActionsChanged();
    }

    private void Apply()
    {
        if (selected is not { } proj || previewedPath != proj.Path || Gate.IsBusy) return;
        var size = previewedBytes is > 0L ? $" ({Format.Bytes(previewedBytes.Value)})" : "";
        if (!Host.Confirm($"Xóa vĩnh viễn các thư mục build{size} trong dự án '{proj.Name}'?")) return;
        _ = RunAsync(ToolCommand.PurgeApply, proj);
    }

    private async Task RunAsync(string command, ProjectItem? target = null)
    {
        var proj = target ?? selected;
        if (proj == null) return;
        bool isApply = command == ToolCommand.PurgeApply;
        if (!Gate.TryEnter(cancellable: !isApply, lockNavigation: isApply)) return;
        IsListEnabled = !isApply;
        ClearPreview();
        RefreshCommands();
        ActionsChanged();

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
            FinishRun(proj, isApply, Gate.Stopped, ok, CliOutcome.FreedBytes(resultLine));
        }
        catch (Exception ex)
        {
            FinishRun(proj, isApply, Gate.Stopped, ok: false, error: ex.Message);
        }
        finally
        {
            if (isApply) RefreshDrive();
            IsListEnabled = true;
            Gate.Exit();
        }
    }

    internal void FinishRun(ProjectItem proj, bool isApply, bool stopped, bool ok, long? freedBytes = null, string? error = null)
    {
        if (!isApply && stopped)
        {
            ClearPreview();
            PreviewLog += "Đã hủy xem trước." + Environment.NewLine;
            Host.Report("Đã hủy xem trước.", StatusKind.Info);
            return;
        }
        if (error != null)
        {
            PreviewLog += error + Environment.NewLine;
            Host.Report("Không thể hoàn tất thao tác.", StatusKind.Error);
            return;
        }
        if (!isApply && ok)
        {
            MarkPreviewed(proj.Path, freedBytes);
            Host.Report($"Đã xem trước {proj.Name}.", StatusKind.Success);
        }
        else if (isApply && ok)
        {
            ClearPreview();
            all.RemoveAll(p => p.Path == proj.Path);
            ApplyFilter();
            RefreshDrive();
            Host.DiskChanged();
            PreviewLog += Environment.NewLine + $"✓ Đã dọn sạch thư mục build của '{proj.Name}'.";
            Host.Report($"Đã dọn dự án '{proj.Name}' thành công.", StatusKind.Success);
        }
        else
        {
            Host.Report("Thao tác chưa hoàn tất. Xem chi tiết trong khung nhật ký bên phải.", StatusKind.Error);
        }
    }

    private void RefreshDrive()
    {
        Drive = selected == null ? null : readDrive(selected.Path);
        RefreshSegments();
    }

    private void RefreshSegments()
    {
        Segments = BuildSegments(selected, IsSelectedPreviewed ? previewedBytes : null);
    }

    private static IReadOnlyList<DiskSegment> BuildSegments(ProjectItem? project, long? previewedBytes)
    {
        if (project == null)
            return Array.Empty<DiskSegment>();

        var scanSegments = BuildScanSegments(project);
        if (previewedBytes is > 0L)
        {
            long scanSum = 0L;
            for (int i = 0; i < scanSegments.Count; i++)
                scanSum = AddBytes(scanSum, scanSegments[i].Bytes);
            if (previewedBytes.Value != scanSum)
                return new[] { new DiskSegment("Thư mục build", previewedBytes.Value, Selected: true) };
        }
        return scanSegments;
    }

    private static IReadOnlyList<DiskSegment> BuildScanSegments(ProjectItem project)
    {
        if (project.Artifacts.Count == 0)
            return Array.Empty<DiskSegment>();

        var ordered = project.Artifacts
            .Where(a => a.SizeKb > 0)
            .OrderByDescending(a => a.SizeKb)
            .ToList();

        if (ordered.Count == 0)
            return Array.Empty<DiskSegment>();

        if (ordered.Count <= 8)
        {
            return ordered
                .Select(a => new DiskSegment(a.RelativePath, ToBytes(a.SizeKb), Selected: true))
                .ToList();
        }

        var result = new List<DiskSegment>(8);
        for (int i = 0; i < 7; i++)
            result.Add(new DiskSegment(ordered[i].RelativePath, ToBytes(ordered[i].SizeKb), Selected: true));

        long otherBytes = 0L;
        int otherCount = ordered.Count - 7;
        for (int i = 7; i < ordered.Count; i++)
            otherBytes = AddBytes(otherBytes, ToBytes(ordered[i].SizeKb));

        result.Add(new DiskSegment($"Khác ({otherCount})", otherBytes, Selected: true));
        return result;
    }

    private static long ToBytes(long sizeKb) =>
        sizeKb <= 0 ? 0L : (sizeKb >= long.MaxValue / 1024L ? long.MaxValue : sizeKb * 1024L);

    private static long AddBytes(long current, long add) =>
        add <= 0 ? current : (add >= long.MaxValue - current ? long.MaxValue : current + add);
}
