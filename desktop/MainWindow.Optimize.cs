using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;
using System.Windows;

namespace DonDia;

public partial class MainWindow
{
    // Independent Windows Optimize state (auto-previewed, cached per session, non-blocking scan)
    private readonly ScanSlot optimizeScan = new();
    private bool optimizeLoaded;
    private bool optimizeLoading;
    private bool optimizeReadyToApply;
    private string optimizeLastLog = "";

    private void OptimizeRefresh_Click(object sender, RoutedEventArgs e)
    {
        if (busy) return;
        _ = RunOptimizePreviewAsync(forceRefresh: true);
    }

    private void RelaunchAsAdmin_Click(object sender, RoutedEventArgs e)
    {
        if (busy)
        {
            MessageBox.Show(this, "Vui lòng đợi thao tác hiện tại hoàn tất trước khi mở lại.", "Tối ưu Windows");
            return;
        }
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exe)) return;
            StopStatusMonitor();
            StopUninstallListLoad();
            StopOptimizeScan();
            StopPurgeScan();
            StopAnalyzeScan();
            Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                UseShellExecute = true,
                Verb = "runas"
            });
            Application.Current.Shutdown();
        }
        catch (Win32Exception)
        {
            // User declined UAC prompt; stay open cleanly.
            UpdateStatus("Đã hủy yêu cầu nâng quyền Quản trị viên.", "info");
        }
    }

    private void StopOptimizeScan()
    {
        optimizeScan.Stop();
        optimizeLoading = false;
    }

    private async Task RunOptimizePreviewAsync(bool forceRefresh)
    {
        int scanId = optimizeScan.Begin();
        optimizeLoading = true;
        optimizeReadyToApply = false;
        OptLoadingBar.Visibility = Visibility.Visible;
        OptRefreshBtn.IsEnabled = false;
        OptApplyBtn.IsEnabled = false;
        if (forceRefresh || !optimizeLoaded)
        {
            OptFooterTitle.Text = "Đang kiểm tra trạng thái hệ thống & các bước tối ưu…";
            OptFooterSub.Text = "Chạy xem trước (dry-run), không làm thay đổi hệ thống.";
        }
        if (Current.Command == ToolCommand.Optimize)
            UpdateStatus("Đang kiểm tra các bước tối ưu Windows… (có thể chuyển tab tự do)", "busy");

        var sb = new StringBuilder();
        try
        {
            var process = MoleProcess.Start(MoleProcess.Bridge(ToolCommand.Optimize));
            if (!optimizeScan.Attach(scanId, process)) return;

            var errors = await MoleProcess.PumpAsync(process,
                line => sb.AppendLine(MoleProcess.StripAnsi(line)),
                () => optimizeScan.IsCurrent(scanId));
            if (!string.IsNullOrWhiteSpace(errors)) sb.AppendLine(errors);
            if (!optimizeScan.IsCurrent(scanId)) return;

            optimizeLastLog = sb.ToString();
            if (Current.Command == ToolCommand.Optimize) Log.Text = optimizeLastLog;

            bool ok = process.ExitCode == 0 && string.IsNullOrWhiteSpace(errors)
                   && CliOutcome.OptimizePreviewSucceeded(optimizeLastLog);

            RenderOptimizeCards(optimizeLastLog, isApplied: false);
            optimizeLoaded = true;
            optimizeReadyToApply = ok;
            OptApplyBtn.IsEnabled = ok && !busy;

            if (Current.Command == ToolCommand.Optimize)
                UpdateStatus(ok ? "Kiểm tra hoàn tất. Sẵn sàng chạy tối ưu." : "Kiểm tra chưa hoàn tất. Xem nhật ký chi tiết.", ok ? "ready" : "error");
        }
        catch (Exception ex)
        {
            if (optimizeScan.IsCurrent(scanId))
            {
                OptFooterTitle.Text = "Không thể kiểm tra tối ưu Windows.";
                OptFooterSub.Text = ex.Message;
                if (Current.Command == ToolCommand.Optimize)
                    UpdateStatus("Lỗi khi kiểm tra tối ưu Windows.", "error");
            }
        }
        finally
        {
            if (optimizeScan.IsCurrent(scanId))
            {
                optimizeScan.Complete(scanId);
                optimizeLoading = false;
                OptLoadingBar.Visibility = Hidden;
                OptRefreshBtn.IsEnabled = !busy;
                OptApplyBtn.IsEnabled = optimizeReadyToApply && !busy;
            }
        }
    }

    private async void OptimizeApply_Click(object sender, RoutedEventArgs e)
    {
        if (busy || !optimizeReadyToApply) return;
        if (!Confirm("Chạy các bước bảo trì đã xem trước với quyền hiện tại?")) return;

        busy = true;
        stopped = false;
        currentTaskCancellable = false;
        Menu.IsEnabled = false;
        OptRefreshBtn.IsEnabled = false;
        OptApplyBtn.IsEnabled = false;
        OptRelaunchAdminBtn.IsEnabled = false;
        BusyBar.Visibility = Visibility.Visible;
        OptFooterTitle.Text = "Đang thực thi các bước tối ưu Windows…";
        OptFooterSub.Text = "Vui lòng đợi quá trình bảo trì hoàn tất.";
        UpdateStatus("Đang chạy tối ưu Windows…", "busy");

        var sb = new StringBuilder();
        try
        {
            using var process = MoleProcess.Start(MoleProcess.Bridge(ToolCommand.OptimizeApply));
            activeProcess = process;
            var errors = await MoleProcess.PumpAsync(process, line => sb.AppendLine(MoleProcess.StripAnsi(line)));
            if (!string.IsNullOrWhiteSpace(errors)) sb.AppendLine(errors);

            optimizeLastLog = sb.ToString();
            Log.Text = optimizeLastLog;

            bool ok = process.ExitCode == 0 && string.IsNullOrWhiteSpace(errors);
            RenderOptimizeCards(optimizeLastLog, isApplied: true);
            OptFooterTitle.Text = ok ? "Đã hoàn tất tối ưu Windows" : "Quá trình tối ưu chưa hoàn tất";
            OptFooterSub.Text = ok ? "Các bước hợp lệ đã được áp dụng và ghi vào lịch sử." : "Nhấn 'Xem nhật ký chi tiết' để kiểm tra lỗi.";
            UpdateStatus(ok ? "Tối ưu Windows hoàn tất." : "Tối ưu Windows có cảnh báo/lỗi.", ok ? "success" : "error");
        }
        catch (Exception ex)
        {
            OptFooterTitle.Text = "Lỗi khi chạy tối ưu Windows";
            OptFooterSub.Text = ex.Message;
            UpdateStatus("Không thể hoàn tất tối ưu Windows.", "error");
        }
        finally
        {
            activeProcess = null;
            busy = false;
            BusyBar.Visibility = Visibility.Hidden;
            Menu.IsEnabled = true;
            OptRefreshBtn.IsEnabled = true;
            OptRelaunchAdminBtn.IsEnabled = true;
            OptApplyBtn.IsEnabled = optimizeReadyToApply;
        }
    }

    private void RenderOptimizeCards(string output, bool isApplied)
    {
        var report = OptimizeReport.Parse(output, isApplied);
        OptSystemSummary.Text = string.IsNullOrWhiteSpace(report.SystemLine) ? "" : $"Thông số hệ thống: {report.SystemLine}";
        OptCardsList.ItemsSource = report.Cards;

        if (!isApplied)
        {
            OptFooterTitle.Text = report.ReadyCount > 0
                ? $"Sẽ thực thi {report.ReadyCount} tác vụ tối ưu với quyền hiện tại"
                : (string.IsNullOrWhiteSpace(report.ApplySummary) ? "Kiểm tra xem trước hoàn tất" : report.ApplySummary);
            OptFooterSub.Text = report.AdminCount > 0
                ? $"{report.AdminCount} mục khác cần quyền Quản trị viên nên sẽ được bỏ qua an toàn."
                : "Tất cả các mục khả dụng đã sẵn sàng để thực thi.";
        }
    }
}
