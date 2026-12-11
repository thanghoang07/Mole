using System;
using System.IO;
using System.Windows;
using System.Windows.Media;

namespace DonDia;

/// <summary>The clean page hub: system drive usage and the two-step clean buttons.</summary>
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
        CleanCommand = Command(() => _ = Host.RunApplyAsync(ToolCommand.Clean), () => previewReady && !Gate.IsBusy);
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

    /// <summary>null: not previewed yet; true/false: the last preview's outcome.</summary>
    public void SetPreviewResult(bool? ok, string? totals = null)
    {
        previewReady = ok == true;
        StepHint = ok switch
        {
            true when totals != null => $"Có thể giải phóng {totals}. Nhấn 'Bước 2 · Dọn dẹp…' để thực thi.",
            true => "Đã xem trước xong. Nhấn 'Bước 2 · Dọn dẹp…' để thực thi.",
            false => "Chưa đủ điều kiện mở khóa bước 2. Xem nhật ký chi tiết.",
            null => DefaultHint
        };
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
