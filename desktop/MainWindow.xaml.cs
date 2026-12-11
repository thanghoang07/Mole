using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace DonDia;

public partial class MainWindow : Window
{
    public sealed record Tool(
        string Title,
        string Description,
        string Hint,
        string Action,
        string Command,
        string Icon,
        string? Apply = null,
        string? ExtraLabel = null,
        string? ExtraCommand = null,
        bool ApplyIsAccent = false);

    public sealed class PickerItem
    {
        public required string Id { get; init; }
        public required string Name { get; init; }
        public required string Subtitle { get; init; }
        public required string SizeText { get; init; }
        public required long SizeKb { get; init; }
        public required string Meta { get; init; }
    }

    public sealed class AnalyzeRow
    {
        public required string TypeIcon { get; init; }
        public required string Name { get; init; }
        public required string FullPath { get; init; }
        public required bool IsDir { get; init; }
        public required long Size { get; init; }
        public required string SizeText { get; init; }
        public required double Percent { get; init; }
    }

    public sealed class ProcessRow
    {
        public required string Pid { get; init; }
        public required string Name { get; init; }
        public required double CpuClamped { get; init; }
        public required string CpuText { get; init; }
        public required string MemText { get; init; }
    }

    public sealed class DiskStatusItem
    {
        public required string Mount { get; init; }
        public required string FsType { get; init; }
        public required Visibility ExternalVisibility { get; init; }
        public required double UsedPercent { get; init; }
        public required string PercentText { get; init; }
        public required string UsageText { get; init; }
        public required Brush BarBrush { get; init; }
    }

    public sealed class NetStatusItem
    {
        public required string Name { get; init; }
        public required string Ip { get; init; }
        public required string RxText { get; init; }
        public required string TxText { get; init; }
    }

    private readonly Tool[] tools =
    {
        new("Dọn tệp", "Dọn bộ nhớ đệm, nhật ký và tệp tạm của tài khoản Windows.",
            "", "Bước 1 · Quét xem trước", "clean", "\uE9F5", "Bước 2 · Dọn dẹp…", "Đường dẫn bảo vệ", "protect"),
        new("Gỡ ứng dụng", "Tìm kiếm, so sánh dung lượng và xem trước cách gỡ ứng dụng cùng thư mục còn sót.",
            "Nhấn 'Quét ứng dụng' để tải danh sách ứng dụng Windows đã cài.", "Quét ứng dụng", "uninstall-list", "\uE71D"),
        new("Tối ưu Windows", "Kiểm tra ổ đĩa và các tác vụ bảo trì mạng, bộ nhớ đệm theo quyền hiện tại.",
            "Xem trước để biết bước nào có thể thực hiện với quyền hiện tại.", "Bước 1 · Xem trước", "optimize", "\uE9D9", "Bước 2 · Chạy tối ưu…", null, null, ApplyIsAccent: true),
        new("Phân tích dung lượng", "Xem trực quan dung lượng từng thư mục và các tệp lớn nhất trong thư mục bạn chọn.",
            "Chọn thư mục hoặc ổ đĩa để phân tích.", "Chọn thư mục…", "analyze", "\uE9D2"),
        new("Theo dõi hệ thống", "Theo dõi CPU, RAM, điểm sức khỏe, ổ đĩa, mạng và tiến trình theo thời gian thực.",
            "Nhấn 'Bắt đầu theo dõi' để cập nhật số liệu trực tiếp.", "Bắt đầu theo dõi", "status", "\uEC4A"),
        new("Dọn dự án", "Tìm thư mục build và bộ nhớ đệm nặng trong các dự án phát triển.",
            "Nhấn 'Quét dự án' để tìm các thư mục build có thể dọn.", "Quét dự án", "purge-list", "\uE943", null, "Thư mục quét", "paths"),
        new("Lịch sử", "Xem những thao tác Mole CLI đã ghi nhận trong nhật ký hệ thống.",
            "Nhấn 'Đọc lịch sử' để xem các thao tác gần đây.", "Đọc lịch sử", "history", "\uE81C"),
        new("Quản lý CLI", "Xem phiên bản, trợ giúp và quản lý bản CLI cài riêng trong LocalAppData.",
            "Cập nhật và gỡ chỉ áp dụng cho bản cài riêng trong LocalAppData. Nhánh my-gui được cập nhật qua Git.",
            "Phiên bản & trợ giúp", "about", "\uE756", "Gỡ CLI cài riêng…", "Cập nhật CLI cài riêng…", "update")
    };

    private Tool Current => Menu.SelectedIndex >= 0 && Menu.SelectedIndex < tools.Length ? tools[Menu.SelectedIndex] : tools[0];
    private bool busy;
    private bool stopped;
    private bool currentTaskCancellable;
    private Process? activeProcess;

    // Independent live system monitor state (never blocks tab switching)
    private Process? statusProcess;
    private int statusRunId;
    private bool statusPausedByUser;
    private readonly Queue<double> cpuHistory = new();
    private readonly Queue<double> ramHistory = new();
    private const int SparklineMaxPoints = 30;

    private List<PickerItem> allPickerItems = new();
    private string? previewedTargetId;
    private bool showingLogOverlay;

    private string? analyzedRootPath;
    private List<AnalyzeRow> analyzeEntries = new();
    private List<AnalyzeRow> analyzeLargeFiles = new();
    private string analyzeMode = "entries";

    private static readonly Visibility Hidden = Visibility.Collapsed;

    public MainWindow()
    {
        InitializeComponent();
        DetectPrivileges();
        RefreshDiskInfo();
        Menu.ItemsSource = tools;
        Menu.SelectedIndex = 0;
    }

    private void DetectPrivileges()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            bool isAdmin = principal.IsInRole(WindowsBuiltInRole.Administrator);
            PrivText.Text = isAdmin ? "Quyền: Quản trị viên" : "Quyền: Người dùng chuẩn";
            PrivDot.Fill = new SolidColorBrush(isAdmin ? Color.FromRgb(15, 118, 110) : Color.FromRgb(107, 114, 128));
        }
        catch
        {
            PrivText.Text = "Quyền: Người dùng chuẩn";
        }
    }

    private void RefreshDiskInfo()
    {
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
            var free = drive.AvailableFreeSpace;
            var total = drive.TotalSize;
            var used = total - free;
            var pct = total > 0 ? 100d * used / total : 0d;

            DiskDriveName.Text = $"Ổ đĩa hệ thống ({drive.Name.TrimEnd('\\')})";
            DiskInfo.Text = $"{free / 1073741824d:N1} GiB trống trên tổng số {total / 1073741824d:N1} GiB";
            DiskUsage.Value = pct;
            DiskUsage.Visibility = Visibility.Visible;

            var barColor = pct >= 90 ? Color.FromRgb(220, 38, 38)
                         : pct >= 75 ? Color.FromRgb(217, 119, 6)
                         : Color.FromRgb(5, 150, 105);
            DiskUsage.Foreground = new SolidColorBrush(barColor);

            DiskFreeText.Text = $"{free / 1073741824d:N1} GiB";
            DiskUsedText.Text = $"{used / 1073741824d:N1} GiB";
            DiskTotalText.Text = $"{total / 1073741824d:N1} GiB";
            DiskPercentText.Text = $"{pct:N0}%";
            DiskPercentText.Foreground = new SolidColorBrush(barColor);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiskInfo.Text = "Chưa đọc được dung lượng ổ đĩa.";
            DiskUsage.Visibility = Hidden;
        }
    }

    private void RefreshDisk_Click(object sender, RoutedEventArgs e)
    {
        RefreshDiskInfo();
        UpdateStatus("Đã cập nhật thông tin dung lượng ổ đĩa.", "ready");
    }

    private void UpdateStatus(string message, string state = "default")
    {
        Status.Text = message;
        if (StatusDot == null) return;
        var color = state switch
        {
            "ready" or "success" => Color.FromRgb(16, 185, 129),
            "busy" => Color.FromRgb(245, 158, 11),
            "error" => Color.FromRgb(239, 68, 68),
            "info" => Color.FromRgb(2, 132, 199),
            _ => Color.FromRgb(107, 114, 128)
        };
        StatusDot.Fill = new SolidColorBrush(color);
    }

    private void ShowSummary(string title, string detail, bool isError = false)
    {
        SummaryBanner.Visibility = Visibility.Visible;
        SummaryBanner.Background = new SolidColorBrush(isError ? Color.FromRgb(254, 242, 242) : Color.FromRgb(236, 253, 245));
        SummaryBanner.BorderBrush = new SolidColorBrush(isError ? Color.FromRgb(254, 202, 202) : Color.FromRgb(167, 243, 208));
        SummaryIcon.Text = isError ? "\uE783" : "\uE73E";
        SummaryIcon.Foreground = new SolidColorBrush(isError ? Color.FromRgb(220, 38, 38) : Color.FromRgb(5, 150, 105));
        SummaryTitle.Text = title;
        SummaryTitle.Foreground = new SolidColorBrush(isError ? Color.FromRgb(153, 27, 27) : Color.FromRgb(6, 95, 70));
        SummaryDetail.Text = detail;
        SummaryDetail.Foreground = new SolidColorBrush(isError ? Color.FromRgb(185, 28, 28) : Color.FromRgb(4, 120, 87));
    }

    private void HideAllViews()
    {
        OverviewView.Visibility = Hidden;
        PickerView.Visibility = Hidden;
        AnalyzeView.Visibility = Hidden;
        StatusView.Visibility = Hidden;
        LogContainer.Visibility = Hidden;
    }

    private void ShowActiveToolView()
    {
        HideAllViews();
        if (showingLogOverlay)
        {
            LogContainer.Visibility = Visibility.Visible;
            ToggleLogBtn.Content = "Quay lại giao diện chính";
            return;
        }

        ToggleLogBtn.Content = "Xem nhật ký chi tiết";
        switch (Current.Command)
        {
            case "clean":
                OverviewView.Visibility = Visibility.Visible;
                break;
            case "uninstall-list":
            case "purge-list":
                PickerView.Visibility = Visibility.Visible;
                break;
            case "analyze":
                AnalyzeView.Visibility = Visibility.Visible;
                break;
            case "status":
                StatusView.Visibility = Visibility.Visible;
                break;
            default:
                LogContainer.Visibility = Visibility.Visible;
                break;
        }
    }

    private void ChangePage(object sender, SelectionChangedEventArgs e)
    {
        var page = Current;
        bool isStatusPage = page.Command == "status";

        // Stop live monitor automatically when leaving Status tab; auto-start when entering
        if (!isStatusPage)
        {
            statusPausedByUser = false;
            StopStatusMonitor();
        }

        Heading.Text = page.Title;
        Intro.Text = page.Description;
        ActionBarGrid.Visibility = isStatusPage ? Hidden : Visibility.Visible;
        Scan.Content = page.Action;

        Clean.Content = page.Apply;
        Clean.Visibility = page.Apply == null ? Hidden : Visibility.Visible;
        Clean.Style = (Style)FindResource(page.ApplyIsAccent ? "AccentBtn" : "DangerBtn");
        Clean.IsEnabled = page.Command == "about";

        Extra.Content = page.ExtraLabel;
        Extra.Visibility = page.ExtraLabel == null ? Hidden : Visibility.Visible;

        StepHint.Text = page.Command is "clean" or "optimize"
            ? "Chạy bước 1 để xem trước trước khi mở khóa bước 2."
            : "";

        SummaryBanner.Visibility = Hidden;
        showingLogOverlay = false;

        bool hasRichView = page.Command is "clean" or "uninstall-list" or "purge-list" or "analyze";
        ToggleLogBtn.Visibility = hasRichView ? Visibility.Visible : Hidden;

        if (page.Command is "uninstall-list" or "purge-list")
        {
            allPickerItems.Clear();
            PickerGrid.ItemsSource = null;
            PickerSearch.Text = "";
            PickerCount.Text = "0 mục";
            previewedTargetId = null;
            UpdatePickerSelectionBar();
            PickerApplyBtn.Content = page.Command == "uninstall-list" ? "Gỡ ứng dụng…" : "Xóa thư mục build…";
        }

        Log.Text = page.Hint;
        ShowActiveToolView();

        if (isStatusPage)
        {
            StartStatusMonitor();
        }
        else
        {
            UpdateStatus("Sẵn sàng.", "ready");
        }
    }

    private void ToggleLog_Click(object sender, RoutedEventArgs e)
    {
        showingLogOverlay = !showingLogOverlay;
        ShowActiveToolView();
    }

    private async void RunPrimary(object sender, RoutedEventArgs e)
    {
        if (busy) return;
        string? target = null;
        if (Current.Command == "analyze")
        {
            var picker = new OpenFolderDialog { Title = "Chọn thư mục hoặc ổ đĩa cần phân tích" };
            if (picker.ShowDialog(this) != true) return;
            target = picker.FolderName;
        }
        await RunAsync(Current.Command, target);
    }

    private async void RunApply(object sender, RoutedEventArgs e)
    {
        var command = Current.Command;
        var message = command switch
        {
            "clean" => "Quét lại và xóa các mục đủ điều kiện ở thời điểm hiện tại?",
            "optimize" => "Chạy các bước bảo trì đã xem trước với quyền hiện tại?",
            "about" => "Mở trình gỡ bản Mole CLI cài riêng trên máy?",
            _ => throw new InvalidOperationException()
        };
        if (Confirm(message)) await RunAsync(command == "about" ? "remove" : command + "-apply");
    }

    private async void RunExtra(object sender, RoutedEventArgs e)
    {
        var command = Current.ExtraCommand;
        if (command != null && (command != "update" || Confirm("Cập nhật bản Mole CLI cài riêng trên máy?")))
            await RunAsync(command);
    }

    private void CancelRunning_Click(object sender, RoutedEventArgs e)
    {
        StopActiveProcess();
    }

    private bool Confirm(string message) => MessageBox.Show(this, message, Current.Title,
        MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    private void CopyLog_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(Log.Text)) return;
        try
        {
            Clipboard.SetText(Log.Text);
            UpdateStatus("Đã sao chép nhật ký vào bộ nhớ tạm.", "success");
        }
        catch
        {
            UpdateStatus("Không thể sao chép vào bộ nhớ tạm.", "error");
        }
    }

    private void ClearLog_Click(object sender, RoutedEventArgs e)
    {
        Log.Clear();
        UpdateStatus("Đã xóa nội dung nhật ký.", "ready");
    }

    // --- Interactive Picker (Uninstall & Purge) ---

    private void PickerFilterChanged(object sender, EventArgs e)
    {
        if (PickerGrid == null || allPickerItems == null) return;
        var q = (PickerSearch?.Text ?? "").Trim();
        IEnumerable<PickerItem> filtered = allPickerItems;
        if (!string.IsNullOrEmpty(q))
        {
            filtered = filtered.Where(x =>
                x.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                x.Subtitle.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                x.Meta.Contains(q, StringComparison.OrdinalIgnoreCase));
        }

        bool sortBySize = PickerSort == null || PickerSort.SelectedIndex == 0;
        var list = (sortBySize
            ? filtered.OrderByDescending(x => x.SizeKb).ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
            : filtered.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)).ToList();

        PickerGrid.ItemsSource = list;
        PickerCount.Text = $"{list.Count} mục";
    }

    private void PickerSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdatePickerSelectionBar();
    }

    private void UpdatePickerSelectionBar()
    {
        var item = PickerGrid?.SelectedItem as PickerItem;
        if (item == null)
        {
            PickerSelectedTitle.Text = "Chọn một mục trong danh sách để xem trước";
            PickerSelectedSub.Text = "Xem trước giúp kiểm tra chính xác phương thức gỡ hoặc các thư mục sẽ bị xóa.";
            PickerPreviewBtn.IsEnabled = false;
            PickerApplyBtn.IsEnabled = false;
            return;
        }

        PickerSelectedTitle.Text = $"{item.Name}  ({item.SizeText})";
        PickerSelectedSub.Text = string.IsNullOrWhiteSpace(item.Meta) ? item.Subtitle : $"{item.Subtitle} · {item.Meta}";
        PickerPreviewBtn.IsEnabled = !busy;
        PickerApplyBtn.IsEnabled = !busy && previewedTargetId == item.Id;
    }

    private async void PickerPreview_Click(object sender, RoutedEventArgs e)
    {
        if (PickerGrid.SelectedItem is not PickerItem item) return;
        var cmd = Current.Command == "uninstall-list" ? "uninstall-preview" : "purge-preview";
        await RunAsync(cmd, item.Id);
    }

    private async void PickerApply_Click(object sender, RoutedEventArgs e)
    {
        if (PickerGrid.SelectedItem is not PickerItem item) return;
        bool isApp = Current.Command == "uninstall-list";
        string question = isApp
            ? $"Gỡ ứng dụng '{item.Name}' ({item.Meta}) và xử lý thư mục còn sót?"
            : $"Xóa vĩnh viễn các thư mục build đã liệt kê trong dự án '{item.Name}' ({item.SizeText})?";
        if (!Confirm(question)) return;

        var cmd = isApp ? "uninstall-apply" : "purge-apply";
        await RunAsync(cmd, item.Id);
    }

    // --- Analyze View ---

    private void AnalyzeSwitchTab(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag)
        {
            analyzeMode = tag;
            RefreshAnalyzeGrid();
        }
    }

    private void RefreshAnalyzeGrid()
    {
        AnalyzeGrid.ItemsSource = analyzeMode == "large" ? analyzeLargeFiles : analyzeEntries;
        AnalyzeTabEntries.FontWeight = analyzeMode == "entries" ? FontWeights.Bold : FontWeights.Normal;
        AnalyzeTabLarge.FontWeight = analyzeMode == "large" ? FontWeights.Bold : FontWeights.Normal;
    }

    private void AnalyzeOpenExplorer_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(analyzedRootPath) && Directory.Exists(analyzedRootPath))
            OpenInExplorer(analyzedRootPath, selectItem: false);
    }

    private void AnalyzeGrid_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (AnalyzeGrid.SelectedItem is AnalyzeRow row && !string.IsNullOrWhiteSpace(row.FullPath))
            OpenInExplorer(row.FullPath, selectItem: !row.IsDir);
    }

    private static void OpenInExplorer(string path, bool selectItem)
    {
        try
        {
            var psi = new ProcessStartInfo { FileName = "explorer.exe", UseShellExecute = false };
            if (selectItem)
            {
                psi.ArgumentList.Add("/select," + path);
            }
            else
            {
                psi.ArgumentList.Add(path);
            }
            Process.Start(psi);
        }
        catch { }
    }

    // --- Core Execution Engine ---

    private static bool IsCancellableCommand(string command) =>
        command is "clean" or "optimize" or "analyze" or "status"
            or "uninstall-list" or "purge-list"
            or "uninstall-preview" or "purge-preview"
            or "history" or "about";

    private async Task RunAsync(string command, string? target = null)
    {
        if (busy) return;
        busy = true;
        stopped = false;
        currentTaskCancellable = IsCancellableCommand(command);
        bool live = command == "status";
        bool jsonTask = command is "analyze" or "uninstall-list" or "purge-list";

        Menu.IsEnabled = Clean.IsEnabled = Extra.IsEnabled = Scan.IsEnabled = false;
        PickerPreviewBtn.IsEnabled = PickerApplyBtn.IsEnabled = false;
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
            var root = new DirectoryInfo(AppContext.BaseDirectory);
            while (root != null && !File.Exists(Path.Combine(root.FullName, "mole.ps1"))) root = root.Parent;
            if (root == null) throw new IOException("Không tìm thấy thư mục mã nguồn (mole.ps1).");

            var start = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                WorkingDirectory = root.FullName,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            foreach (var arg in new[] { "-NoProfile", "-STA", "-NonInteractive", "-File",
                Path.Combine(root.FullName, "desktop", "tools.ps1"), command })
            {
                start.ArgumentList.Add(arg);
            }
            if (target != null) start.ArgumentList.Add(target);

            using var process = Process.Start(start) ?? throw new IOException("Không thể mở PowerShell.");
            activeProcess = process;

            var stderr = process.StandardError.ReadToEndAsync();
            string? line;
            while ((line = await process.StandardOutput.ReadLineAsync()) != null)
            {
                if (live && line.StartsWith("===STATUS===", StringComparison.Ordinal))
                {
                    RenderStatusSnapshot(line.Substring("===STATUS===".Length));
                    continue;
                }
                if (jsonTask && line.StartsWith("===JSON===", StringComparison.Ordinal))
                {
                    jsonPayload = line.Substring("===JSON===".Length);
                    continue;
                }
                var cleanLine = Regex.Replace(line, @"\x1b\[[0-?]*[ -/]*[@-~]", "");
                Log.AppendText(cleanLine + Environment.NewLine);
                if (!live) Log.ScrollToEnd();
            }

            await process.WaitForExitAsync();
            var errors = await stderr;
            if (!string.IsNullOrWhiteSpace(errors)) Log.AppendText(errors);

            bool ok = !stopped && process.ExitCode == 0 && string.IsNullOrWhiteSpace(errors);

            if (stopped)
            {
                UpdateStatus(live ? "Đã dừng theo dõi hệ thống." : "Đã hủy tác vụ.", "info");
                return;
            }

            // Command-specific UI handling
            if (command is "clean" or "optimize")
            {
                ok &= Log.Text.Contains("Dry run complete") && !Log.Text.Contains("Cleanup error:");
                Clean.IsEnabled = ok;
                StepHint.Text = ok
                    ? "Đã xem trước xong. Bạn có thể nhấn bước 2 để thực thi."
                    : "Chưa đủ điều kiện mở khóa bước 2. Xem nhật ký chi tiết.";

                var summaryLine = ExtractSummaryLine(Log.Text);
                ShowSummary(
                    ok ? "Quét xem trước hoàn tất (chưa thay đổi hệ thống)" : "Quét xem trước chưa hoàn tất",
                    ok ? (string.IsNullOrWhiteSpace(summaryLine) ? "Kiểm tra nhật ký chi tiết ở dưới rồi nhấn Bước 2 nếu muốn thực thi." : summaryLine)
                       : "Có cảnh báo hoặc lỗi xảy ra trong quá trình quét. Xem nhật ký bên dưới.",
                    isError: !ok);
            }
            else if (command == "clean-apply")
            {
                ok &= Log.Text.Contains("Cleanup complete") && !Log.Text.Contains("Cleanup error:");
                RefreshDiskInfo();
                ShowSummary(
                    ok ? "Dọn dẹp hoàn tất" : "Dọn dẹp chưa hoàn tất",
                    ok ? "Dung lượng ổ đĩa đã được làm mới. Xem chi tiết các mục đã xử lý trong nhật ký." : "Một số mục gặp lỗi. Xem chi tiết bên dưới.",
                    isError: !ok);
            }
            else if (command == "uninstall-list" && ok && jsonPayload != null)
            {
                LoadUninstallList(jsonPayload);
                showingLogOverlay = false;
                ShowActiveToolView();
            }
            else if (command == "purge-list" && ok && jsonPayload != null)
            {
                LoadPurgeList(jsonPayload);
                showingLogOverlay = false;
                ShowActiveToolView();
            }
            else if (command is "uninstall-preview" or "purge-preview")
            {
                if (ok && target != null)
                {
                    previewedTargetId = target;
                    ShowSummary("Đã xem trước mục đã chọn",
                        "Kiểm tra chi tiết trong nhật ký bên dưới, sau đó bấm 'Quay lại giao diện chính' để thực thi.",
                        isError: false);
                }
            }
            else if (command is "uninstall-apply" or "purge-apply")
            {
                previewedTargetId = null;
                RefreshDiskInfo();
                ShowSummary(ok ? "Đã thực thi xong" : "Chưa hoàn tất",
                    ok ? "Thao tác đã hoàn tất và ghi vào nhật ký hệ thống." : "Kiểm tra chi tiết lỗi trong nhật ký bên dưới.",
                    isError: !ok);
            }
            else if (command == "analyze" && ok && jsonPayload != null)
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
            if (Current.Command == "about") Clean.IsEnabled = true;
            UpdatePickerSelectionBar();
        }
    }

    private static string ExtractSummaryLine(string logText)
    {
        var lines = logText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var line in lines.Reverse())
        {
            var trimmed = line.Trim();
            if (trimmed.Contains("freed", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Contains("reclaim", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Contains("Dry run complete", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Contains("Total", StringComparison.OrdinalIgnoreCase))
            {
                return trimmed;
            }
        }
        return "";
    }

    // --- JSON Parsers for Native Views ---

    private void LoadUninstallList(string json)
    {
        var list = new List<PickerItem>();
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var elements = root.ValueKind == JsonValueKind.Array ? root.EnumerateArray().ToList() : new List<JsonElement> { root };
        foreach (var el in elements)
        {
            if (el.ValueKind != JsonValueKind.Object) continue;
            var id = GetStr(el, "id");
            if (string.IsNullOrWhiteSpace(id)) continue;
            var pub = GetStr(el, "publisher");
            var ver = GetStr(el, "version");
            var subtitle = string.IsNullOrWhiteSpace(pub) ? (string.IsNullOrWhiteSpace(ver) ? "—" : $"v{ver}")
                         : (string.IsNullOrWhiteSpace(ver) ? pub : $"{pub} · v{ver}");
            list.Add(new PickerItem
            {
                Id = id,
                Name = GetStr(el, "name"),
                Subtitle = subtitle,
                SizeKb = GetLong(el, "size_kb"),
                SizeText = GetStr(el, "size_text"),
                Meta = GetStr(el, "method")
            });
        }
        allPickerItems = list;
        previewedTargetId = null;
        PickerFilterChanged(this, EventArgs.Empty);
        UpdatePickerSelectionBar();
    }

    private void LoadPurgeList(string json)
    {
        var list = new List<PickerItem>();
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var elements = root.ValueKind == JsonValueKind.Array ? root.EnumerateArray().ToList() : new List<JsonElement> { root };
        foreach (var el in elements)
        {
            if (el.ValueKind != JsonValueKind.Object) continue;
            var path = GetStr(el, "path");
            if (string.IsNullOrWhiteSpace(path)) continue;
            var count = GetLong(el, "artifact_count");
            list.Add(new PickerItem
            {
                Id = path,
                Name = Path.GetFileName(path.TrimEnd('\\')) is { Length: > 0 } n ? n : path,
                Subtitle = $"{count} thư mục build/cache",
                SizeKb = GetLong(el, "total_size_kb"),
                SizeText = GetStr(el, "total_size"),
                Meta = GetStr(el, "display_path")
            });
        }
        allPickerItems = list;
        previewedTargetId = null;
        PickerFilterChanged(this, EventArgs.Empty);
        UpdatePickerSelectionBar();
    }

    private void LoadAnalyzeResult(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        analyzedRootPath = GetStr(root, "path");
        long totalSize = GetLong(root, "total_size");
        string scanStatus = GetStr(root, "scan_status");

        AnalyzePathText.Text = analyzedRootPath;
        AnalyzeMetaText.Text = $"Tổng dung lượng: {FormatBytes(totalSize)}  ·  Trạng thái quét: {scanStatus}";
        AnalyzeOpenBtn.IsEnabled = !string.IsNullOrWhiteSpace(analyzedRootPath) && Directory.Exists(analyzedRootPath);

        analyzeEntries = new List<AnalyzeRow>();
        if (root.TryGetProperty("entries", out var entriesEl) && entriesEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var e in entriesEl.EnumerateArray())
            {
                long sz = GetLong(e, "size");
                bool isDir = e.TryGetProperty("is_dir", out var d) && d.ValueKind == JsonValueKind.True;
                double pct = totalSize > 0 ? Math.Min(100, Math.Max(0, 100d * sz / totalSize)) : 0;
                analyzeEntries.Add(new AnalyzeRow
                {
                    TypeIcon = isDir ? "\uE8B7" : "\uE8A5",
                    Name = GetStr(e, "name"),
                    FullPath = GetStr(e, "path"),
                    IsDir = isDir,
                    Size = sz,
                    SizeText = FormatBytes(sz),
                    Percent = pct
                });
            }
        }

        analyzeLargeFiles = new List<AnalyzeRow>();
        if (root.TryGetProperty("large_files", out var largeEl) && largeEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var f in largeEl.EnumerateArray())
            {
                long sz = GetLong(f, "size");
                double pct = totalSize > 0 ? Math.Min(100, Math.Max(0, 100d * sz / totalSize)) : 0;
                analyzeLargeFiles.Add(new AnalyzeRow
                {
                    TypeIcon = "\uE8A5",
                    Name = GetStr(f, "path"),
                    FullPath = GetStr(f, "path"),
                    IsDir = false,
                    Size = sz,
                    SizeText = FormatBytes(sz),
                    Percent = pct
                });
            }
        }

        analyzeMode = "entries";
        RefreshAnalyzeGrid();
    }

    // --- Independent Live System Monitor (Auto-run, non-blocking) ---

    private void StatusPause_Click(object sender, RoutedEventArgs e)
    {
        if (statusPausedByUser)
        {
            statusPausedByUser = false;
            StartStatusMonitor();
        }
        else
        {
            statusPausedByUser = true;
            StopStatusMonitor();
            SetStatusLiveUi(running: false, paused: true);
            UpdateStatus("Đã tạm dừng cập nhật số liệu hệ thống.", "info");
        }
    }

    private void SetStatusLiveUi(bool running, bool paused)
    {
        if (running)
        {
            StatusLivePill.Background = new SolidColorBrush(Color.FromRgb(236, 253, 245));
            StatusLivePill.BorderBrush = new SolidColorBrush(Color.FromRgb(167, 243, 208));
            StatusLiveDot.Fill = new SolidColorBrush(Color.FromRgb(16, 185, 129));
            StatusLiveLabel.Text = "Trực tiếp";
            StatusLiveLabel.Foreground = new SolidColorBrush(Color.FromRgb(6, 95, 70));
            StatusPauseBtn.Content = "Tạm dừng";
        }
        else
        {
            StatusLivePill.Background = new SolidColorBrush(Color.FromRgb(243, 244, 246));
            StatusLivePill.BorderBrush = new SolidColorBrush(Color.FromRgb(209, 213, 219));
            StatusLiveDot.Fill = new SolidColorBrush(Color.FromRgb(107, 114, 128));
            StatusLiveLabel.Text = paused ? "Tạm dừng" : "Đã dừng";
            StatusLiveLabel.Foreground = new SolidColorBrush(Color.FromRgb(75, 85, 99));
            StatusPauseBtn.Content = "Tiếp tục";
        }
    }

    private void StartStatusMonitor()
    {
        StopStatusMonitor();
        int runId = Interlocked.Increment(ref statusRunId);
        SetStatusLiveUi(running: true, paused: false);
        UpdateStatus("Đang theo dõi hệ thống theo thời gian thực… (có thể chuyển tab tự do)", "ready");
        _ = RunStatusLoopAsync(runId);
    }

    private void StopStatusMonitor()
    {
        Interlocked.Increment(ref statusRunId);
        var proc = statusProcess;
        statusProcess = null;
        if (proc != null)
        {
            try
            {
                if (!proc.HasExited) proc.Kill(entireProcessTree: true);
            }
            catch { }
            try { proc.Dispose(); } catch { }
        }
    }

    private async Task RunStatusLoopAsync(int runId)
    {
        try
        {
            var root = new DirectoryInfo(AppContext.BaseDirectory);
            while (root != null && !File.Exists(Path.Combine(root.FullName, "mole.ps1"))) root = root.Parent;
            if (root == null) return;

            var statusExe = Path.Combine(root.FullName, "bin", "status.exe");
            ProcessStartInfo start;
            bool directExe = File.Exists(statusExe);
            if (directExe)
            {
                start = new ProcessStartInfo
                {
                    FileName = statusExe,
                    WorkingDirectory = root.FullName,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };
                start.ArgumentList.Add("--watch");
                start.ArgumentList.Add("--interval=2s");
            }
            else
            {
                start = new ProcessStartInfo
                {
                    FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                    WorkingDirectory = root.FullName,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };
                foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-File",
                    Path.Combine(root.FullName, "desktop", "tools.ps1"), "status" })
                {
                    start.ArgumentList.Add(arg);
                }
            }

            var process = Process.Start(start);
            if (process == null) return;
            if (runId != statusRunId)
            {
                try { process.Kill(entireProcessTree: true); process.Dispose(); } catch { }
                return;
            }
            statusProcess = process;

            string? line;
            while (runId == statusRunId && (line = await process.StandardOutput.ReadLineAsync()) != null)
            {
                if (runId != statusRunId) break;
                if (string.IsNullOrWhiteSpace(line)) continue;
                var json = line.StartsWith("===STATUS===", StringComparison.Ordinal)
                    ? line.Substring("===STATUS===".Length)
                    : line.Trim();
                if (json.StartsWith("{", StringComparison.Ordinal))
                {
                    RenderStatusSnapshot(json);
                }
            }
        }
        catch
        {
            if (runId == statusRunId && Current.Command == "status")
            {
                SetStatusLiveUi(running: false, paused: false);
                UpdateStatus("Không thể kết nối công cụ theo dõi hệ thống.", "error");
            }
        }
    }

    private void UpdateSparkline(System.Windows.Shapes.Polyline polyline, Canvas canvas, Queue<double> history, double value)
    {
        history.Enqueue(Math.Clamp(value, 0, 100));
        while (history.Count > SparklineMaxPoints) history.Dequeue();

        double w = canvas.ActualWidth > 10 ? canvas.ActualWidth : 220;
        double h = canvas.ActualHeight > 10 ? canvas.ActualHeight : 34;

        var pts = new PointCollection();
        var arr = history.ToArray();
        int count = arr.Length;
        if (count == 1)
        {
            double y = h - (arr[0] / 100d) * (h - 4) - 2;
            pts.Add(new Point(0, y));
            pts.Add(new Point(w, y));
        }
        else
        {
            double step = w / (SparklineMaxPoints - 1);
            double startX = w - (count - 1) * step;
            for (int i = 0; i < count; i++)
            {
                double x = startX + i * step;
                double y = h - (arr[i] / 100d) * (h - 4) - 2;
                pts.Add(new Point(x, y));
            }
        }
        polyline.Points = pts;
    }

    private void RenderStatusSnapshot(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            string host = GetStr(root, "host");
            string uptime = GetStr(root, "uptime");
            long procsCount = GetLong(root, "procs");

            string model = "";
            string cpuModel = "";
            string osVer = "";
            if (root.TryGetProperty("hardware", out var hw) && hw.ValueKind == JsonValueKind.Object)
            {
                model = GetStr(hw, "model");
                cpuModel = GetStr(hw, "cpu_model");
                osVer = GetStr(hw, "os_version");
            }

            StatusHostText.Text = string.IsNullOrWhiteSpace(model) ? host : $"{host}  ·  {model}";
            var subParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(cpuModel)) subParts.Add(cpuModel);
            if (!string.IsNullOrWhiteSpace(osVer)) subParts.Add(osVer);
            StatusHardwareSub.Text = subParts.Count > 0 ? string.Join("  ·  ", subParts) : GetStr(root, "platform");

            var upParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(uptime)) upParts.Add($"Hoạt động: {uptime}");
            if (procsCount > 0) upParts.Add($"{procsCount} tiến trình");
            StatusUptimeText.Text = string.Join("  ·  ", upParts);
            StatusTimeText.Text = $"Cập nhật lúc {DateTime.Now:HH:mm:ss}";

            // CPU
            double cpu = 0;
            if (root.TryGetProperty("cpu", out var cpuEl) && cpuEl.ValueKind == JsonValueKind.Object)
            {
                cpu = GetDouble(cpuEl, "usage");
                long cores = GetLong(cpuEl, "core_count");
                long logical = GetLong(cpuEl, "logical_cpu");
                CpuCoresText.Text = cores > 0 ? $"{cores} nhân / {logical} luồng" : "";
            }
            CpuValText.Text = $"{cpu:N1}%";
            CpuBar.Value = Math.Clamp(cpu, 0, 100);
            UpdateSparkline(CpuSparkline, CpuSparkCanvas, cpuHistory, cpu);

            // RAM
            double memPct = 0;
            if (root.TryGetProperty("memory", out var memEl) && memEl.ValueKind == JsonValueKind.Object)
            {
                memPct = GetDouble(memEl, "used_percent");
                long used = GetLong(memEl, "used");
                long total = GetLong(memEl, "total");
                long avail = GetLong(memEl, "available");
                long cached = GetLong(memEl, "cached");
                RamValText.Text = $"{memPct:N1}%";
                RamDetailText.Text = $"{FormatBytes(used)} / {FormatBytes(total)}";
                RamBar.Value = Math.Clamp(memPct, 0, 100);
                RamExtraText.Text = $"Còn trống: {FormatBytes(avail)}  ·  Đệm: {FormatBytes(cached)}";
            }
            UpdateSparkline(RamSparkline, RamSparkCanvas, ramHistory, memPct);

            // Health Score
            double health = GetDouble(root, "health_score");
            string healthMsg = GetStr(root, "health_score_msg") switch
            {
                "Excellent" => "Rất tốt",
                "Good" => "Ổn định",
                "Fair" => "Trung bình",
                "Poor" => "Cần chú ý",
                var s when !string.IsNullOrWhiteSpace(s) => s,
                _ => health >= 80 ? "Rất tốt" : health >= 60 ? "Ổn định" : "Cần chú ý"
            };
            HealthValText.Text = $"{health:N0}";
            HealthMsgText.Text = healthMsg;
            HealthBar.Value = Math.Clamp(health, 0, 100);
            var hColor = health >= 80 ? Color.FromRgb(5, 150, 105)
                       : health >= 60 ? Color.FromRgb(217, 119, 6)
                       : Color.FromRgb(220, 38, 38);
            var hBg = health >= 80 ? Color.FromRgb(236, 253, 245)
                    : health >= 60 ? Color.FromRgb(254, 243, 199)
                    : Color.FromRgb(254, 226, 226);
            HealthValText.Foreground = new SolidColorBrush(hColor);
            HealthBar.Foreground = new SolidColorBrush(hColor);
            HealthMsgText.Foreground = new SolidColorBrush(hColor);
            HealthBadge.Background = new SolidColorBrush(hBg);

            // Disk I/O
            if (root.TryGetProperty("disk_io", out var ioEl) && ioEl.ValueKind == JsonValueKind.Object)
            {
                double r = GetDouble(ioEl, "read_rate");
                double w = GetDouble(ioEl, "write_rate");
                StatusDiskIoText.Text = $"Đọc: {r:N1} MB/s  ·  Ghi: {w:N1} MB/s";
            }

            // Disks Visual Cards
            var diskItems = new List<DiskStatusItem>();
            if (root.TryGetProperty("disks", out var disksEl) && disksEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var d in disksEl.EnumerateArray())
                {
                    double pct = GetDouble(d, "used_percent");
                    long used = GetLong(d, "used");
                    long total = GetLong(d, "total");
                    bool ext = d.TryGetProperty("external", out var extEl) && extEl.ValueKind == JsonValueKind.True;
                    var color = pct >= 90 ? Color.FromRgb(220, 38, 38)
                              : pct >= 75 ? Color.FromRgb(217, 119, 6)
                              : Color.FromRgb(15, 118, 110);
                    diskItems.Add(new DiskStatusItem
                    {
                        Mount = GetStr(d, "device") is { Length: > 0 } dev ? dev : GetStr(d, "mount"),
                        FsType = GetStr(d, "fstype"),
                        ExternalVisibility = ext ? Visibility.Visible : Hidden,
                        UsedPercent = Math.Clamp(pct, 0, 100),
                        PercentText = $"{pct:N1}%",
                        UsageText = $"{FormatBytes(used)} / {FormatBytes(total)} đã dùng",
                        BarBrush = new SolidColorBrush(color)
                    });
                }
            }
            StatusDisksList.ItemsSource = diskItems;

            // Network Cards
            var netItems = new List<NetStatusItem>();
            if (root.TryGetProperty("network", out var netEl) && netEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var n in netEl.EnumerateArray())
                {
                    var ip = GetStr(n, "ip");
                    netItems.Add(new NetStatusItem
                    {
                        Name = GetStr(n, "name"),
                        Ip = string.IsNullOrWhiteSpace(ip) ? "Chưa có IP" : $"IP: {ip}",
                        RxText = $"↓ {GetDouble(n, "rx_rate_mbs"):N2} MB/s",
                        TxText = $"↑ {GetDouble(n, "tx_rate_mbs"):N2} MB/s"
                    });
                }
            }
            StatusNetList.ItemsSource = netItems;

            // Top Processes
            var procs = new List<ProcessRow>();
            if (root.TryGetProperty("top_processes", out var procsEl) && procsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var p in procsEl.EnumerateArray().Take(10))
                {
                    double pCpu = GetDouble(p, "cpu");
                    procs.Add(new ProcessRow
                    {
                        Pid = GetLong(p, "pid").ToString(),
                        Name = GetStr(p, "name"),
                        CpuClamped = Math.Clamp(pCpu, 0, 100),
                        CpuText = $"{pCpu:N1}%",
                        MemText = FormatBytes(GetLong(p, "memory_bytes"))
                    });
                }
            }
            ProcessGrid.ItemsSource = procs;
        }
        catch { }
    }

    private static string GetStr(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static long GetLong(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.TryGetInt64(out var n) ? n : 0L;

    private static double GetDouble(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.TryGetDouble(out var n) ? n : 0d;

    private static string FormatBytes(long bytes)
    {
        if (bytes >= 1073741824L) return $"{bytes / 1073741824d:N2} GiB";
        if (bytes >= 1048576L) return $"{bytes / 1048576d:N1} MiB";
        if (bytes >= 1024L) return $"{bytes / 1024d:N0} KiB";
        return $"{bytes} B";
    }

    private void StopActiveProcess()
    {
        if (activeProcess is not { HasExited: false }) return;
        stopped = true;
        try { activeProcess.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
        CancelBtn.IsEnabled = false;
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        StopStatusMonitor();
        if (!busy) return;
        if (currentTaskCancellable && activeProcess != null)
        {
            StopActiveProcess();
            return;
        }
        e.Cancel = true;
        MessageBox.Show(this, "Vui lòng đợi thao tác thực thi hiện tại hoàn tất để đảm bảo an toàn.", "Dọn đĩa");
    }
}
