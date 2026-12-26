using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Data;

namespace DonDia;

internal enum CleanPhase { NotScanned, Scanning, Ready, Empty, Failed, Cancelled, Cleaning, Cleaned, CleanFailed }

/// <summary>The clean page hub: system drive capacity bar, previewed groups and two-step actions.</summary>
public sealed class OverviewViewModel : PageViewModel
{
    private static readonly TimeSpan ReleaseDuration = TimeSpan.FromMilliseconds(400);

    private readonly Func<TimeSpan, Task> delay;
    private readonly PageAction scanAction;
    private readonly PageAction rescanAction;
    private readonly PageAction[] protectSecondary;
    private readonly PageAction[] rescanSecondary;

    private CleanPhase phase = CleanPhase.NotScanned;
    private bool previewReady;
    private bool bulkSelecting;
    private bool releasePending;
    private int releaseVersion;
    private long? cleanedBytes;
    private int cleanedUnsizedCount;
    private DriveSpace? drive;
    private IReadOnlyList<DiskSegment> segments = Array.Empty<DiskSegment>();
    private bool isReleased;
    private string retainedText = "";

    public OverviewViewModel(IAppHost host, Func<TimeSpan, Task>? delay = null) : base(host)
    {
        this.delay = delay ?? Task.Delay;

        ScanCommand = Command(() => _ = Host.RunLoggedAsync(ToolCommand.Clean), () => !Gate.IsBusy);
        CleanCommand = Command(() => _ = Host.RunApplyAsync(ToolCommand.Clean), () => previewReady && HasSelection && !Gate.IsBusy);
        SelectAllCommand = Command(() => SetAll(true), () => phase == CleanPhase.Ready && Groups.Count > 0 && !Gate.IsBusy);
        SelectNoneCommand = Command(() => SetAll(false), () => phase == CleanPhase.Ready && Groups.Count > 0 && !Gate.IsBusy);
        ShowLogCommand = Command(() => Host.ToggleLog());
        ProtectCommand = Command(() => _ = Host.RunLoggedAsync(ToolCommand.Protect), () => !Gate.IsBusy);
        RefreshDiskCommand = Command(() =>
        {
            RefreshDisk();
            Host.Report("Đã cập nhật thông tin dung lượng ổ đĩa.", StatusKind.Ready);
        });

        scanAction = new PageAction("Quét", ScanCommand, ActionKind.Safe);
        rescanAction = new PageAction("Quét lại", ScanCommand, ActionKind.Safe);
        protectSecondary = new[] { new PageAction("Thư mục bảo vệ", ProtectCommand, ActionKind.Safe) };
        rescanSecondary = new[] { rescanAction };

        GroupsView = CollectionViewSource.GetDefaultView(Groups);
        GroupsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(CleanGroup.Section)));
        ResultsView = CollectionViewSource.GetDefaultView(Results);
        ResultsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(CleanResultRow.Section)));
    }

    public RelayCommand ScanCommand { get; }
    public RelayCommand CleanCommand { get; }
    public RelayCommand ProtectCommand { get; }
    public RelayCommand RefreshDiskCommand { get; }
    public RelayCommand SelectAllCommand { get; }
    public RelayCommand SelectNoneCommand { get; }
    public RelayCommand ShowLogCommand { get; }

    public override System.Windows.Input.ICommand RefreshShortcut => RefreshDiskCommand;

    internal CleanPhase Phase => phase;

    public DriveSpace? Drive
    {
        get => drive;
        internal set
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

    public bool HasDrive => drive != null;
    public bool IsNearlyFull => drive?.NearlyFull == true;
    public string DriveUsedPrefix => drive == null ? "Chưa đọc được dung lượng ổ đĩa." : $"Ổ {drive.Name.TrimEnd('\\')} đang dùng ";
    public string DriveUsedSize => drive == null ? "" : FormatDriveSize(drive.Used);
    public string DriveFreeSize => drive == null ? "" : FormatDriveSize(drive.Free);
    public string DriveTotalSize => drive == null ? "" : FormatDriveSize(drive.Total);
    public string DriveUsedTooltip => drive == null ? DriveUsedPrefix : $"{DriveUsedPrefix}{DriveUsedSize}";

    public IReadOnlyList<DiskSegment> Segments => segments;
    public bool IsReleased { get => isReleased; private set => Set(ref isReleased, value); }

    /// <summary>The last successful preview's groups; empty until one finishes.</summary>
    public ObservableCollection<CleanGroup> Groups { get; } = new();
    public ICollectionView GroupsView { get; }
    public bool HasGroups => Groups.Count > 0;
    public bool HasSelection => Groups.Any(g => g.IsSelected);
    public bool CanSelectGroups => phase == CleanPhase.Ready && !Gate.IsBusy;
    public IReadOnlyList<string> SelectedIds => Groups.Where(g => g.IsSelected).Select(g => g.Id).ToList();

    /// <summary>The last step 2's outcome per chosen group; cleared by the next preview.</summary>
    public ObservableCollection<CleanResultRow> Results { get; } = new();
    public ICollectionView ResultsView { get; }
    public bool HasResults => Results.Count > 0;
    public string RetainedText { get => retainedText; private set => Set(ref retainedText, value); }
    public string ResultsTitle => $"Kết quả lần dọn gần nhất: {Results.Count(r => !r.Kept)}/{Results.Count} nhóm đã xử lý";

    public string SelectionText => $"Đã chọn {SelectedCount()}/{Groups.Count} nhóm";

    public string HeadlineText => phase switch
    {
        CleanPhase.NotScanned or CleanPhase.Cancelled => "Quét để biết có thể lấy lại bao nhiêu",
        CleanPhase.Scanning => "Đang quét…",
        CleanPhase.Ready => SelectedHeadlineText(),
        CleanPhase.Empty => "Không có mục nào cần dọn",
        CleanPhase.Failed => "Chưa quét xong",
        CleanPhase.Cleaning => "Đang dọn…",
        CleanPhase.Cleaned => cleanedBytes.HasValue ? "Đã lấy lại" : "Đã dọn xong",
        CleanPhase.CleanFailed => cleanedBytes.HasValue ? "Đã lấy lại" : "Dọn chưa hoàn tất",
        _ => ""
    };

    public string HeadlineSize => phase switch
    {
        CleanPhase.Ready => SelectedHeadlineSize(),
        CleanPhase.Cleaned or CleanPhase.CleanFailed when cleanedBytes.HasValue => Format.Bytes(cleanedBytes.Value),
        _ => ""
    };

    public string UnsizedText
    {
        get
        {
            if (phase is CleanPhase.Ready or CleanPhase.Cleaning)
            {
                int count = Groups.Count(g => g.Owner);
                return count > 0 ? $"và {count} nhóm chưa ước tính được" : "";
            }
            if (phase is CleanPhase.Cleaned or CleanPhase.CleanFailed)
                return cleanedUnsizedCount > 0 ? $"và {cleanedUnsizedCount} nhóm không đo được dung lượng" : "";
            return "";
        }
    }

    public override PageAction? PrimaryAction => phase switch
    {
        CleanPhase.NotScanned or CleanPhase.Cancelled => scanAction,
        CleanPhase.Ready => BuildCleanAction(),
        CleanPhase.Failed or CleanPhase.Cleaned or CleanPhase.CleanFailed => rescanAction,
        _ => null
    };

    public override IReadOnlyList<PageAction> SecondaryActions => phase switch
    {
        CleanPhase.NotScanned or CleanPhase.Cancelled => protectSecondary,
        CleanPhase.Ready or CleanPhase.Empty => rescanSecondary,
        _ => Array.Empty<PageAction>()
    };

    public override string? ActionHint => phase switch
    {
        CleanPhase.NotScanned or CleanPhase.Scanning => "Quét không thay đổi gì trên máy",
        CleanPhase.Ready => SelectedCount() is var count && count > 0
            ? $"Đã chọn {count}/{Groups.Count} nhóm"
            : "Chọn ít nhất một nhóm để dọn",
        CleanPhase.Empty => "Không có mục nào cần dọn",
        CleanPhase.Failed => "Quét chưa hoàn tất. Mở nhật ký để xem lỗi",
        CleanPhase.Cancelled => "Đã hủy quét",
        CleanPhase.Cleaning => "Đang dọn các nhóm đã chọn…",
        CleanPhase.Cleaned => "Đã dọn xong",
        CleanPhase.CleanFailed => "Dọn chưa hoàn tất. Mở nhật ký để xem lỗi",
        _ => null
    };

    public void SetCleanResults(IEnumerable<CleanResultRow> rows, IEnumerable<(string Reason, long Count)> retained)
    {
        Results.Clear();
        foreach (var row in rows) Results.Add(row);
        RetainedText = string.Join(Environment.NewLine,
            retained.Select(r => $"• {CliOutcome.DescribeRetained(r.Reason)}: {r.Count} lần"));
        Raise(nameof(HasResults));
        Raise(nameof(ResultsTitle));
    }

    /// <summary>Opening the page relocks step 2: a preview from an earlier visit is stale.</summary>
    protected override void OnActivated()
    {
        SetPreviewResult(null);
        base.OnActivated();
    }

    public override void Shutdown()
    {
        releaseVersion++;
        releasePending = false;
        base.Shutdown();
    }

    protected override void OnGateChanged()
    {
        base.OnGateChanged();
        Raise(nameof(CanSelectGroups));
    }

    /// <summary>null: not previewed yet; true/false: the last preview's outcome, with its groups.</summary>
    public void SetPreviewResult(bool? ok, string? totals = null, IEnumerable<CleanGroup>? groups = null)
    {
        InterruptPendingRelease();
        cleanedBytes = null;
        cleanedUnsizedCount = 0;
        ClearGroupsCore();
        if (ok != null) SetCleanResults(Array.Empty<CleanResultRow>(), Array.Empty<(string, long)>());
        if (ok == true && groups != null)
        {
            foreach (var group in groups)
            {
                group.PropertyChanged += OnGroupChanged;
                Groups.Add(group);
            }
        }
        previewReady = ok == true && Groups.Count > 0;
        var next = ok switch
        {
            true when Groups.Count > 0 => CleanPhase.Ready,
            true => CleanPhase.Empty,
            false => CleanPhase.Failed,
            null => CleanPhase.NotScanned
        };
        SetPhase(next, groupsChanged: true);
    }

    /// <summary>Any new run relocks step 2; clean scans, clean-apply keeps groups until done, anything else resets.</summary>
    public void BeginRun(string command)
    {
        InterruptPendingRelease();
        previewReady = false;
        cleanedBytes = null;
        cleanedUnsizedCount = 0;

        if (command == ToolCommand.Clean)
        {
            ClearGroupsCore();
            SetPhase(CleanPhase.Scanning, groupsChanged: true);
        }
        else if (command == ToolCommand.CleanApply)
        {
            SetPhase(CleanPhase.Cleaning, groupsChanged: false);
        }
        else
        {
            ClearGroupsCore();
            SetPhase(CleanPhase.NotScanned, groupsChanged: true);
        }
    }

    public void SetCancelled()
    {
        InterruptPendingRelease();
        previewReady = false;
        cleanedBytes = null;
        cleanedUnsizedCount = 0;
        ClearGroupsCore();
        SetPhase(CleanPhase.Cancelled, groupsChanged: true);
    }

    public void SetCleaned(bool ok, long? freedBytes)
    {
        int unsized = Groups.Count(g => g.IsSelected && g.Owner);
        if (freedBytes == 0L && unsized > 0) freedBytes = null;

        int version = ++releaseVersion;
        previewReady = false;
        cleanedBytes = freedBytes;
        cleanedUnsizedCount = freedBytes > 0L ? unsized : 0;

        if (!ok)
        {
            releasePending = false;
            IsReleased = false;
            ClearGroupsCore();
            RefreshDisk();
            SetPhase(CleanPhase.CleanFailed, groupsChanged: true);
            return;
        }

        releasePending = true;
        SetPhase(CleanPhase.Cleaned, groupsChanged: false);
        IsReleased = true;
        _ = CompleteReleaseAsync(version);
    }

    public void RefreshDisk()
    {
        Drive = DriveSpace.TryRead(Environment.SystemDirectory);
    }

    private void InterruptPendingRelease()
    {
        releaseVersion++;
        IsReleased = false;
        if (!releasePending) return;
        releasePending = false;
        RefreshDisk();
    }

    private async Task CompleteReleaseAsync(int version)
    {
        try
        {
            await delay(ReleaseDuration);
        }
        catch
        {
            if (version == releaseVersion) releasePending = false;
            return;
        }
        if (version != releaseVersion || phase != CleanPhase.Cleaned) return;

        releasePending = false;
        ClearGroupsCore();
        RaiseGroupsChanged();
        RefreshDisk();
        IsReleased = false;
    }

    private void SetAll(bool selected)
    {
        bulkSelecting = true;
        try
        {
            foreach (var group in Groups) group.IsSelected = selected;
        }
        finally
        {
            bulkSelecting = false;
        }
        OnSelectionChanged();
    }

    private void OnGroupChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(CleanGroup.IsSelected) || bulkSelecting) return;
        OnSelectionChanged();
    }

    private void OnSelectionChanged()
    {
        RebuildSegments();
        Raise(nameof(HasSelection));
        Raise(nameof(SelectionText));
        Raise(nameof(HeadlineText));
        Raise(nameof(HeadlineSize));
        ActionsChanged();
        RefreshCommands();
    }

    private void ClearGroupsCore()
    {
        foreach (var old in Groups) old.PropertyChanged -= OnGroupChanged;
        Groups.Clear();
    }

    private void SetPhase(CleanPhase next, bool groupsChanged)
    {
        phase = next;
        Raise(nameof(Phase));
        if (groupsChanged) RaiseGroupsChanged();
        Raise(nameof(CanSelectGroups));
        Raise(nameof(HeadlineText));
        Raise(nameof(HeadlineSize));
        Raise(nameof(UnsizedText));
        ActionsChanged();
        RefreshCommands();
    }

    private void RaiseGroupsChanged()
    {
        RebuildSegments();
        Raise(nameof(HasGroups));
        Raise(nameof(HasSelection));
        Raise(nameof(SelectionText));
        Raise(nameof(UnsizedText));
    }

    private void RebuildSegments()
    {
        // shortcut: every group is drawn on the system drive, even when %TEMP% is on another one; split by drive once the CLI reports it
        if (Groups.Count == 0)
        {
            if (segments.Count > 0)
            {
                segments = Array.Empty<DiskSegment>();
                Raise(nameof(Segments));
            }
            return;
        }

        var merged = Groups
            .Where(g => !g.Owner && g.SizeBytes > 0)
            .GroupBy(g => (g.Section, g.IsSelected))
            .Select(grp => new DiskSegment(
                grp.Key.Section,
                grp.Aggregate(0L, (acc, x) => AddBytes(acc, x.SizeBytes)),
                grp.Key.IsSelected))
            .OrderByDescending(s => s.Selected)
            .ThenByDescending(s => s.Bytes)
            .ToList();

        segments = merged.Count == 0 ? Array.Empty<DiskSegment>() : merged;
        Raise(nameof(Segments));
    }

    private int SelectedCount()
    {
        int count = 0;
        foreach (var group in Groups)
            if (group.IsSelected) count++;
        return count;
    }

    private PageAction? BuildCleanAction()
    {
        int selectedCount = 0;
        bool hasSized = false;
        long bytes = 0;
        foreach (var group in Groups)
        {
            if (!group.IsSelected) continue;
            selectedCount++;
            if (!group.Owner)
            {
                hasSized = true;
                bytes = AddBytes(bytes, group.SizeBytes);
            }
        }
        if (selectedCount == 0) return null;
        var label = hasSized ? $"Dọn {Format.Bytes(bytes)}…" : $"Dọn {selectedCount} nhóm…";
        return new PageAction(label, CleanCommand, ActionKind.Danger);
    }

    private string SelectedHeadlineText()
    {
        int selectedCount = 0;
        bool hasSized = false;
        foreach (var group in Groups)
        {
            if (!group.IsSelected) continue;
            selectedCount++;
            if (!group.Owner) hasSized = true;
        }
        if (selectedCount == 0) return "Chưa chọn nhóm nào";
        return hasSized ? "Có thể lấy lại" : "Chưa ước tính được dung lượng";
    }

    private string SelectedHeadlineSize()
    {
        bool hasSized = false;
        long bytes = 0;
        foreach (var group in Groups)
        {
            if (!group.IsSelected || group.Owner) continue;
            hasSized = true;
            bytes = AddBytes(bytes, group.SizeBytes);
        }
        return hasSized ? Format.Bytes(bytes) : "";
    }

    private static long AddBytes(long current, long add) =>
        add <= 0 ? current : (add >= long.MaxValue - current ? long.MaxValue : current + add);

    private static string FormatDriveSize(long bytes)
    {
        const double GB = 1073741824d;
        if (bytes >= 10L * 1073741824L) return $"{bytes / GB:N0} GB";
        return Format.Bytes(bytes);
    }
}
