using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Media;

namespace DonDia;

public sealed class OptimizeViewModel : PageViewModel
{
    private readonly ScanSlot scan = new();
    private bool loaded;
    private bool loading;
    private bool readyToApply;
    private string lastLog = "";
    private string systemSummary = "";
    private IReadOnlyList<OptimizeCardItem> cards = Array.Empty<OptimizeCardItem>();
    private string footerTitle = "Đang kiểm tra các bước tối ưu…";
    private string footerSub = "Xem trước không làm thay đổi hệ thống.";

    public OptimizeViewModel(IAppHost host, bool isAdministrator) : base(host)
    {
        IsAdministrator = isAdministrator;
        RefreshCommand = Command(() => _ = PreviewAsync(forceRefresh: true), () => !loading && !Gate.IsBusy);
        ApplyCommand = Command(Apply, () => readyToApply && !loading && !Gate.IsBusy);
        RelaunchCommand = Command(Host.RelaunchAsAdmin, () => !Gate.IsBusy);
        ToggleLogCommand = Command(Host.ToggleLog);
    }

    public RelayCommand RefreshCommand { get; }
    public override System.Windows.Input.ICommand RefreshShortcut => RefreshCommand;
    public RelayCommand ApplyCommand { get; }
    public RelayCommand RelaunchCommand { get; }
    public RelayCommand ToggleLogCommand { get; }

    public bool IsAdministrator { get; }
    public Brush BannerBackground => IsAdministrator ? Palette.Emerald50 : Palette.Amber50;
    public Brush BannerBorder => IsAdministrator ? Palette.Emerald200 : Palette.Amber200;
    public string BannerIcon => IsAdministrator ? "" : "";
    public Brush BannerIconBrush => IsAdministrator ? Palette.Emerald600 : Palette.Amber600;
    public string BannerTitle => IsAdministrator
        ? "Đang có đầy đủ quyền Quản trị viên (Administrator)"
        : "Đang chạy với quyền Người dùng chuẩn";
    public Brush BannerTitleBrush => IsAdministrator ? Palette.Emerald800 : Palette.Amber800;
    public string BannerDescription => IsAdministrator
        ? "Tất cả các bước bảo trì hệ thống (Tối ưu ổ đĩa, Mạng, DNS, Kiểm tra tệp hệ thống SFC) đều khả dụng."
        : "Các bước Tối ưu ổ đĩa, Tối ưu mạng và Kiểm tra tệp hệ thống (SFC) cần quyền Quản trị viên để thực thi.";
    public Brush BannerDescriptionBrush => IsAdministrator ? Palette.Emerald700 : Palette.Amber700;
    public bool CanRelaunch => !IsAdministrator;

    public bool IsLoading { get => loading; private set { if (Set(ref loading, value)) RefreshCommands(); } }
    public string SystemSummary { get => systemSummary; private set => Set(ref systemSummary, value); }
    public IReadOnlyList<OptimizeCardItem> Cards { get => cards; private set => Set(ref cards, value); }
    public string FooterTitle { get => footerTitle; private set => Set(ref footerTitle, value); }
    public string FooterSub { get => footerSub; private set => Set(ref footerSub, value); }

    public override string? LogText => lastLog.Length > 0 ? lastLog : null;

    protected override void OnActivated()
    {
        if (!loaded && !loading) _ = PreviewAsync(forceRefresh: false);
        else if (loading) Host.Report("Đang kiểm tra các bước tối ưu Windows… (có thể chuyển tab tự do)", StatusKind.Busy);
        else Host.Report("Đã sẵn sàng. Xem danh sách kiểm tra ở trên.", StatusKind.Ready);
    }

    public override void Shutdown()
    {
        scan.Stop();
        IsLoading = false;
    }

    private async Task PreviewAsync(bool forceRefresh)
    {
        int scanId = scan.Begin();
        readyToApply = false;
        IsLoading = true;
        if (forceRefresh || !loaded)
        {
            FooterTitle = "Đang kiểm tra trạng thái hệ thống & các bước tối ưu…";
            FooterSub = "Chạy xem trước (dry-run), không làm thay đổi hệ thống.";
        }
        ReportIfActive("Đang kiểm tra các bước tối ưu Windows… (có thể chuyển tab tự do)", StatusKind.Busy);

        var sb = new StringBuilder();
        try
        {
            var process = MoleProcess.Start(MoleProcess.Bridge(ToolCommand.Optimize));
            if (!scan.Attach(scanId, process)) return;

            string resultLine = "";
            var errors = await MoleProcess.PumpAsync(process,
                line => {
                    if (line.StartsWith("===RESULT===", StringComparison.Ordinal)) resultLine = line;
                    else sb.AppendLine(MoleProcess.StripAnsi(line));
                },
                () => scan.IsCurrent(scanId));
            if (!string.IsNullOrWhiteSpace(errors)) sb.AppendLine(errors);
            if (!scan.IsCurrent(scanId)) return;

            lastLog = sb.ToString();
            if (IsActive) Host.ShowLog(lastLog);

            bool ok = process.ExitCode == 0 && string.IsNullOrWhiteSpace(errors)
                   && CliOutcome.OptimizePreviewSucceeded(lastLog + Environment.NewLine + resultLine);
            Render(lastLog, isApplied: false);
            loaded = true;
            readyToApply = ok;
            ReportIfActive(ok ? "Kiểm tra hoàn tất. Sẵn sàng chạy tối ưu." : "Kiểm tra chưa hoàn tất. Xem nhật ký chi tiết.",
                ok ? StatusKind.Ready : StatusKind.Error);
        }
        catch (Exception ex)
        {
            if (scan.IsCurrent(scanId))
            {
                FooterTitle = "Không thể kiểm tra tối ưu Windows.";
                FooterSub = ex.Message;
                ReportIfActive("Lỗi khi kiểm tra tối ưu Windows.", StatusKind.Error);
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

    private void Apply()
    {
        if (!Host.Confirm("Chạy các bước bảo trì đã xem trước với quyền hiện tại?")) return;
        _ = ApplyAsync();
    }

    private async Task ApplyAsync()
    {
        if (!readyToApply || !Gate.TryEnter(cancellable: false, lockNavigation: true)) return;
        FooterTitle = "Đang thực thi các bước tối ưu Windows…";
        FooterSub = "Vui lòng đợi quá trình bảo trì hoàn tất.";
        Host.Report("Đang chạy tối ưu Windows…", StatusKind.Busy);

        var sb = new StringBuilder();
        try
        {
            using var process = MoleProcess.Start(MoleProcess.Bridge(ToolCommand.OptimizeApply));
            Gate.Attach(process);
            var errors = await MoleProcess.PumpAsync(process, line => sb.AppendLine(MoleProcess.StripAnsi(line)));
            if (!string.IsNullOrWhiteSpace(errors)) sb.AppendLine(errors);

            lastLog = sb.ToString();
            Host.ShowLog(lastLog);

            bool ok = process.ExitCode == 0 && string.IsNullOrWhiteSpace(errors);
            Render(lastLog, isApplied: true);
            FooterTitle = ok ? "Đã hoàn tất tối ưu Windows" : "Quá trình tối ưu chưa hoàn tất";
            FooterSub = ok ? "Các bước hợp lệ đã được áp dụng và ghi vào lịch sử." : "Nhấn 'Xem nhật ký chi tiết' để kiểm tra lỗi.";
            Host.Report(ok ? "Tối ưu Windows hoàn tất." : "Tối ưu Windows có cảnh báo/lỗi.", ok ? StatusKind.Success : StatusKind.Error);
        }
        catch (Exception ex)
        {
            FooterTitle = "Lỗi khi chạy tối ưu Windows";
            FooterSub = ex.Message;
            Host.Report("Không thể hoàn tất tối ưu Windows.", StatusKind.Error);
        }
        finally
        {
            Gate.Exit();
        }
    }

    internal void Render(string output, bool isApplied)
    {
        var report = OptimizeReport.Parse(output, isApplied);
        SystemSummary = string.IsNullOrWhiteSpace(report.SystemLine) ? "" : $"Thông số hệ thống: {report.SystemLine}";
        Cards = report.Cards;
        if (isApplied) return;
        FooterTitle = report.ReadyCount > 0
            ? $"Sẽ thực thi {report.ReadyCount} tác vụ tối ưu với quyền hiện tại"
            : (string.IsNullOrWhiteSpace(report.ApplySummary) ? "Kiểm tra xem trước hoàn tất" : report.ApplySummary);
        FooterSub = report.AdminCount > 0
            ? $"{report.AdminCount} mục khác cần quyền Quản trị viên nên sẽ được bỏ qua an toàn."
            : "Tất cả các mục khả dụng đã sẵn sàng để thực thi.";
    }
}
