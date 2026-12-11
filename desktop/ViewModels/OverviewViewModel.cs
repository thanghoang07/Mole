using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows.Data;
using System.Windows;
using System.Windows.Media;

namespace DonDia;

/// <summary>The clean page hub: system drive usage, the previewed groups to choose from and the two-step buttons.</summary>
public sealed class OverviewViewModel : PageViewModel
{
    private const string DefaultHint = "Quy trình 2 bước an toàn: quét xem trước rồi mới mở khóa nút Dọn dẹp.";

    private bool previewReady;
    private string stepHint = DefaultHint;
    private string percentText = "--%";
    private Brush percentBrush = Palette.Slate900;
    private string driveName = "Ổ C: đã dùng";
    private string diskInfo = "Đang đọc dung lượng ổ đĩa...";
    private string freeText = "-- GiB";
    private string usedText = "-- GiB";
    private string totalText = "-- GiB";
    private Geometry? ring;
    private Brush ringBrush = Palette.Emerald500;

    public OverviewViewModel(IAppHost host) : base(host)
    {
        ScanCommand = Command(() => _ = Host.RunLoggedAsync(ToolCommand.Clean), () => !Gate.IsBusy);
        CleanCommand = Command(() => _ = Host.RunApplyAsync(ToolCommand.Clean), () => previewReady && HasSelection && !Gate.IsBusy);
        SelectAllCommand = Command(() => SetAll(true), () => Groups.Count > 0 && !Gate.IsBusy);
        SelectNoneCommand = Command(() => SetAll(false), () => Groups.Count > 0 && !Gate.IsBusy);
        ShowLogCommand = Command(() => Host.ToggleLog());
        GroupsView = CollectionViewSource.GetDefaultView(Groups);
        GroupsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(CleanGroup.Section)));
        ResultsView = CollectionViewSource.GetDefaultView(Results);
        ResultsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(CleanResultRow.Section)));
        ProtectCommand = Command(() => _ = Host.RunLoggedAsync(ToolCommand.Protect), () => !Gate.IsBusy);
        RefreshDiskCommand = Command(() =>
        {
            RefreshDisk();
            Host.Report("Đã cập nhật thông tin dung lượng ổ đĩa.", StatusKind.Ready);
        });
    }

    public RelayCommand ScanCommand { get; }
    public RelayCommand CleanCommand { get; }
    public RelayCommand ProtectCommand { get; }
    public RelayCommand RefreshDiskCommand { get; }
    public RelayCommand SelectAllCommand { get; }
    public RelayCommand SelectNoneCommand { get; }
    public RelayCommand ShowLogCommand { get; }

    /// <summary>The last successful preview's groups; empty until one finishes.</summary>
    public ObservableCollection<CleanGroup> Groups { get; } = new();
    public ICollectionView GroupsView { get; }
    public bool HasGroups => Groups.Count > 0;
    public bool HasSelection => Groups.Any(g => g.IsSelected);
    public IReadOnlyList<string> SelectedIds => Groups.Where(g => g.IsSelected).Select(g => g.Id).ToList();

    /// <summary>The last step 2's outcome per chosen group; cleared by the next preview.</summary>
    public ObservableCollection<CleanResultRow> Results { get; } = new();
    public ICollectionView ResultsView { get; }
    public bool HasResults => Results.Count > 0;
    private string retainedText = "";
    public string RetainedText { get => retainedText; private set => Set(ref retainedText, value); }
    public string ResultsTitle => $"Kết quả lần dọn gần nhất · {Results.Count(r => !r.Kept)}/{Results.Count} nhóm đã xử lý";

    public void SetCleanResults(IEnumerable<CleanResultRow> rows, IEnumerable<(string Reason, long Count)> retained)
    {
        Results.Clear();
        foreach (var row in rows) Results.Add(row);
        RetainedText = string.Join(Environment.NewLine,
            retained.Select(r => $"• {CliOutcome.DescribeRetained(r.Reason)}: {r.Count} lần"));
        Raise(nameof(HasResults));
        Raise(nameof(ResultsTitle));
    }

    public string SelectionText
    {
        get
        {
            var chosen = Groups.Where(g => g.IsSelected).ToList();
            var bytes = chosen.Where(g => !g.Owner).Sum(g => g.SizeBytes);
            return $"Đã chọn {chosen.Count}/{Groups.Count} nhóm · khoảng {Format.Bytes(bytes)}";
        }
    }
    public override System.Windows.Input.ICommand RefreshShortcut => RefreshDiskCommand;

    public string StepHint { get => stepHint; private set => Set(ref stepHint, value); }
    public string PercentText { get => percentText; private set => Set(ref percentText, value); }
    public Brush PercentBrush { get => percentBrush; private set => Set(ref percentBrush, value); }
    public string DriveName { get => driveName; private set => Set(ref driveName, value); }
    public string DiskInfo { get => diskInfo; private set => Set(ref diskInfo, value); }
    public string FreeText { get => freeText; private set => Set(ref freeText, value); }
    public string UsedText { get => usedText; private set => Set(ref usedText, value); }
    public string TotalText { get => totalText; private set => Set(ref totalText, value); }
    public Geometry? Ring { get => ring; private set => Set(ref ring, value); }
    public Brush RingBrush { get => ringBrush; private set => Set(ref ringBrush, value); }

    /// <summary>Opening the page relocks step 2: a preview from an earlier visit is stale.</summary>
    protected override void OnActivated()
    {
        SetPreviewResult(null);
        base.OnActivated();
    }

    /// <summary>null: not previewed yet; true/false: the last preview's outcome, with its groups.</summary>
    public void SetPreviewResult(bool? ok, string? totals = null, IEnumerable<CleanGroup>? groups = null)
    {
        foreach (var old in Groups) old.PropertyChanged -= OnGroupChanged;
        Groups.Clear();
        if (ok != null) SetCleanResults(Array.Empty<CleanResultRow>(), Array.Empty<(string, long)>());
        if (ok == true && groups != null)
            foreach (var group in groups)
            {
                group.PropertyChanged += OnGroupChanged;
                Groups.Add(group);
            }
        Raise(nameof(HasGroups));
        Raise(nameof(SelectionText));
        previewReady = ok == true;
        StepHint = ok switch
        {
            true when Groups.Count == 0 => "Không có mục nào cần dọn.",
            true when totals != null => $"Có thể giải phóng {totals}. Chọn các nhóm muốn dọn rồi nhấn 'Bước 2 · Dọn dẹp…'.",
            true => "Đã xem trước xong. Chọn các nhóm muốn dọn rồi nhấn 'Bước 2 · Dọn dẹp…'.",
            false => "Chưa đủ điều kiện mở khóa bước 2. Xem nhật ký chi tiết.",
            null => DefaultHint
        };
        RefreshCommands();
    }

    private void SetAll(bool selected)
    {
        foreach (var group in Groups) group.IsSelected = selected;
    }

    private void OnGroupChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(CleanGroup.IsSelected)) return;
        Raise(nameof(SelectionText));
        RefreshCommands();
    }

    /// <summary>Any new run relocks step 2 until its own preview succeeds.</summary>
    public void LockApply()
    {
        previewReady = false;
        RefreshCommands();
    }

    public void RefreshDisk()
    {
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
            var free = drive.AvailableFreeSpace;
            var total = drive.TotalSize;
            var used = total - free;
            var pct = total > 0 ? 100d * used / total : 0d;
            const double GiB = 1073741824d;

            DriveName = $"Ổ {drive.Name.TrimEnd('\\')} đã dùng";
            DiskInfo = $"{free / GiB:N1} GiB trống trên tổng số {total / GiB:N1} GiB · Quy trình 2 bước an toàn";
            var brush = Palette.ForUsage(pct, Palette.Emerald500);
            RingBrush = brush;
            Ring = Arc(pct);
            FreeText = $"{free / GiB:N1} GiB";
            UsedText = $"{used / GiB:N1} GiB";
            TotalText = $"{total / GiB:N1} GiB";
            PercentText = $"{pct:N0}%";
            PercentBrush = brush;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiskInfo = "Chưa đọc được dung lượng ổ đĩa.";
            Ring = null;
        }
    }

    /// <summary>Clockwise arc from 12 o'clock on the 170 px ring; null below 0.1 %.</summary>
    internal static Geometry? Arc(double percent)
    {
        double clamped = Math.Clamp(percent, 0, 99.9);
        if (clamped <= 0.1) return null;

        const double cx = 85.0, cy = 85.0, r = 77.0;
        double angle = clamped / 100.0 * 2.0 * Math.PI - Math.PI / 2.0;
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(new Point(cx, cy - r), isFilled: false, isClosed: false);
            ctx.ArcTo(new Point(cx + r * Math.Cos(angle), cy + r * Math.Sin(angle)), new Size(r, r), 0,
                clamped > 50.0, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
        }
        geometry.Freeze();
        return geometry;
    }
}
