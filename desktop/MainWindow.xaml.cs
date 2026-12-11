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

    public sealed class AppItem
    {
        public required string Id { get; init; }
        public required string Name { get; init; }
        public required string Publisher { get; init; }
        public required string Version { get; init; }
        public required string PublisherLine { get; init; }
        public required bool IsStore { get; init; }
        public required string SourceLabel { get; init; }
        public required Brush BadgeBg { get; init; }
        public required Brush BadgeFg { get; init; }
        public required long SizeKb { get; init; }
        public required string SizeText { get; init; }
        public required double SizePercent { get; init; }
        public required string Method { get; init; }
    }

    public sealed class ArtifactItem
    {
        public required string FullPath { get; init; }
        public required string RelativePath { get; init; }
        public required long SizeKb { get; init; }
        public required string SizeText { get; init; }
    }

    public sealed class ProjectItem
    {
        public required string Path { get; init; }
        public required string Name { get; init; }
        public required string DisplayPath { get; init; }
        public required long TotalSizeKb { get; init; }
        public required string TotalSizeText { get; init; }
        public required double SizePercent { get; init; }
        public required int ArtifactCount { get; init; }
        public required string CountBadge { get; init; }
        public required List<ArtifactItem> Artifacts { get; init; }
    }

    public sealed class QuickTargetItem
    {
        public required string Label { get; init; }
        public required string TargetPath { get; init; }
    }

    public sealed class AnalyzeRow
    {
        public required string TypeIcon { get; init; }
        public required Brush IconBrush { get; init; }
        public required Brush BarBrush { get; init; }
        public required Visibility CleanableVisibility { get; init; }
        public required string Name { get; init; }
        public required string FullPath { get; init; }
        public required bool IsDir { get; init; }
        public required long Size { get; init; }
        public required string SizeText { get; init; }
        public required double Percent { get; init; }
        public required string PercentText { get; init; }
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

    public sealed class OptimizeCardItem
    {
        public required string Icon { get; init; }
        public required string Title { get; init; }
        public required string Details { get; init; }
        public required string BadgeText { get; init; }
        public required Brush BadgeBg { get; init; }
        public required Brush BadgeFg { get; init; }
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
    private readonly ScanSlot statusScan = new();
    private bool statusPausedByUser;
    private readonly Queue<double> cpuHistory = new();
    private readonly Queue<double> ramHistory = new();
    private const int SparklineMaxPoints = 30;

    // Independent Uninstall Apps state (auto-loaded, cached per session, non-blocking scan)
    private readonly ScanSlot uninstallScan = new();
    private bool uninstallLoaded;
    private bool uninstallLoading;
    private List<AppItem> allUninstallApps = new();
    private string? previewedAppId;

    // Independent Windows Optimize state (auto-previewed, cached per session, non-blocking scan)
    private readonly ScanSlot optimizeScan = new();
    private bool optimizeLoaded;
    private bool optimizeLoading;
    private bool optimizeReadyToApply;
    private string optimizeLastLog = "";
    private bool isAdministrator;

    // Independent Purge Projects state (auto-scanned, cached per session, non-blocking scan)
    private readonly ScanSlot purgeScan = new();
    private bool purgeLoaded;
    private bool purgeLoading;
    private List<ProjectItem> allPurgeProjects = new();
    private string? previewedProjectPath;

    private bool showingLogOverlay;

    // Independent Disk Space Analyzer state (non-blocking, drill-down history)
    private readonly ScanSlot analyzeScan = new();
    private bool analyzeLoading;
    private string? analyzedRootPath;
    private readonly Stack<string> analyzeHistory = new();
    private List<AnalyzeRow> analyzeEntries = new();
    private List<AnalyzeRow> analyzeLargeFiles = new();
    private string analyzeMode = "entries";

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
            PrivDot.Fill = new SolidColorBrush(isAdministrator ? Color.FromRgb(15, 118, 110) : Color.FromRgb(107, 114, 128));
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
            OptPrivBanner.Background = new SolidColorBrush(Color.FromRgb(236, 253, 245));
            OptPrivBanner.BorderBrush = new SolidColorBrush(Color.FromRgb(167, 243, 208));
            OptPrivIcon.Text = "\uE73E";
            OptPrivIcon.Foreground = new SolidColorBrush(Color.FromRgb(5, 150, 105));
            OptPrivTitle.Text = "Đang có đầy đủ quyền Quản trị viên (Administrator)";
            OptPrivTitle.Foreground = new SolidColorBrush(Color.FromRgb(6, 95, 70));
            OptPrivDesc.Text = "Tất cả các bước bảo trì hệ thống (Tối ưu ổ đĩa, Mạng, DNS, Kiểm tra tệp hệ thống SFC) đều khả dụng.";
            OptPrivDesc.Foreground = new SolidColorBrush(Color.FromRgb(4, 120, 87));
            OptRelaunchAdminBtn.Visibility = Hidden;
        }
        else
        {
            OptPrivBanner.Background = new SolidColorBrush(Color.FromRgb(255, 251, 235));
            OptPrivBanner.BorderBrush = new SolidColorBrush(Color.FromRgb(253, 230, 138));
            OptPrivIcon.Text = "\uE7BA";
            OptPrivIcon.Foreground = new SolidColorBrush(Color.FromRgb(217, 119, 6));
            OptPrivTitle.Text = "Đang chạy với quyền Người dùng chuẩn";
            OptPrivTitle.Foreground = new SolidColorBrush(Color.FromRgb(146, 64, 14));
            OptPrivDesc.Text = "Các bước Tối ưu ổ đĩa, Tối ưu mạng và Kiểm tra tệp hệ thống (SFC) cần quyền Quản trị viên để thực thi.";
            OptPrivDesc.Foreground = new SolidColorBrush(Color.FromRgb(180, 83, 9));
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
        bool selfContained = Current.Command is "status" or "uninstall-list" or "optimize" or "purge-list" or "analyze";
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
            case "clean":
                OverviewView.Visibility = Visibility.Visible;
                break;
            case "uninstall-list":
                UninstallView.Visibility = Visibility.Visible;
                break;
            case "optimize":
                OptimizeView.Visibility = Visibility.Visible;
                break;
            case "purge-list":
                PurgeView.Visibility = Visibility.Visible;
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
        bool isUninstallPage = page.Command == "uninstall-list";
        bool isOptimizePage = page.Command == "optimize";
        bool isPurgePage = page.Command == "purge-list";
        bool isAnalyzePage = page.Command == "analyze";

        // Stop live monitor automatically when leaving Status tab; auto-start when entering
        if (!isStatusPage)
        {
            statusPausedByUser = false;
            StopStatusMonitor();
        }

        Heading.Text = page.Title;
        Intro.Text = page.Description;
        ActionBarGrid.Visibility = (isStatusPage || isUninstallPage || isOptimizePage || isPurgePage || isAnalyzePage) ? Hidden : Visibility.Visible;
        Scan.Visibility = Visibility.Visible;
        Scan.Content = page.Action;

        Clean.Content = page.Apply;
        Clean.Visibility = page.Apply == null ? Hidden : Visibility.Visible;
        Clean.Style = (Style)FindResource(page.ApplyIsAccent ? "AccentBtn" : "DangerBtn");
        Clean.IsEnabled = page.Command == "about";

        Extra.Content = page.ExtraLabel;
        Extra.Visibility = page.ExtraLabel == null ? Hidden : Visibility.Visible;

        StepHint.Text = page.Command == "clean"
            ? "Chạy bước 1 để xem trước trước khi mở khóa bước 2."
            : "";

        SummaryBanner.Visibility = Hidden;
        showingLogOverlay = false;

        bool hasRichView = page.Command == "clean";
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

    // --- Dedicated Master-Detail Uninstall Apps (Auto-load, Cached, Inline Preview) ---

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
        if (Current.Command == "uninstall-list")
            UpdateStatus("Đang quét danh sách ứng dụng… (có thể chuyển tab tự do)", "busy");

        try
        {
            var process = MoleProcess.Start(MoleProcess.Bridge("uninstall-list"));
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
                if (Current.Command == "uninstall-list")
                    UpdateStatus($"Đã tải {allUninstallApps.Count} ứng dụng.", "ready");
            }
            else
            {
                UninstallSummaryCount.Text = "Không tải được danh sách ứng dụng.";
                UninstallSummarySize.Text = string.IsNullOrWhiteSpace(errors) ? "" : errors.Trim();
                if (Current.Command == "uninstall-list")
                    UpdateStatus("Không thể tải danh sách ứng dụng.", "error");
            }
        }
        catch (Exception ex)
        {
            if (uninstallScan.IsCurrent(loadId))
            {
                UninstallSummaryCount.Text = "Lỗi khi quét ứng dụng.";
                UninstallSummarySize.Text = ex.Message;
                if (Current.Command == "uninstall-list")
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
        var raw = new List<(string id, string name, string pub, string ver, bool isStore, long sizeKb, string sizeText, string method)>();
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var elements = root.ValueKind == JsonValueKind.Array ? root.EnumerateArray().ToList() : new List<JsonElement> { root };
        long maxSizeKb = 1;
        foreach (var el in elements)
        {
            if (el.ValueKind != JsonValueKind.Object) continue;
            var id = GetStr(el, "id");
            if (string.IsNullOrWhiteSpace(id)) continue;
            var name = GetStr(el, "name");
            var pub = GetStr(el, "publisher");
            var ver = GetStr(el, "version");
            var src = GetStr(el, "source");
            bool isStore = id.StartsWith("pkg:", StringComparison.OrdinalIgnoreCase)
                        || src.Contains("Store", StringComparison.OrdinalIgnoreCase)
                        || src.Contains("Appx", StringComparison.OrdinalIgnoreCase);
            long sizeKb = GetLong(el, "size_kb");
            if (sizeKb > maxSizeKb) maxSizeKb = sizeKb;
            raw.Add((id, name, pub, ver, isStore, sizeKb, GetStr(el, "size_text"), GetStr(el, "method")));
        }

        var storeBg = new SolidColorBrush(Color.FromRgb(239, 246, 255));
        var storeFg = new SolidColorBrush(Color.FromRgb(29, 78, 216));
        var deskBg = new SolidColorBrush(Color.FromRgb(243, 244, 246));
        var deskFg = new SolidColorBrush(Color.FromRgb(75, 85, 99));

        allUninstallApps = raw.Select(r =>
        {
            string pubLine = string.IsNullOrWhiteSpace(r.pub)
                ? (string.IsNullOrWhiteSpace(r.ver) ? "Không rõ nhà phát hành" : $"Phiên bản {r.ver}")
                : (string.IsNullOrWhiteSpace(r.ver) ? r.pub : $"{r.pub}  ·  v{r.ver}");
            return new AppItem
            {
                Id = r.id,
                Name = r.name,
                Publisher = string.IsNullOrWhiteSpace(r.pub) ? "Không rõ" : r.pub,
                Version = string.IsNullOrWhiteSpace(r.ver) ? "—" : r.ver,
                PublisherLine = pubLine,
                IsStore = r.isStore,
                SourceLabel = r.isStore ? "Store" : "Desktop",
                BadgeBg = r.isStore ? storeBg : deskBg,
                BadgeFg = r.isStore ? storeFg : deskFg,
                SizeKb = r.sizeKb,
                SizeText = string.IsNullOrWhiteSpace(r.sizeText) ? "—" : r.sizeText,
                SizePercent = r.sizeKb > 0 ? Math.Max(3, Math.Min(100, 100d * r.sizeKb / maxSizeKb)) : 0,
                Method = string.IsNullOrWhiteSpace(r.method) ? "Trình gỡ mặc định" : r.method
            };
        }).ToList();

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
        var q = (UninstallSearch?.Text ?? "").Trim();
        int srcIdx = UninstallSourceFilter?.SelectedIndex ?? 0;
        int sortIdx = UninstallSort?.SelectedIndex ?? 0;

        IEnumerable<AppItem> filtered = allUninstallApps;
        if (srcIdx == 1) filtered = filtered.Where(a => !a.IsStore);
        else if (srcIdx == 2) filtered = filtered.Where(a => a.IsStore);

        if (!string.IsNullOrEmpty(q))
        {
            filtered = filtered.Where(a =>
                a.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                a.Publisher.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                a.Method.Contains(q, StringComparison.OrdinalIgnoreCase));
        }

        var list = (sortIdx switch
        {
            1 => filtered.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase),
            2 => filtered.OrderBy(a => a.Publisher, StringComparer.CurrentCultureIgnoreCase).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase),
            _ => filtered.OrderByDescending(a => a.SizeKb).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
        }).ToList();

        UninstallList.ItemsSource = list;

        long totalBytes = list.Sum(a => a.SizeKb) * 1024L;
        UninstallSummaryCount.Text = list.Count == allUninstallApps.Count
            ? $"{list.Count} ứng dụng đã cài"
            : $"Hiển thị {list.Count} / {allUninstallApps.Count} ứng dụng";
        UninstallSummarySize.Text = totalBytes > 0 ? $"·  Tổng dung lượng ước tính: {FormatBytes(totalBytes)}" : "";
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
        await RunInlineUninstallTaskAsync("uninstall-preview", app);
    }

    private async void UninstallApply_Click(object sender, RoutedEventArgs e)
    {
        if (UninstallList.SelectedItem is not AppItem app) return;
        if (!Confirm($"Gỡ ứng dụng '{app.Name}' ({app.Method}) và xử lý thư mục còn sót?")) return;
        await RunInlineUninstallTaskAsync("uninstall-apply", app);
    }

    private async Task RunInlineUninstallTaskAsync(string command, AppItem app)
    {
        if (busy) return;
        busy = true;
        stopped = false;
        bool isApply = command == "uninstall-apply";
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

    // --- Dedicated Windows Optimize Checklist (Auto-preview, Cached, Admin Relaunch) ---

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
        if (Current.Command == "optimize")
            UpdateStatus("Đang kiểm tra các bước tối ưu Windows… (có thể chuyển tab tự do)", "busy");

        var sb = new StringBuilder();
        try
        {
            var process = MoleProcess.Start(MoleProcess.Bridge("optimize"));
            if (!optimizeScan.Attach(scanId, process)) return;

            var errors = await MoleProcess.PumpAsync(process,
                line => sb.AppendLine(MoleProcess.StripAnsi(line)),
                () => optimizeScan.IsCurrent(scanId));
            if (!string.IsNullOrWhiteSpace(errors)) sb.AppendLine(errors);
            if (!optimizeScan.IsCurrent(scanId)) return;

            optimizeLastLog = sb.ToString();
            if (Current.Command == "optimize") Log.Text = optimizeLastLog;

            bool ok = process.ExitCode == 0 && string.IsNullOrWhiteSpace(errors)
                   && optimizeLastLog.Contains("Dry run complete", StringComparison.OrdinalIgnoreCase);

            RenderOptimizeCards(optimizeLastLog, isApplied: false);
            optimizeLoaded = true;
            optimizeReadyToApply = ok;
            OptApplyBtn.IsEnabled = ok && !busy;

            if (Current.Command == "optimize")
                UpdateStatus(ok ? "Kiểm tra hoàn tất. Sẵn sàng chạy tối ưu." : "Kiểm tra chưa hoàn tất. Xem nhật ký chi tiết.", ok ? "ready" : "error");
        }
        catch (Exception ex)
        {
            if (optimizeScan.IsCurrent(scanId))
            {
                OptFooterTitle.Text = "Không thể kiểm tra tối ưu Windows.";
                OptFooterSub.Text = ex.Message;
                if (Current.Command == "optimize")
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
            using var process = MoleProcess.Start(MoleProcess.Bridge("optimize-apply"));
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
        var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.None);
        var sections = new List<(string Header, List<string> Body)>();
        string? currentHeader = null;
        var currentBody = new List<string>();
        string sysLine = "";
        string applySummary = "";

        foreach (var raw in lines)
        {
            var trimmed = raw.Trim();
            if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith("====", StringComparison.Ordinal)) continue;
            if (trimmed.Contains("System", StringComparison.Ordinal) && trimmed.Contains("RAM", StringComparison.Ordinal))
            {
                sysLine = trimmed.TrimStart('⚙', ' ');
                continue;
            }
            if (trimmed.StartsWith("Would apply ", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("Applied ", StringComparison.OrdinalIgnoreCase))
            {
                applySummary = trimmed;
                continue;
            }
            if (trimmed.StartsWith("➤ ", StringComparison.Ordinal))
            {
                if (currentHeader != null) sections.Add((currentHeader, currentBody));
                currentHeader = trimmed.Substring(2).Trim();
                currentBody = new List<string>();
                continue;
            }
            if (currentHeader != null &&
                !trimmed.StartsWith("Dry run complete", StringComparison.OrdinalIgnoreCase) &&
                !trimmed.StartsWith("System optimization complete", StringComparison.OrdinalIgnoreCase))
            {
                currentBody.Add(trimmed);
            }
        }
        if (currentHeader != null) sections.Add((currentHeader, currentBody));

        OptSystemSummary.Text = string.IsNullOrWhiteSpace(sysLine) ? "" : $"Thông số hệ thống: {sysLine}";

        var cards = new List<OptimizeCardItem>();
        int readyCount = 0;
        int adminCount = 0;

        foreach (var (header, body) in sections)
        {
            var (viTitle, icon) = header switch
            {
                "Disk Health" => ("Sức khỏe ổ cứng", "\uEDA2"),
                "Disk Optimization" => ("Tối ưu ổ đĩa (TRIM / Defrag)", "\uE9F5"),
                "DNS Cache" => ("Bộ nhớ đệm DNS", "\uE774"),
                "Network Optimization" => ("Tối ưu mạng (ARP)", "\uE839"),
                "Startup Programs" => ("Ứng dụng khởi động", "\uE7B5"),
                "Windows Update" => ("Cập nhật Windows", "\uE895"),
                "System Image" => ("Tệp hệ thống (SFC)", "\uE83D"),
                _ => (header, "\uE9D9")
            };

            string joined = string.Join("\n", body);
            string badgeText;
            Color bg, fg;
            string details;

            if (joined.Contains("Requires administrator privileges", StringComparison.OrdinalIgnoreCase))
            {
                adminCount++;
                badgeText = "Cần quyền Admin";
                bg = Color.FromRgb(254, 243, 199);
                fg = Color.FromRgb(180, 83, 9);
                details = "Bỏ qua ở quyền hiện tại. Mở lại ứng dụng bằng quyền Quản trị viên để thực thi bước này.";
            }
            else if (!isApplied && joined.Contains("Would ", StringComparison.OrdinalIgnoreCase))
            {
                readyCount++;
                badgeText = "Sẽ thực thi";
                bg = Color.FromRgb(224, 242, 254);
                fg = Color.FromRgb(3, 105, 161);
                details = TranslateOptimizeDetails(body);
            }
            else if (joined.Contains("Could not", StringComparison.OrdinalIgnoreCase) ||
                     joined.Contains("Failed", StringComparison.OrdinalIgnoreCase) ||
                     joined.Contains("Warning", StringComparison.OrdinalIgnoreCase))
            {
                badgeText = "Chưa kiểm tra được";
                bg = Color.FromRgb(254, 242, 242);
                fg = Color.FromRgb(185, 28, 28);
                details = TranslateOptimizeDetails(body);
            }
            else if (header == "Disk Health" || joined.Contains("✓", StringComparison.Ordinal) ||
                     joined.Contains("Healthy", StringComparison.OrdinalIgnoreCase) || isApplied)
            {
                badgeText = header == "Disk Health" ? "Ổn định" : (isApplied ? "Đã hoàn tất" : "Sẵn sàng");
                bg = Color.FromRgb(236, 253, 245);
                fg = Color.FromRgb(5, 150, 105);
                details = TranslateOptimizeDetails(body);
            }
            else
            {
                badgeText = "Thông tin";
                bg = Color.FromRgb(243, 244, 246);
                fg = Color.FromRgb(75, 85, 99);
                details = TranslateOptimizeDetails(body);
            }

            cards.Add(new OptimizeCardItem
            {
                Icon = icon,
                Title = viTitle,
                Details = string.IsNullOrWhiteSpace(details) ? "Không có chi tiết bổ sung." : details,
                BadgeText = badgeText,
                BadgeBg = new SolidColorBrush(bg),
                BadgeFg = new SolidColorBrush(fg)
            });
        }

        OptCardsList.ItemsSource = cards;

        if (!isApplied)
        {
            OptFooterTitle.Text = readyCount > 0
                ? $"Sẽ thực thi {readyCount} tác vụ tối ưu với quyền hiện tại"
                : (string.IsNullOrWhiteSpace(applySummary) ? "Kiểm tra xem trước hoàn tất" : applySummary);
            OptFooterSub.Text = adminCount > 0
                ? $"{adminCount} mục khác cần quyền Quản trị viên nên sẽ được bỏ qua an toàn."
                : "Tất cả các mục khả dụng đã sẵn sàng để thực thi.";
        }
    }

    private static string TranslateOptimizeDetails(List<string> lines)
    {
        var translated = lines.Select(l =>
        {
            var t = l.TrimStart('○', '●', '✓', ' ');
            if (t.Equals("Would flush DNS cache", StringComparison.OrdinalIgnoreCase))
                return "• Sẽ làm mới bộ nhớ đệm DNS (ipconfig /flushdns).";
            if (t.Equals("Could not check Windows Update status", StringComparison.OrdinalIgnoreCase))
                return "Không thể truy vấn trạng thái Windows Update lúc này.";
            if (Regex.IsMatch(t, @"^\d+\s+startup programs$", RegexOptions.IgnoreCase))
                return $"Phát hiện {t.Split(' ')[0]} ứng dụng khởi động cùng Windows.";
            if (t.EndsWith(" - Healthy", StringComparison.OrdinalIgnoreCase))
                return "✓ " + t.Substring(0, t.Length - " - Healthy".Length) + " — Ổn định";
            return l;
        });
        return string.Join(Environment.NewLine, translated);
    }

    // --- Dedicated Master-Detail Purge Projects (Auto-scan, Cached, Artifacts List, Inline Preview) ---

    private void PurgeRefresh_Click(object sender, RoutedEventArgs e)
    {
        if (busy) return;
        _ = LoadPurgeProjectsAsync(forceRefresh: true);
    }

    private async void PurgePaths_Click(object sender, RoutedEventArgs e)
    {
        if (busy) return;
        await RunAsync("paths");
    }

    private void StopPurgeScan()
    {
        purgeScan.Stop();
        purgeLoading = false;
    }

    private async Task LoadPurgeProjectsAsync(bool forceRefresh)
    {
        int scanId = purgeScan.Begin();
        purgeLoading = true;
        PurgeLoadingBar.Visibility = Visibility.Visible;
        PurgeRefreshBtn.IsEnabled = false;
        PurgeEmptyState.Visibility = Hidden;
        if (forceRefresh || !purgeLoaded)
        {
            PurgeSummaryCount.Text = "Đang quét thư mục build trong các dự án…";
            PurgeSummarySize.Text = "";
        }
        if (Current.Command == "purge-list")
            UpdateStatus("Đang quét thư mục build trong các dự án… (có thể chuyển tab tự do)", "busy");

        try
        {
            var process = MoleProcess.Start(MoleProcess.Bridge("purge-list"));
            if (!purgeScan.Attach(scanId, process)) return;

            string? jsonPayload = null;
            var errors = await MoleProcess.PumpAsync(process, line =>
            {
                if (line.StartsWith(MoleProcess.JsonMarker, StringComparison.Ordinal))
                    jsonPayload = line.Substring(MoleProcess.JsonMarker.Length);
            }, () => purgeScan.IsCurrent(scanId));
            if (!purgeScan.IsCurrent(scanId)) return;

            if (process.ExitCode == 0 && !string.IsNullOrWhiteSpace(jsonPayload))
            {
                ParsePurgeProjectsJson(jsonPayload);
                purgeLoaded = true;
                if (Current.Command == "purge-list")
                    UpdateStatus($"Đã tìm thấy {allPurgeProjects.Count} dự án có thể dọn.", "ready");
            }
            else
            {
                PurgeSummaryCount.Text = "Không thể quét danh sách dự án.";
                PurgeSummarySize.Text = string.IsNullOrWhiteSpace(errors) ? "" : errors.Trim();
                if (Current.Command == "purge-list")
                    UpdateStatus("Không thể quét danh sách dự án.", "error");
            }
        }
        catch (Exception ex)
        {
            if (purgeScan.IsCurrent(scanId))
            {
                PurgeSummaryCount.Text = "Lỗi khi quét dự án.";
                PurgeSummarySize.Text = ex.Message;
                if (Current.Command == "purge-list")
                    UpdateStatus("Lỗi khi quét dự án.", "error");
            }
        }
        finally
        {
            if (purgeScan.IsCurrent(scanId))
            {
                purgeScan.Complete(scanId);
                purgeLoading = false;
                PurgeLoadingBar.Visibility = Hidden;
                PurgeRefreshBtn.IsEnabled = !busy;
            }
        }
    }

    private void ParsePurgeProjectsJson(string json)
    {
        var raw = new List<(string path, string displayPath, long sizeKb, string sizeText, List<ArtifactItem> artifacts)>();
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var elements = root.ValueKind == JsonValueKind.Array ? root.EnumerateArray().ToList() : new List<JsonElement> { root };
        long maxSizeKb = 1;

        foreach (var el in elements)
        {
            if (el.ValueKind != JsonValueKind.Object) continue;
            var path = GetStr(el, "path");
            if (string.IsNullOrWhiteSpace(path)) continue;
            var displayPath = GetStr(el, "display_path");
            long sizeKb = GetLong(el, "total_size_kb");
            if (sizeKb > maxSizeKb) maxSizeKb = sizeKb;
            var sizeText = GetStr(el, "total_size");

            var arts = new List<ArtifactItem>();
            if (el.TryGetProperty("artifacts", out var artsEl))
            {
                var artList = artsEl.ValueKind == JsonValueKind.Array ? artsEl.EnumerateArray().ToList() : new List<JsonElement> { artsEl };
                foreach (var a in artList)
                {
                    if (a.ValueKind != JsonValueKind.Object) continue;
                    var aPath = GetStr(a, "path");
                    string rel = aPath.StartsWith(path, StringComparison.OrdinalIgnoreCase)
                        ? aPath.Substring(path.Length).TrimStart('\\', '/')
                        : aPath;
                    if (string.IsNullOrWhiteSpace(rel)) rel = Path.GetFileName(aPath);
                    arts.Add(new ArtifactItem
                    {
                        FullPath = aPath,
                        RelativePath = rel,
                        SizeKb = GetLong(a, "size_kb"),
                        SizeText = GetStr(a, "size_text")
                    });
                }
            }
            raw.Add((path, string.IsNullOrWhiteSpace(displayPath) ? path : displayPath, sizeKb, sizeText, arts));
        }

        allPurgeProjects = raw.Select(r => new ProjectItem
        {
            Path = r.path,
            Name = Path.GetFileName(r.path.TrimEnd('\\', '/')) is { Length: > 0 } n ? n : r.path,
            DisplayPath = r.displayPath,
            TotalSizeKb = r.sizeKb,
            TotalSizeText = string.IsNullOrWhiteSpace(r.sizeText) ? FormatBytes(r.sizeKb * 1024L) : r.sizeText,
            SizePercent = r.sizeKb > 0 ? Math.Max(4, Math.Min(100, 100d * r.sizeKb / maxSizeKb)) : 0,
            ArtifactCount = r.artifacts.Count,
            CountBadge = $"{r.artifacts.Count} thư mục",
            Artifacts = r.artifacts.OrderByDescending(a => a.SizeKb).ToList()
        }).ToList();

        previewedProjectPath = null;
        ApplyPurgeFilter();
        UpdatePurgeDetailCard();
    }

    private void PurgeFilterChanged(object sender, EventArgs e)
    {
        ApplyPurgeFilter();
    }

    private void ApplyPurgeFilter()
    {
        if (PurgeList == null || allPurgeProjects == null) return;
        var q = (PurgeSearch?.Text ?? "").Trim();
        int sortIdx = PurgeSort?.SelectedIndex ?? 0;

        IEnumerable<ProjectItem> filtered = allPurgeProjects;
        if (!string.IsNullOrEmpty(q))
        {
            filtered = filtered.Where(p =>
                p.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                p.DisplayPath.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                p.Artifacts.Any(a => a.RelativePath.Contains(q, StringComparison.OrdinalIgnoreCase)));
        }

        var list = (sortIdx switch
        {
            1 => filtered.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase),
            2 => filtered.OrderByDescending(p => p.ArtifactCount).ThenByDescending(p => p.TotalSizeKb),
            _ => filtered.OrderByDescending(p => p.TotalSizeKb).ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
        }).ToList();

        PurgeList.ItemsSource = list;
        PurgeEmptyState.Visibility = (list.Count == 0 && !purgeLoading) ? Visibility.Visible : Hidden;

        long totalBytes = list.Sum(p => p.TotalSizeKb) * 1024L;
        PurgeSummaryCount.Text = list.Count == allPurgeProjects.Count
            ? $"{list.Count} dự án có thể dọn"
            : $"Hiển thị {list.Count} / {allPurgeProjects.Count} dự án";
        PurgeSummarySize.Text = totalBytes > 0 ? $"·  Có thể giải phóng {FormatBytes(totalBytes)}" : "";
    }

    private void PurgeSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdatePurgeDetailCard();
    }

    private void UpdatePurgeDetailCard()
    {
        var proj = PurgeList?.SelectedItem as ProjectItem;
        if (proj == null)
        {
            PurgeDetailName.Text = "Chọn một dự án";
            PurgeDetailPath.Text = "Nhấp vào dự án bên trái để xem các thư mục build/cache sẽ bị xóa.";
            PurgeArtifactsList.ItemsSource = null;
            PurgeOpenFolderBtn.IsEnabled = false;
            PurgePreviewBtn.IsEnabled = false;
            PurgeApplyBtn.IsEnabled = false;
            return;
        }

        PurgeDetailName.Text = $"{proj.Name}  ({proj.TotalSizeText})";
        PurgeDetailPath.Text = proj.Path;
        PurgeArtifactsList.ItemsSource = proj.Artifacts;
        PurgeOpenFolderBtn.IsEnabled = Directory.Exists(proj.Path);
        PurgePreviewBtn.IsEnabled = !busy;
        PurgeApplyBtn.IsEnabled = !busy && previewedProjectPath == proj.Path;

        if (previewedProjectPath != proj.Path && !busy)
        {
            PurgePreviewLog.Text = $"Nhấn 'Bước 1 · Xem trước' để kiểm tra chi tiết trước khi xóa {proj.ArtifactCount} thư mục build của {proj.Name}.";
        }
    }

    private void PurgeOpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (PurgeList.SelectedItem is ProjectItem proj && Directory.Exists(proj.Path))
            OpenInExplorer(proj.Path, selectItem: false);
    }

    private async void PurgePreview_Click(object sender, RoutedEventArgs e)
    {
        if (PurgeList.SelectedItem is not ProjectItem proj) return;
        await RunInlinePurgeTaskAsync("purge-preview", proj);
    }

    private async void PurgeApply_Click(object sender, RoutedEventArgs e)
    {
        if (PurgeList.SelectedItem is not ProjectItem proj) return;
        if (!Confirm($"Xóa vĩnh viễn {proj.ArtifactCount} thư mục build ({proj.TotalSizeText}) trong dự án '{proj.Name}'?")) return;
        await RunInlinePurgeTaskAsync("purge-apply", proj);
    }

    private async Task RunInlinePurgeTaskAsync(string command, ProjectItem proj)
    {
        if (busy) return;
        busy = true;
        stopped = false;
        bool isApply = command == "purge-apply";
        currentTaskCancellable = !isApply;

        if (isApply) Menu.IsEnabled = false;
        PurgeRefreshBtn.IsEnabled = false;
        PurgePathsBtn.IsEnabled = false;
        PurgePreviewBtn.IsEnabled = false;
        PurgeApplyBtn.IsEnabled = false;
        PurgeList.IsEnabled = !isApply;
        BusyBar.Visibility = Visibility.Visible;

        PurgePreviewLog.Text = (isApply ? $"Đang xóa thư mục build của {proj.Name}…" : $"Đang xem trước dọn dự án {proj.Name}…") + Environment.NewLine;
        UpdateStatus(isApply ? $"Đang dọn dự án {proj.Name}…" : $"Đang xem trước {proj.Name}…", "busy");

        try
        {
            using var process = MoleProcess.Start(MoleProcess.Bridge(command, proj.Path));
            activeProcess = process;

            var errors = await MoleProcess.PumpAsync(process, line =>
            {
                PurgePreviewLog.AppendText(MoleProcess.StripAnsi(line) + Environment.NewLine);
                PurgePreviewLog.ScrollToEnd();
            });
            if (!string.IsNullOrWhiteSpace(errors))
            {
                PurgePreviewLog.AppendText(errors + Environment.NewLine);
                PurgePreviewLog.ScrollToEnd();
            }

            bool ok = !stopped && process.ExitCode == 0 && string.IsNullOrWhiteSpace(errors);
            if (!isApply && ok)
            {
                previewedProjectPath = proj.Path;
                UpdateStatus($"Đã xem trước '{proj.Name}'. Bạn có thể bấm Bước 2 · Xóa thư mục build.", "success");
            }
            else if (isApply && ok)
            {
                previewedProjectPath = null;
                allPurgeProjects.RemoveAll(p => p.Path == proj.Path);
                ApplyPurgeFilter();
                RefreshDiskInfo();
                PurgePreviewLog.AppendText(Environment.NewLine + $"✓ Đã dọn sạch thư mục build của '{proj.Name}'.");
                UpdateStatus($"Đã dọn dự án '{proj.Name}' thành công.", "success");
            }
            else
            {
                UpdateStatus("Thao tác chưa hoàn tất. Xem chi tiết trong khung nhật ký bên phải.", "error");
            }
        }
        catch (Exception ex)
        {
            PurgePreviewLog.AppendText(ex.Message + Environment.NewLine);
            UpdateStatus("Không thể hoàn tất thao tác.", "error");
        }
        finally
        {
            activeProcess = null;
            busy = false;
            currentTaskCancellable = false;
            BusyBar.Visibility = Visibility.Hidden;
            Menu.IsEnabled = true;
            PurgeList.IsEnabled = true;
            PurgeRefreshBtn.IsEnabled = !purgeLoading;
            PurgePathsBtn.IsEnabled = true;
            UpdatePurgeDetailCard();
        }
    }

    // --- Dedicated Disk Space Analyzer (Quick Targets, Drill-down, Non-blocking) ---

    private void PopulateAnalyzeQuickTargets()
    {
        var items = new List<QuickTargetItem>();
        try
        {
            foreach (var d in DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType is DriveType.Fixed or DriveType.Removable).Take(6))
            {
                items.Add(new QuickTargetItem { Label = $"Ổ {d.Name.TrimEnd('\\')}", TargetPath = d.RootDirectory.FullName });
            }
        }
        catch { }

        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var folders = new (string Label, string Path)[]
        {
            ("Downloads", Path.Combine(profile, "Downloads")),
            ("Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),
            ("Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)),
            ("AppData", Path.Combine(profile, "AppData"))
        };
        foreach (var (label, path) in folders)
        {
            if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path))
                items.Add(new QuickTargetItem { Label = label, TargetPath = path });
        }
        AnalyzeQuickTargets.ItemsSource = items;
    }

    private void AnalyzeQuickTarget_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string path && Directory.Exists(path))
            _ = StartAnalyzeAsync(path, pushHistory: true);
    }

    private void AnalyzeBrowse_Click(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog { Title = "Chọn thư mục hoặc ổ đĩa cần phân tích" };
        if (picker.ShowDialog(this) == true && Directory.Exists(picker.FolderName))
            _ = StartAnalyzeAsync(picker.FolderName, pushHistory: true);
    }

    private void AnalyzeBack_Click(object sender, RoutedEventArgs e)
    {
        if (analyzeHistory.Count == 0) return;
        var prev = analyzeHistory.Pop();
        _ = StartAnalyzeAsync(prev, pushHistory: false);
    }

    private void AnalyzeUp_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(analyzedRootPath)) return;
        var parent = Directory.GetParent(analyzedRootPath.TrimEnd('\\', '/'));
        if (parent != null && parent.Exists)
            _ = StartAnalyzeAsync(parent.FullName, pushHistory: true);
    }

    private void AnalyzeCancel_Click(object sender, RoutedEventArgs e)
    {
        StopAnalyzeScan();
        AnalyzeMetaText.Text = "Đã hủy quét.";
        if (Current.Command == "analyze") UpdateStatus("Đã hủy phân tích dung lượng.", "info");
    }

    private void StopAnalyzeScan()
    {
        analyzeScan.Stop();
        analyzeLoading = false;
        if (AnalyzeLoadingBar != null) AnalyzeLoadingBar.Visibility = Hidden;
        if (AnalyzeCancelBtn != null) AnalyzeCancelBtn.Visibility = Hidden;
    }

    private async Task StartAnalyzeAsync(string folder, bool pushHistory)
    {
        if (pushHistory && !string.IsNullOrWhiteSpace(analyzedRootPath) &&
            !string.Equals(analyzedRootPath, folder, StringComparison.OrdinalIgnoreCase))
        {
            analyzeHistory.Push(analyzedRootPath);
        }

        StopAnalyzeScan();
        int scanId = analyzeScan.Begin();
        analyzeLoading = true;
        AnalyzeLoadingBar.Visibility = Visibility.Visible;
        AnalyzeCancelBtn.Visibility = Visibility.Visible;
        AnalyzeEmptyState.Visibility = Hidden;
        AnalyzePathText.Text = folder;
        AnalyzeMetaText.Text = "Đang quét dung lượng thư mục… (có thể chuyển tab tự do)";
        AnalyzeBackBtn.IsEnabled = analyzeHistory.Count > 0;
        AnalyzeUpBtn.IsEnabled = Directory.GetParent(folder.TrimEnd('\\', '/')) != null;
        AnalyzeOpenBtn.IsEnabled = Directory.Exists(folder);
        if (Current.Command == "analyze")
            UpdateStatus($"Đang phân tích {folder}… (có thể chuyển tab tự do)", "busy");

        try
        {
            var analyzeExe = MoleProcess.FindNativeTool("analyze.exe");
            bool directExe = analyzeExe != null;
            ProcessStartInfo start;
            if (directExe)
            {
                start = MoleProcess.Native(analyzeExe!, "--json");
                start.Environment["MO_ANALYZE_PATH"] = folder;
            }
            else
            {
                start = MoleProcess.Bridge("analyze", folder);
            }

            var process = MoleProcess.Start(start, "Không thể khởi chạy công cụ phân tích.");
            if (!analyzeScan.Attach(scanId, process)) return;

            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            var stdout = await stdoutTask;
            var errors = await stderrTask;
            if (!analyzeScan.IsCurrent(scanId)) return;

            string? jsonPayload = null;
            if (directExe)
            {
                jsonPayload = stdout.Trim();
            }
            else
            {
                foreach (var l in stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (l.StartsWith(MoleProcess.JsonMarker, StringComparison.Ordinal))
                        jsonPayload = l.Substring(MoleProcess.JsonMarker.Length);
                }
            }

            if (process.ExitCode == 0 && !string.IsNullOrWhiteSpace(jsonPayload) && jsonPayload.StartsWith("{", StringComparison.Ordinal))
            {
                LoadAnalyzeResult(jsonPayload);
                if (Current.Command == "analyze")
                    UpdateStatus($"Đã phân tích xong: {analyzedRootPath}", "ready");
            }
            else
            {
                AnalyzeMetaText.Text = string.IsNullOrWhiteSpace(errors) ? "Không đọc được kết quả phân tích." : errors.Trim();
                if (Current.Command == "analyze")
                    UpdateStatus("Phân tích dung lượng chưa hoàn tất.", "error");
            }
        }
        catch (Exception ex)
        {
            if (analyzeScan.IsCurrent(scanId))
            {
                AnalyzeMetaText.Text = ex.Message;
                if (Current.Command == "analyze")
                    UpdateStatus("Lỗi khi phân tích dung lượng.", "error");
            }
        }
        finally
        {
            if (analyzeScan.IsCurrent(scanId))
            {
                analyzeScan.Complete(scanId);
                analyzeLoading = false;
                AnalyzeLoadingBar.Visibility = Hidden;
                AnalyzeCancelBtn.Visibility = Hidden;
            }
        }
    }

    private void AnalyzeSwitchTab(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag)
        {
            analyzeMode = tag;
            RefreshAnalyzeGrid();
        }
    }

    private void AnalyzeFilterChanged(object sender, TextChangedEventArgs e)
    {
        RefreshAnalyzeGrid();
    }

    private void RefreshAnalyzeGrid()
    {
        var source = analyzeMode == "large" ? analyzeLargeFiles : analyzeEntries;
        var q = (AnalyzeSearch?.Text ?? "").Trim();
        var filtered = string.IsNullOrEmpty(q)
            ? source
            : source.Where(r => r.Name.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

        AnalyzeGrid.ItemsSource = filtered;
        AnalyzeTabEntries.Content = $"Thư mục & Tệp ({analyzeEntries.Count})";
        AnalyzeTabLarge.Content = $"Tệp lớn nhất ({analyzeLargeFiles.Count})";
        AnalyzeTabEntries.FontWeight = analyzeMode == "entries" ? FontWeights.Bold : FontWeights.Normal;
        AnalyzeTabLarge.FontWeight = analyzeMode == "large" ? FontWeights.Bold : FontWeights.Normal;
        AnalyzeEmptyState.Visibility = (string.IsNullOrEmpty(analyzedRootPath) && !analyzeLoading) ? Visibility.Visible : Hidden;
    }

    private void AnalyzeOpenExplorer_Click(object sender, RoutedEventArgs e)
    {
        if (AnalyzeGrid.SelectedItem is AnalyzeRow row && !string.IsNullOrWhiteSpace(row.FullPath))
        {
            OpenInExplorer(row.FullPath, selectItem: !row.IsDir);
            return;
        }
        if (!string.IsNullOrWhiteSpace(analyzedRootPath) && Directory.Exists(analyzedRootPath))
            OpenInExplorer(analyzedRootPath, selectItem: false);
    }

    private void AnalyzeGrid_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (AnalyzeGrid.SelectedItem is not AnalyzeRow row || string.IsNullOrWhiteSpace(row.FullPath)) return;
        if (row.IsDir && Directory.Exists(row.FullPath))
        {
            _ = StartAnalyzeAsync(row.FullPath, pushHistory: true);
        }
        else
        {
            OpenInExplorer(row.FullPath, selectItem: true);
        }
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

    private void LoadAnalyzeResult(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        analyzedRootPath = GetStr(root, "path");
        long totalSize = GetLong(root, "total_size");
        string scanStatus = GetStr(root, "scan_status");

        string statusVi = scanStatus switch
        {
            "complete" => "Hoàn tất",
            "partial" => "Quét một phần (một số mục bị hạn chế quyền)",
            _ => scanStatus
        };

        AnalyzePathText.Text = analyzedRootPath;
        AnalyzeMetaText.Text = $"Tổng dung lượng: {FormatBytes(totalSize)}  ·  {statusVi}";
        AnalyzeBackBtn.IsEnabled = analyzeHistory.Count > 0;
        AnalyzeUpBtn.IsEnabled = !string.IsNullOrWhiteSpace(analyzedRootPath) && Directory.GetParent(analyzedRootPath.TrimEnd('\\', '/')) != null;
        AnalyzeOpenBtn.IsEnabled = !string.IsNullOrWhiteSpace(analyzedRootPath) && Directory.Exists(analyzedRootPath);

        var dirBrush = new SolidColorBrush(Color.FromRgb(217, 119, 6));
        var fileBrush = new SolidColorBrush(Color.FromRgb(100, 116, 139));
        var barNormal = new SolidColorBrush(Color.FromRgb(15, 118, 110));
        var barHeavy = new SolidColorBrush(Color.FromRgb(217, 119, 6));
        var barCritical = new SolidColorBrush(Color.FromRgb(220, 38, 38));

        analyzeEntries = new List<AnalyzeRow>();
        if (root.TryGetProperty("entries", out var entriesEl) && entriesEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var e in entriesEl.EnumerateArray())
            {
                long sz = GetLong(e, "size");
                bool isDir = e.TryGetProperty("is_dir", out var d) && d.ValueKind == JsonValueKind.True;
                bool cleanable = e.TryGetProperty("cleanable", out var c) && c.ValueKind == JsonValueKind.True;
                double pct = totalSize > 0 ? Math.Min(100, Math.Max(0, 100d * sz / totalSize)) : 0;
                analyzeEntries.Add(new AnalyzeRow
                {
                    TypeIcon = isDir ? "\uE8B7" : "\uE8A5",
                    IconBrush = isDir ? dirBrush : fileBrush,
                    BarBrush = pct >= 50 ? barCritical : pct >= 25 ? barHeavy : barNormal,
                    CleanableVisibility = cleanable ? Visibility.Visible : Hidden,
                    Name = GetStr(e, "name"),
                    FullPath = GetStr(e, "path"),
                    IsDir = isDir,
                    Size = sz,
                    SizeText = FormatBytes(sz),
                    Percent = pct,
                    PercentText = $"{pct:N1}%"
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
                    IconBrush = fileBrush,
                    BarBrush = pct >= 50 ? barCritical : pct >= 25 ? barHeavy : barNormal,
                    CleanableVisibility = Hidden,
                    Name = GetStr(f, "path"),
                    FullPath = GetStr(f, "path"),
                    IsDir = false,
                    Size = sz,
                    SizeText = FormatBytes(sz),
                    Percent = pct,
                    PercentText = $"{pct:N1}%"
                });
            }
        }

        analyzeMode = "entries";
        AnalyzeSearch.Text = "";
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
        int runId = statusScan.Begin();
        SetStatusLiveUi(running: true, paused: false);
        UpdateStatus("Đang theo dõi hệ thống theo thời gian thực… (có thể chuyển tab tự do)", "ready");
        _ = RunStatusLoopAsync(runId);
    }

    private void StopStatusMonitor()
    {
        statusScan.Stop();
    }

    private async Task RunStatusLoopAsync(int runId)
    {
        try
        {
            var statusExe = MoleProcess.FindNativeTool("status.exe");
            var start = statusExe != null
                ? MoleProcess.Native(statusExe, "--watch", "--interval=2s")
                : MoleProcess.Bridge("status", sta: false);

            var process = MoleProcess.Start(start);
            if (!statusScan.Attach(runId, process)) return;

            // PumpAsync also drains stderr; an undrained stderr pipe could stall the monitor.
            await MoleProcess.PumpAsync(process, line =>
            {
                if (!statusScan.IsCurrent(runId) || string.IsNullOrWhiteSpace(line)) return;
                var json = line.StartsWith(MoleProcess.StatusMarker, StringComparison.Ordinal)
                    ? line.Substring(MoleProcess.StatusMarker.Length)
                    : line.Trim();
                if (json.StartsWith("{", StringComparison.Ordinal))
                    RenderStatusSnapshot(json);
            }, () => statusScan.IsCurrent(runId));
            statusScan.Complete(runId);
        }
        catch
        {
            if (statusScan.IsCurrent(runId) && Current.Command == "status")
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
