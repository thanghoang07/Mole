using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace DonDia;

public partial class MainWindow : Window
{

    private readonly Tool[] tools =
    {
        new("Dọn tệp", "Dọn bộ nhớ đệm, nhật ký và tệp tạm của tài khoản Windows.",
            "", "Bước 1 · Quét xem trước", ToolCommand.Clean, "\uE9F5", "Bước 2 · Dọn dẹp…", "Đường dẫn bảo vệ", ToolCommand.Protect),
        new("Gỡ ứng dụng", "Tìm kiếm, so sánh dung lượng và xem trước cách gỡ ứng dụng cùng thư mục còn sót.",
            "Nhấn 'Quét ứng dụng' để tải danh sách ứng dụng Windows đã cài.", "Quét ứng dụng", ToolCommand.UninstallList, "\uE71D"),
        new("Tối ưu Windows", "Kiểm tra ổ đĩa và các tác vụ bảo trì mạng, bộ nhớ đệm theo quyền hiện tại.",
            "Xem trước để biết bước nào có thể thực hiện với quyền hiện tại.", "Bước 1 · Xem trước", ToolCommand.Optimize, "\uE9D9", "Bước 2 · Chạy tối ưu…", null, null, ApplyIsAccent: true),
        new("Phân tích dung lượng", "Xem trực quan dung lượng từng thư mục và các tệp lớn nhất trong thư mục bạn chọn.",
            "Chọn thư mục hoặc ổ đĩa để phân tích.", "Chọn thư mục…", ToolCommand.Analyze, "\uE9D2"),
        new("Theo dõi hệ thống", "Theo dõi CPU, RAM, điểm sức khỏe, ổ đĩa, mạng và tiến trình theo thời gian thực.",
            "Nhấn 'Bắt đầu theo dõi' để cập nhật số liệu trực tiếp.", "Bắt đầu theo dõi", ToolCommand.Status, "\uEC4A"),
        new("Dọn dự án", "Tìm thư mục build và bộ nhớ đệm nặng trong các dự án phát triển.",
            "Nhấn 'Quét dự án' để tìm các thư mục build có thể dọn.", "Quét dự án", ToolCommand.PurgeList, "\uE943", null, "Thư mục quét", ToolCommand.Paths),
        new("Lịch sử", "Xem những thao tác Mole CLI đã ghi nhận trong nhật ký hệ thống.",
            "Nhấn 'Đọc lịch sử' để xem các thao tác gần đây.", "Đọc lịch sử", ToolCommand.History, "\uE81C"),
        new("Quản lý CLI", "Xem phiên bản, trợ giúp và quản lý bản CLI cài riêng trong LocalAppData.",
            "Cập nhật và gỡ chỉ áp dụng cho bản cài riêng trong LocalAppData. Nhánh my-gui được cập nhật qua Git.",
            "Phiên bản & trợ giúp", ToolCommand.About, "\uE756", "Gỡ CLI cài riêng…", "Cập nhật CLI cài riêng…", ToolCommand.Update)
    };

    private Tool Current => Menu.SelectedIndex >= 0 && Menu.SelectedIndex < tools.Length ? tools[Menu.SelectedIndex] : tools[0];
    private bool busy;
    private bool stopped;
    private bool currentTaskCancellable;
    private Process? activeProcess;

    private bool isAdministrator;

    private bool showingLogOverlay;

    private static readonly Visibility Hidden = Visibility.Collapsed;

    public MainWindow()
    {
        InitializeComponent();
        DetectPrivileges();
        RefreshDiskInfo();
        PopulateAnalyzeQuickTargets();
        Menu.ItemsSource = tools;
        Menu.SelectedIndex = 0;
    }

    private void DetectPrivileges()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            isAdministrator = principal.IsInRole(WindowsBuiltInRole.Administrator);
            PrivText.Text = isAdministrator ? "Quyền: Quản trị viên" : "Quyền: Người dùng chuẩn";
            PrivDot.Fill = isAdministrator ? Palette.Teal700 : Palette.Gray500;
        }
        catch
        {
            isAdministrator = false;
            PrivText.Text = "Quyền: Người dùng chuẩn";
        }
        ConfigureOptimizePrivilegeBanner();
    }

    private void ConfigureOptimizePrivilegeBanner()
    {
        if (OptPrivBanner == null) return;
        if (isAdministrator)
        {
            OptPrivBanner.Background = Palette.Emerald50;
            OptPrivBanner.BorderBrush = Palette.Emerald200;
            OptPrivIcon.Text = "\uE73E";
            OptPrivIcon.Foreground = Palette.Emerald600;
            OptPrivTitle.Text = "Đang có đầy đủ quyền Quản trị viên (Administrator)";
            OptPrivTitle.Foreground = Palette.Emerald800;
            OptPrivDesc.Text = "Tất cả các bước bảo trì hệ thống (Tối ưu ổ đĩa, Mạng, DNS, Kiểm tra tệp hệ thống SFC) đều khả dụng.";
            OptPrivDesc.Foreground = Palette.Emerald700;
            OptRelaunchAdminBtn.Visibility = Hidden;
        }
        else
        {
            OptPrivBanner.Background = Palette.Amber50;
            OptPrivBanner.BorderBrush = Palette.Amber200;
            OptPrivIcon.Text = "\uE7BA";
            OptPrivIcon.Foreground = Palette.Amber600;
            OptPrivTitle.Text = "Đang chạy với quyền Người dùng chuẩn";
            OptPrivTitle.Foreground = Palette.Amber800;
            OptPrivDesc.Text = "Các bước Tối ưu ổ đĩa, Tối ưu mạng và Kiểm tra tệp hệ thống (SFC) cần quyền Quản trị viên để thực thi.";
            OptPrivDesc.Foreground = Palette.Amber700;
            OptRelaunchAdminBtn.Visibility = Visibility.Visible;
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

            var barBrush = Palette.ForUsage(pct, Palette.Emerald600);
            DiskUsage.Foreground = barBrush;

            DiskFreeText.Text = $"{free / 1073741824d:N1} GiB";
            DiskUsedText.Text = $"{used / 1073741824d:N1} GiB";
            DiskTotalText.Text = $"{total / 1073741824d:N1} GiB";
            DiskPercentText.Text = $"{pct:N0}%";
            DiskPercentText.Foreground = barBrush;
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
        StatusDot.Fill = state switch
        {
            "ready" or "success" => Palette.Emerald500,
            "busy" => Palette.Amber500,
            "error" => Palette.Red500,
            "info" => Palette.Sky600,
            _ => Palette.Gray500
        };
    }

    private void ShowSummary(string title, string detail, bool isError = false)
    {
        SummaryBanner.Visibility = Visibility.Visible;
        SummaryBanner.Background = isError ? Palette.Red50 : Palette.Emerald50;
        SummaryBanner.BorderBrush = isError ? Palette.Red200 : Palette.Emerald200;
        SummaryIcon.Text = isError ? "\uE783" : "\uE73E";
        SummaryIcon.Foreground = isError ? Palette.Red600 : Palette.Emerald600;
        SummaryTitle.Text = title;
        SummaryTitle.Foreground = isError ? Palette.Red800 : Palette.Emerald800;
        SummaryDetail.Text = detail;
        SummaryDetail.Foreground = isError ? Palette.Red700 : Palette.Emerald700;
    }

    private void HideAllViews()
    {
        OverviewView.Visibility = Hidden;
        UninstallView.Visibility = Hidden;
        OptimizeView.Visibility = Hidden;
        PurgeView.Visibility = Hidden;
        AnalyzeView.Visibility = Hidden;
        StatusView.Visibility = Hidden;
        LogContainer.Visibility = Hidden;
    }

    private void ShowActiveToolView()
    {
        HideAllViews();
        bool selfContained = ToolCommand.HasOwnView(Current.Command);
        if (showingLogOverlay)
        {
            LogContainer.Visibility = Visibility.Visible;
            if (selfContained)
            {
                ActionBarGrid.Visibility = Visibility.Visible;
                Scan.Visibility = Hidden;
                Clean.Visibility = Hidden;
                Extra.Visibility = Hidden;
                StepHint.Text = "";
                ToggleLogBtn.Visibility = Visibility.Visible;
            }
            ToggleLogBtn.Content = "Quay lại giao diện chính";
            return;
        }

        if (selfContained)
        {
            ActionBarGrid.Visibility = Hidden;
        }
        else
        {
            ActionBarGrid.Visibility = Visibility.Visible;
            Scan.Visibility = Visibility.Visible;
        }

        ToggleLogBtn.Content = "Xem nhật ký chi tiết";
        switch (Current.Command)
        {
            case ToolCommand.Clean:
                OverviewView.Visibility = Visibility.Visible;
                break;
            case ToolCommand.UninstallList:
                UninstallView.Visibility = Visibility.Visible;
                break;
            case ToolCommand.Optimize:
                OptimizeView.Visibility = Visibility.Visible;
                break;
            case ToolCommand.PurgeList:
                PurgeView.Visibility = Visibility.Visible;
                break;
            case ToolCommand.Analyze:
                AnalyzeView.Visibility = Visibility.Visible;
                break;
            case ToolCommand.Status:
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
        bool isStatusPage = page.Command == ToolCommand.Status;
        bool isUninstallPage = page.Command == ToolCommand.UninstallList;
        bool isOptimizePage = page.Command == ToolCommand.Optimize;
        bool isPurgePage = page.Command == ToolCommand.PurgeList;
        bool isAnalyzePage = page.Command == ToolCommand.Analyze;

        // Stop live monitor automatically when leaving Status tab; auto-start when entering
        if (!isStatusPage)
        {
            statusPausedByUser = false;
            StopStatusMonitor();
        }

        Heading.Text = page.Title;
        Intro.Text = page.Description;
        ActionBarGrid.Visibility = ToolCommand.HasOwnView(page.Command) ? Hidden : Visibility.Visible;
        Scan.Visibility = Visibility.Visible;
        Scan.Content = page.Action;

        Clean.Content = page.Apply;
        Clean.Visibility = page.Apply == null ? Hidden : Visibility.Visible;
        Clean.Style = (Style)FindResource(page.ApplyIsAccent ? "AccentBtn" : "DangerBtn");
        Clean.IsEnabled = page.Command == ToolCommand.About;

        Extra.Content = page.ExtraLabel;
        Extra.Visibility = page.ExtraLabel == null ? Hidden : Visibility.Visible;

        StepHint.Text = page.Command == ToolCommand.Clean
            ? "Chạy bước 1 để xem trước trước khi mở khóa bước 2."
            : "";

        SummaryBanner.Visibility = Hidden;
        showingLogOverlay = false;

        bool hasRichView = page.Command == ToolCommand.Clean;
        ToggleLogBtn.Visibility = hasRichView ? Visibility.Visible : Hidden;

        Log.Text = isOptimizePage && !string.IsNullOrEmpty(optimizeLastLog) ? optimizeLastLog : page.Hint;
        ShowActiveToolView();

        if (isStatusPage)
        {
            StartStatusMonitor();
        }
        else if (isUninstallPage)
        {
            if (!uninstallLoaded && !uninstallLoading)
                _ = LoadUninstallAppsAsync(forceRefresh: false);
            else if (uninstallLoading)
                UpdateStatus("Đang tải danh sách ứng dụng đã cài… (có thể chuyển tab tự do)", "busy");
            else
                UpdateStatus($"Đã sẵn sàng ({allUninstallApps.Count} ứng dụng).", "ready");
        }
        else if (isOptimizePage)
        {
            if (!optimizeLoaded && !optimizeLoading)
                _ = RunOptimizePreviewAsync(forceRefresh: false);
            else if (optimizeLoading)
                UpdateStatus("Đang kiểm tra các bước tối ưu Windows… (có thể chuyển tab tự do)", "busy");
            else
                UpdateStatus("Đã sẵn sàng. Xem danh sách kiểm tra ở trên.", "ready");
        }
        else if (isPurgePage)
        {
            if (!purgeLoaded && !purgeLoading)
                _ = LoadPurgeProjectsAsync(forceRefresh: false);
            else if (purgeLoading)
                UpdateStatus("Đang quét thư mục build trong các dự án… (có thể chuyển tab tự do)", "busy");
            else
                UpdateStatus($"Đã sẵn sàng ({allPurgeProjects.Count} dự án).", "ready");
        }
        else if (isAnalyzePage)
        {
            if (analyzeLoading)
                UpdateStatus("Đang phân tích dung lượng… (có thể chuyển tab tự do)", "busy");
            else if (!string.IsNullOrEmpty(analyzedRootPath))
                UpdateStatus($"Đang xem phân tích: {analyzedRootPath}", "ready");
            else
                UpdateStatus("Chọn một ổ đĩa hoặc thư mục ở trên để phân tích.", "ready");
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
        if (Current.Command == ToolCommand.Analyze)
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
            ToolCommand.Clean => "Quét lại và xóa các mục đủ điều kiện ở thời điểm hiện tại?",
            ToolCommand.Optimize => "Chạy các bước bảo trì đã xem trước với quyền hiện tại?",
            ToolCommand.About => "Mở trình gỡ bản Mole CLI cài riêng trên máy?",
            _ => throw new InvalidOperationException()
        };
        if (Confirm(message)) await RunAsync(ToolCommand.ApplyFor(command));
    }

    private async void RunExtra(object sender, RoutedEventArgs e)
    {
        var command = Current.ExtraCommand;
        if (command != null && (command != ToolCommand.Update || Confirm("Cập nhật bản Mole CLI cài riêng trên máy?")))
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
        StopUninstallListLoad();
        StopOptimizeScan();
        StopPurgeScan();
        StopAnalyzeScan();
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
