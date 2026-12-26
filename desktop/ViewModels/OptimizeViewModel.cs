using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Media;

namespace DonDia;

public sealed class OptimizeViewModel : PageViewModel
{
    private readonly ScanSlot scan = new();
    private readonly PageAction applyAction;
    private readonly PageAction[] recheckSecondary;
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

        applyAction = new PageAction("Chạy tối ưu…", ApplyCommand, ActionKind.Safe);
        recheckSecondary = new[] { new PageAction("Kiểm tra lại", RefreshCommand, ActionKind.Safe) };
    }

    public RelayCommand RefreshCommand { get; }
    public override System.Windows.Input.ICommand RefreshShortcut => RefreshCommand;
    public RelayCommand ApplyCommand { get; }
    public RelayCommand RelaunchCommand { get; }

    public bool IsAdministrator { get; }
    public Brush BannerBackground => IsAdministrator ? Palette.Canvas : Palette.Amber50;
    public Brush BannerBorder => IsAdministrator ? Palette.Line : Palette.Amber200;
    public string BannerIcon => IsAdministrator ? "" : "";
    public Brush BannerIconBrush => IsAdministrator ? Palette.Ink : Palette.Amber800;
    public string BannerTitle => IsAdministrator
        ? "Đang có đầy đủ quyền Quản trị viên (Administrator)"
        : "Đang chạy với quyền Người dùng chuẩn";
    public Brush BannerTitleBrush => IsAdministrator ? Palette.Ink : Palette.Amber800;
    public string BannerDescription => IsAdministrator
        ? "Tất cả các bước bảo trì hệ thống (Tối ưu ổ đĩa, Mạng, DNS, Kiểm tra tệp hệ thống SFC) đều khả dụng."
        : "Các bước Tối ưu ổ đĩa, Tối ưu mạng và Kiểm tra tệp hệ thống (SFC) cần quyền Quản trị viên để thực thi.";
    public Brush BannerDescriptionBrush => IsAdministrator ? Palette.InkSoft : Palette.Amber800;
    public bool CanRelaunch => !IsAdministrator;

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
    public string SystemSummary { get => systemSummary; private set => Set(ref systemSummary, value); }
    public IReadOnlyList<OptimizeCardItem> Cards
    {
        get => cards;
        private set
        {
            if (Set(ref cards, value)) Raise(nameof(HasCards));
        }
    }
    public bool HasCards => cards.Count > 0;
    public string FooterTitle
    {
        get => footerTitle;
        private set
        {
            if (!Set(ref footerTitle, value)) return;
            Raise(nameof(ActionHint));
        }
    }
    public string FooterSub { get => footerSub; private set => Set(ref footerSub, value); }

    public override string? LogText => lastLog.Length > 0 ? lastLog : null;

    public override PageAction? PrimaryAction =>
        readyToApply && !loading ? applyAction : null;

    public override IReadOnlyList<PageAction> SecondaryActions =>
        loading ? Array.Empty<PageAction>() : recheckSecondary;

    public override string? ActionHint => FooterTitle;

    public override void ClearLog()
    {
        if (loading || Gate.IsBusy) return;
        lastLog = "";
    }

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

    internal void BeginPreview(bool forceRefresh)
    {
        readyToApply = false;
        loading = true;
        Raise(nameof(IsLoading));
        if (forceRefresh || !loaded)
        {
            FooterTitle = "Đang kiểm tra trạng thái hệ thống & các bước tối ưu…";
            FooterSub = "Chạy xem trước (dry-run), không làm thay đổi hệ thống.";
        }
        RefreshCommands();
        ActionsChanged();
    }

    internal void CompletePreview(string output, bool ok)
    {
        lastLog = output;
        if (IsActive) Host.ShowLog(lastLog);
        Render(lastLog, isApplied: false);
        if (!ok)
        {
            FooterTitle = "Kiểm tra chưa hoàn tất";
            FooterSub = "Mở nhật ký để xem lỗi.";
        }
        loaded = true;
        readyToApply = ok;
        loading = false;
        Raise(nameof(IsLoading));
        RefreshCommands();
        ActionsChanged();
    }

    internal void FailPreview(string errorMessage)
    {
        var message = errorMessage ?? "";
        readyToApply = false;
        lastLog = message;
        if (IsActive) Host.ShowLog(lastLog);
        FooterTitle = "Không thể kiểm tra tối ưu Windows.";
        FooterSub = message;
        loading = false;
        Raise(nameof(IsLoading));
        RefreshCommands();
        ActionsChanged();
    }

    internal bool BeginApply()
    {
        if (!readyToApply || loading || !Gate.TryEnter(cancellable: false, lockNavigation: true))
            return false;
        readyToApply = false;
        FooterTitle = "Đang thực thi các bước tối ưu Windows…";
        FooterSub = "Vui lòng đợi quá trình bảo trì hoàn tất.";
        RefreshCommands();
        ActionsChanged();
        return true;
    }

    internal void CompleteApply(string output, bool ok)
    {
        readyToApply = false;
        lastLog = output;
        Host.ShowLog(lastLog);
        Render(lastLog, isApplied: true);
        FooterTitle = ok ? "Đã hoàn tất tối ưu Windows" : "Quá trình tối ưu chưa hoàn tất";
        FooterSub = ok ? "Các bước hợp lệ đã được áp dụng và ghi vào lịch sử." : "Mở nhật ký để kiểm tra lỗi.";
        RefreshCommands();
        ActionsChanged();
    }

    internal void FailApply(string errorMessage)
    {
        var message = errorMessage ?? "";
        readyToApply = false;
        lastLog = message;
        Host.ShowLog(lastLog);
        FooterTitle = "Lỗi khi chạy tối ưu Windows";
        FooterSub = message;
        RefreshCommands();
        ActionsChanged();
    }

    private async Task PreviewAsync(bool forceRefresh)
    {
        int scanId = scan.Begin();
        BeginPreview(forceRefresh);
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

            var output = sb.ToString();
            bool ok = process.ExitCode == 0 && string.IsNullOrWhiteSpace(errors)
                   && CliOutcome.OptimizePreviewSucceeded(output + Environment.NewLine + resultLine);
            CompletePreview(output, ok);
            ReportIfActive(ok ? "Kiểm tra hoàn tất. Sẵn sàng chạy tối ưu." : "Kiểm tra chưa hoàn tất. Xem nhật ký chi tiết.",
                ok ? StatusKind.Ready : StatusKind.Error);
        }
        catch (Exception ex)
        {
            if (scan.IsCurrent(scanId))
            {
                FailPreview(ex.Message);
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
        if (!BeginApply()) return;
        Host.Report("Đang chạy tối ưu Windows…", StatusKind.Busy);

        var sb = new StringBuilder();
        try
        {
            using var process = MoleProcess.Start(MoleProcess.Bridge(ToolCommand.OptimizeApply));
            Gate.Attach(process);
            var errors = await MoleProcess.PumpAsync(process, line => sb.AppendLine(MoleProcess.StripAnsi(line)));
            if (!string.IsNullOrWhiteSpace(errors)) sb.AppendLine(errors);

            var output = sb.ToString();
            bool ok = process.ExitCode == 0 && string.IsNullOrWhiteSpace(errors);
            CompleteApply(output, ok);
            Host.Report(ok ? "Tối ưu Windows hoàn tất." : "Tối ưu Windows có cảnh báo/lỗi.", ok ? StatusKind.Success : StatusKind.Error);
        }
        catch (Exception ex)
        {
            FailApply(ex.Message);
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
