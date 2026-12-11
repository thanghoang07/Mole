using System;
using System.Threading.Tasks;
using System.Windows;

namespace DonDia;

public partial class MainWindow
{

    private async Task RunAsync(string command, string? target = null)
    {
        if (busy) return;
        busy = true;
        stopped = false;
        currentTaskCancellable = ToolCommand.IsCancellable(command);
        bool live = command == ToolCommand.Status;
        bool jsonTask = ToolCommand.ReturnsJson(command);

        Menu.IsEnabled = Clean.IsEnabled = Extra.IsEnabled = Scan.IsEnabled = false;
        BusyBar.Visibility = Visibility.Visible;
        CancelBtn.Visibility = currentTaskCancellable ? Visibility.Visible : Hidden;
        CancelBtn.Content = live ? "Dừng theo dõi" : "Hủy";
        CancelBtn.IsEnabled = true;
        SummaryBanner.Visibility = Hidden;

        if (!live && !jsonTask)
        {
            showingLogOverlay = true;
            ShowActiveToolView();
        }
        else if (live)
        {
            showingLogOverlay = false;
            ShowActiveToolView();
        }

        Log.Text = "Đang khởi động công cụ…" + Environment.NewLine;
        UpdateStatus(live ? "Đang theo dõi hệ thống theo thời gian thực…" : "Đang chạy…", "busy");

        string? jsonPayload = null;

        try
        {
            using var process = MoleProcess.Start(MoleProcess.Bridge(command, target));
            activeProcess = process;

            var errors = await MoleProcess.PumpAsync(process, line =>
            {
                if (live && line.StartsWith(MoleProcess.StatusMarker, StringComparison.Ordinal))
                {
                    RenderStatusSnapshot(line.Substring(MoleProcess.StatusMarker.Length));
                    return;
                }
                if (jsonTask && line.StartsWith(MoleProcess.JsonMarker, StringComparison.Ordinal))
                {
                    jsonPayload = line.Substring(MoleProcess.JsonMarker.Length);
                    return;
                }
                Log.AppendText(MoleProcess.StripAnsi(line) + Environment.NewLine);
                if (!live) Log.ScrollToEnd();
            });
            if (!string.IsNullOrWhiteSpace(errors)) Log.AppendText(errors);

            bool ok = !stopped && process.ExitCode == 0 && string.IsNullOrWhiteSpace(errors);

            if (stopped)
            {
                UpdateStatus(live ? "Đã dừng theo dõi hệ thống." : "Đã hủy tác vụ.", "info");
                return;
            }

            // Command-specific UI handling
            if (command is ToolCommand.Clean or ToolCommand.Optimize)
            {
                ok &= CliOutcome.PreviewSucceeded(Log.Text);
                Clean.IsEnabled = ok;
                StepHint.Text = ok
                    ? "Đã xem trước xong. Bạn có thể nhấn bước 2 để thực thi."
                    : "Chưa đủ điều kiện mở khóa bước 2. Xem nhật ký chi tiết.";

                var summaryLine = CliOutcome.ExtractSummaryLine(Log.Text);
                ShowSummary(
                    ok ? "Quét xem trước hoàn tất (chưa thay đổi hệ thống)" : "Quét xem trước chưa hoàn tất",
                    ok ? (string.IsNullOrWhiteSpace(summaryLine) ? "Kiểm tra nhật ký chi tiết ở dưới rồi nhấn Bước 2 nếu muốn thực thi." : summaryLine)
                       : "Có cảnh báo hoặc lỗi xảy ra trong quá trình quét. Xem nhật ký bên dưới.",
                    isError: !ok);
            }
            else if (command == ToolCommand.CleanApply)
            {
                ok &= CliOutcome.CleanupSucceeded(Log.Text);
                RefreshDiskInfo();
                ShowSummary(
                    ok ? "Dọn dẹp hoàn tất" : "Dọn dẹp chưa hoàn tất",
                    ok ? "Dung lượng ổ đĩa đã được làm mới. Xem chi tiết các mục đã xử lý trong nhật ký." : "Một số mục gặp lỗi. Xem chi tiết bên dưới.",
                    isError: !ok);
            }
            else if (command == ToolCommand.Analyze && ok && jsonPayload != null)
            {
                LoadAnalyzeResult(jsonPayload);
                showingLogOverlay = false;
                ShowActiveToolView();
            }

            UpdateStatus(ok ? "Đã hoàn tất." : "Chưa hoàn tất. Xem chi tiết trong nhật ký.", ok ? "success" : "error");
        }
        catch (Exception ex)
        {
            if (!stopped)
            {
                UpdateStatus("Không thể hoàn tất.", "error");
                Log.AppendText(ex.Message + Environment.NewLine);
            }
        }
        finally
        {
            activeProcess = null;
            busy = false;
            currentTaskCancellable = false;
            BusyBar.Visibility = Visibility.Hidden;
            CancelBtn.Visibility = Hidden;
            Menu.IsEnabled = Scan.IsEnabled = Extra.IsEnabled = true;
            if (Current.Command == ToolCommand.About) Clean.IsEnabled = true;
        }
    }
}
