using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace DonDia;

public partial class MainWindow
{
    // Independent Uninstall Apps state (auto-loaded, cached per session, non-blocking scan)
    private readonly ScanSlot uninstallScan = new();
    private bool uninstallLoaded;
    private bool uninstallLoading;
    private List<AppItem> allUninstallApps = new();
    private string? previewedAppId;

    private void UninstallRefresh_Click(object sender, RoutedEventArgs e)
    {
        if (busy) return;
        _ = LoadUninstallAppsAsync(forceRefresh: true);
    }

    private void StopUninstallListLoad()
    {
        uninstallScan.Stop();
        uninstallLoading = false;
    }

    private async Task LoadUninstallAppsAsync(bool forceRefresh)
    {
        int loadId = uninstallScan.Begin();
        uninstallLoading = true;
        UninstallLoadingBar.Visibility = Visibility.Visible;
        UninstallRefreshBtn.IsEnabled = false;
        if (forceRefresh || !uninstallLoaded)
        {
            UninstallSummaryCount.Text = "Đang quét danh sách ứng dụng Windows…";
            UninstallSummarySize.Text = "";
        }
        if (Current.Command == ToolCommand.UninstallList)
            UpdateStatus("Đang quét danh sách ứng dụng… (có thể chuyển tab tự do)", "busy");

        try
        {
            var process = MoleProcess.Start(MoleProcess.Bridge(ToolCommand.UninstallList));
            if (!uninstallScan.Attach(loadId, process)) return;

            string? jsonPayload = null;
            var errors = await MoleProcess.PumpAsync(process, line =>
            {
                if (line.StartsWith(MoleProcess.JsonMarker, StringComparison.Ordinal))
                    jsonPayload = line.Substring(MoleProcess.JsonMarker.Length);
            }, () => uninstallScan.IsCurrent(loadId));
            if (!uninstallScan.IsCurrent(loadId)) return;

            if (process.ExitCode == 0 && !string.IsNullOrWhiteSpace(jsonPayload))
            {
                ParseUninstallAppsJson(jsonPayload);
                uninstallLoaded = true;
                if (Current.Command == ToolCommand.UninstallList)
                    UpdateStatus($"Đã tải {allUninstallApps.Count} ứng dụng.", "ready");
            }
            else
            {
                UninstallSummaryCount.Text = "Không tải được danh sách ứng dụng.";
                UninstallSummarySize.Text = string.IsNullOrWhiteSpace(errors) ? "" : errors.Trim();
                if (Current.Command == ToolCommand.UninstallList)
                    UpdateStatus("Không thể tải danh sách ứng dụng.", "error");
            }
        }
        catch (Exception ex)
        {
            if (uninstallScan.IsCurrent(loadId))
            {
                UninstallSummaryCount.Text = "Lỗi khi quét ứng dụng.";
                UninstallSummarySize.Text = ex.Message;
                if (Current.Command == ToolCommand.UninstallList)
                    UpdateStatus("Lỗi khi quét danh sách ứng dụng.", "error");
            }
        }
        finally
        {
            if (uninstallScan.IsCurrent(loadId))
            {
                uninstallScan.Complete(loadId);
                uninstallLoading = false;
                UninstallLoadingBar.Visibility = Hidden;
                UninstallRefreshBtn.IsEnabled = !busy;
            }
        }
    }

    private void ParseUninstallAppsJson(string json)
    {
        allUninstallApps = UninstallCatalog.Parse(json);
        previewedAppId = null;
        ApplyUninstallFilter();
        UpdateUninstallDetailCard();
    }

    private void UninstallFilterChanged(object sender, EventArgs e)
    {
        ApplyUninstallFilter();
    }

    private void ApplyUninstallFilter()
    {
        if (UninstallList == null || allUninstallApps == null) return;
        var list = UninstallCatalog.Filter(allUninstallApps,
            UninstallSearch?.Text ?? "",
            UninstallSourceFilter?.SelectedIndex ?? UninstallCatalog.SourceAll,
            UninstallSort?.SelectedIndex ?? UninstallCatalog.SortBySize);

        UninstallList.ItemsSource = list;

        long totalBytes = list.Sum(a => a.SizeKb) * 1024L;
        UninstallSummaryCount.Text = list.Count == allUninstallApps.Count
            ? $"{list.Count} ứng dụng đã cài"
            : $"Hiển thị {list.Count} / {allUninstallApps.Count} ứng dụng";
        UninstallSummarySize.Text = totalBytes > 0 ? $"·  Tổng dung lượng ước tính: {Format.Bytes(totalBytes)}" : "";
    }

    private void UninstallSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateUninstallDetailCard();
    }

    private void UpdateUninstallDetailCard()
    {
        var app = UninstallList?.SelectedItem as AppItem;
        if (app == null)
        {
            AppDetailName.Text = "Chọn một ứng dụng";
            AppDetailPub.Text = "Nhấp vào ứng dụng bên trái để xem chi tiết và xem trước quá trình gỡ.";
            AppDetailSize.Text = "—";
            AppDetailSource.Text = "—";
            AppDetailMethod.Text = "—";
            UninstallPreviewBtn.IsEnabled = false;
            UninstallApplyBtn.IsEnabled = false;
            return;
        }

        AppDetailName.Text = app.Name;
        AppDetailPub.Text = app.PublisherLine;
        AppDetailSize.Text = app.SizeText;
        AppDetailSource.Text = app.IsStore ? "Microsoft Store (AppX)" : "Windows Desktop (Win32)";
        AppDetailMethod.Text = app.Method;
        UninstallPreviewBtn.IsEnabled = !busy;
        UninstallApplyBtn.IsEnabled = !busy && previewedAppId == app.Id;

        if (previewedAppId != app.Id && !busy)
        {
            UninstallPreviewLog.Text = $"Nhấn 'Bước 1 · Xem trước' để kiểm tra trình gỡ và các thư mục còn sót của {app.Name}.";
        }
    }

    private async void UninstallPreview_Click(object sender, RoutedEventArgs e)
    {
        if (UninstallList.SelectedItem is not AppItem app) return;
        await RunInlineUninstallTaskAsync(ToolCommand.UninstallPreview, app);
    }

    private async void UninstallApply_Click(object sender, RoutedEventArgs e)
    {
        if (UninstallList.SelectedItem is not AppItem app) return;
        if (!Confirm($"Gỡ ứng dụng '{app.Name}' ({app.Method}) và xử lý thư mục còn sót?")) return;
        await RunInlineUninstallTaskAsync(ToolCommand.UninstallApply, app);
    }

    private async Task RunInlineUninstallTaskAsync(string command, AppItem app)
    {
        if (busy) return;
        busy = true;
        stopped = false;
        bool isApply = command == ToolCommand.UninstallApply;
        currentTaskCancellable = !isApply;

        // Only lock Sidebar during real destructive uninstall; allow browsing during read-only preview
        if (isApply) Menu.IsEnabled = false;
        UninstallRefreshBtn.IsEnabled = false;
        UninstallPreviewBtn.IsEnabled = false;
        UninstallApplyBtn.IsEnabled = false;
        UninstallList.IsEnabled = !isApply;
        BusyBar.Visibility = Visibility.Visible;

        UninstallPreviewLog.Text = (isApply ? $"Đang gỡ ứng dụng {app.Name}…" : $"Đang xem trước quá trình gỡ {app.Name}…") + Environment.NewLine;
        UpdateStatus(isApply ? $"Đang gỡ {app.Name}…" : $"Đang xem trước {app.Name}…", "busy");

        try
        {
            using var process = MoleProcess.Start(MoleProcess.Bridge(command, app.Id));
            activeProcess = process;

            var errors = await MoleProcess.PumpAsync(process, line =>
            {
                UninstallPreviewLog.AppendText(MoleProcess.StripAnsi(line) + Environment.NewLine);
                UninstallPreviewLog.ScrollToEnd();
            });
            if (!string.IsNullOrWhiteSpace(errors))
            {
                UninstallPreviewLog.AppendText(errors + Environment.NewLine);
                UninstallPreviewLog.ScrollToEnd();
            }

            bool ok = !stopped && process.ExitCode == 0 && string.IsNullOrWhiteSpace(errors);
            if (!isApply && ok)
            {
                previewedAppId = app.Id;
                UpdateStatus($"Đã xem trước '{app.Name}'. Bạn có thể bấm Bước 2 · Gỡ ứng dụng.", "success");
            }
            else if (isApply && ok)
            {
                previewedAppId = null;
                allUninstallApps.RemoveAll(a => a.Id == app.Id);
                ApplyUninstallFilter();
                RefreshDiskInfo();
                UninstallPreviewLog.AppendText(Environment.NewLine + $"✓ Đã gỡ '{app.Name}' thành công.");
                UpdateStatus($"Đã gỡ '{app.Name}' thành công.", "success");
            }
            else
            {
                UpdateStatus("Thao tác chưa hoàn tất. Xem chi tiết trong khung nhật ký bên phải.", "error");
            }
        }
        catch (Exception ex)
        {
            UninstallPreviewLog.AppendText(ex.Message + Environment.NewLine);
            UpdateStatus("Không thể hoàn tất thao tác.", "error");
        }
        finally
        {
            activeProcess = null;
            busy = false;
            currentTaskCancellable = false;
            BusyBar.Visibility = Visibility.Hidden;
            Menu.IsEnabled = true;
            UninstallList.IsEnabled = true;
            UninstallRefreshBtn.IsEnabled = !uninstallLoading;
            UpdateUninstallDetailCard();
        }
    }
}
