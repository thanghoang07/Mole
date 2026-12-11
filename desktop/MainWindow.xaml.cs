using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace DonDia;

/// <summary>
/// Shell: navigation, the shared action bar and log, the status line and the log runner.
/// Pages with their own view live in Views/ with a view model in ViewModels/.
/// </summary>
public partial class MainWindow : Window, IAppHost
{
    private readonly Tool[] tools =
    {
        new("Dọn tệp", "Dọn tệp", "Dọn bộ nhớ đệm, nhật ký và tệp tạm của tài khoản Windows.",
            "", "Bước 1 · Quét xem trước", ToolCommand.Clean, "", "Bước 2 · Dọn dẹp…", "Đường dẫn bảo vệ", ToolCommand.Protect),
        new("Gỡ ứng dụng", "Gỡ app", "Tìm kiếm, so sánh dung lượng và xem trước cách gỡ ứng dụng cùng thư mục còn sót.",
            "Nhấn 'Quét ứng dụng' để tải danh sách ứng dụng Windows đã cài.", "Quét ứng dụng", ToolCommand.UninstallList, ""),
        new("Tối ưu Windows", "Tối ưu", "Kiểm tra ổ đĩa và các tác vụ bảo trì mạng, bộ nhớ đệm theo quyền hiện tại.",
            "Xem trước để biết bước nào có thể thực hiện với quyền hiện tại.", "Bước 1 · Xem trước", ToolCommand.Optimize, "", "Bước 2 · Chạy tối ưu…", null, null, ApplyIsAccent: true),
        new("Phân tích dung lượng", "Phân tích", "Xem trực quan dung lượng từng thư mục và các tệp lớn nhất trong thư mục bạn chọn.",
            "Chọn thư mục hoặc ổ đĩa để phân tích.", "Chọn thư mục…", ToolCommand.Analyze, ""),
        new("Theo dõi hệ thống", "Hệ thống", "Theo dõi CPU, RAM, điểm sức khỏe, ổ đĩa, mạng và tiến trình theo thời gian thực.",
            "Nhấn 'Bắt đầu theo dõi' để cập nhật số liệu trực tiếp.", "Bắt đầu theo dõi", ToolCommand.Status, ""),
        new("Dọn dự án", "Dự án", "Tìm thư mục build và bộ nhớ đệm nặng trong các dự án phát triển.",
            "Nhấn 'Quét dự án' để tìm các thư mục build có thể dọn.", "Quét dự án", ToolCommand.PurgeList, "", null, "Thư mục quét", ToolCommand.Paths),
        new("Lịch sử", "Lịch sử", "Xem những thao tác Mole CLI đã ghi nhận trong nhật ký hệ thống.",
            "Nhấn 'Đọc lịch sử' để xem các thao tác gần đây.", "Đọc lịch sử", ToolCommand.History, ""),
        new("Quản lý CLI", "CLI", "Xem phiên bản, trợ giúp và quản lý bản CLI cài riêng trong LocalAppData.",
            "Cập nhật và gỡ chỉ áp dụng cho bản cài riêng trong LocalAppData. Nhánh my-gui được cập nhật qua Git.",
            "Phiên bản & trợ giúp", ToolCommand.About, "", "Gỡ CLI cài riêng…", "Cập nhật CLI cài riêng…", ToolCommand.Update)
    };

    private static readonly Visibility Hidden = Visibility.Collapsed;

    private readonly TaskGate gate = new();
    private List<CleanGroup> pendingCleanSelection = new();
    private readonly OverviewViewModel overview;
    private readonly Dictionary<string, (PageViewModel Model, FrameworkElement View)> pages;
    private PageViewModel? activePage;
    private bool showingLogOverlay;

    public MainWindow()
    {
        InitializeComponent();
        bool isAdministrator = DetectPrivileges();

        overview = new OverviewViewModel(this);
        var analyze = new AnalyzeViewModel(this);
        pages = new()
        {
            [ToolCommand.Clean] = (overview, OverviewView),
            [ToolCommand.UninstallList] = (new UninstallViewModel(this), UninstallView),
            [ToolCommand.Optimize] = (new OptimizeViewModel(this, isAdministrator), OptimizeView),
            [ToolCommand.Analyze] = (analyze, AnalyzeView),
            [ToolCommand.Status] = (new StatusViewModel(this), StatusView),
            [ToolCommand.PurgeList] = (new PurgeViewModel(this), PurgeView),
        };
        foreach (var (model, view) in pages.Values) view.DataContext = model;
        gate.PropertyChanged += (_, _) => OnGateChanged();

        overview.RefreshDisk();
        analyze.LoadQuickTargets();
        Menu.ItemsSource = tools;
        Menu.SelectedIndex = 0;
    }

    public TaskGate Gate => gate;

    private Tool Current => Menu.SelectedIndex >= 0 && Menu.SelectedIndex < tools.Length ? tools[Menu.SelectedIndex] : tools[0];

    private bool DetectPrivileges()
    {
        bool admin = false;
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            admin = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            PrivBadgeBox.ToolTip = admin ? "Quyền: Quản trị viên (Administrator)" : "Quyền: Người dùng chuẩn";
            PrivDot.Fill = admin ? Palette.Emerald500 : Palette.Gray500;
        }
        catch { }
        PrivText.Text = admin ? "Admin" : "Chuẩn";
        return admin;
    }

    private void OnGateChanged()
    {
        Menu.IsEnabled = !gate.LocksNavigation;
        BusyBar.Visibility = gate.IsBusy ? Visibility.Visible : Visibility.Hidden;
    }

    public void Report(string message, StatusKind kind)
    {
        Status.Text = message;
        StatusDot.Fill = kind switch
        {
            StatusKind.Ready or StatusKind.Success => Palette.Emerald500,
            StatusKind.Busy => Palette.Amber500,
            StatusKind.Error => Palette.Red500,
            StatusKind.Info => Palette.Sky600,
            _ => Palette.Gray500
        };
    }

    private void ShowSummary(string title, string detail, bool isError = false)
    {
        SummaryBanner.Visibility = Visibility.Visible;
        SummaryBanner.Background = isError ? Palette.Red50 : Palette.Emerald50;
        SummaryBanner.BorderBrush = isError ? Palette.Red200 : Palette.Emerald200;
        SummaryIcon.Text = isError ? "" : "";
        SummaryIcon.Foreground = isError ? Palette.Red600 : Palette.Emerald600;
        SummaryTitle.Text = title;
        SummaryTitle.Foreground = isError ? Palette.Red800 : Palette.Emerald800;
        SummaryDetail.Text = detail;
        SummaryDetail.Foreground = isError ? Palette.Red700 : Palette.Emerald700;
    }

    private void ShowActiveToolView()
    {
        foreach (var (_, view) in pages.Values) view.Visibility = Hidden;
        LogContainer.Visibility = Hidden;

        bool selfContained = pages.TryGetValue(Current.Command, out var page);
        if (showingLogOverlay)
        {
            LogContainer.Visibility = Visibility.Visible;
            if (selfContained)
            {
                ActionBarGrid.Visibility = Visibility.Visible;
                bool isClean = Current.Command == ToolCommand.Clean;
                Scan.Visibility = isClean ? Visibility.Visible : Hidden;
                Clean.Visibility = isClean ? Visibility.Visible : Hidden;
                Extra.Visibility = Hidden;
                if (!isClean) StepHint.Text = "";
                ToggleLogBtn.Visibility = Visibility.Visible;
            }
            ToggleLogBtn.Content = "Quay lại giao diện chính";
            return;
        }

        if (selfContained)
        {
            ActionBarGrid.Visibility = Hidden;
            page.View.Visibility = Visibility.Visible;
        }
        else
        {
            ActionBarGrid.Visibility = Visibility.Visible;
            Scan.Visibility = Visibility.Visible;
            LogContainer.Visibility = Visibility.Visible;
        }
        ToggleLogBtn.Content = "Xem nhật ký chi tiết";
    }

    private void ChangePage(object sender, SelectionChangedEventArgs e)
    {
        var tool = Current;
        activePage?.Deactivate();
        activePage = pages.TryGetValue(tool.Command, out var page) ? page.Model : null;

        Heading.Text = tool.Title;
        Intro.Text = tool.Description;
        ActionBarGrid.Visibility = activePage != null ? Hidden : Visibility.Visible;
        Scan.Visibility = Visibility.Visible;
        Scan.Content = tool.Action;

        Clean.Content = tool.Apply;
        Clean.Visibility = tool.Apply == null ? Hidden : Visibility.Visible;
        Clean.Style = (Style)FindResource(tool.ApplyIsAccent ? "AccentBtn" : "DangerBtn");
        Clean.IsEnabled = tool.Command == ToolCommand.About;

        Extra.Content = tool.ExtraLabel;
        Extra.Visibility = tool.ExtraLabel == null ? Hidden : Visibility.Visible;

        StepHint.Text = "";
        SummaryBanner.Visibility = Hidden;
        showingLogOverlay = false;
        ToggleLogBtn.Visibility = Hidden;

        Log.Text = activePage?.LogText ?? tool.Hint;
        ShowActiveToolView();

        if (activePage != null) activePage.Activate();
        else Report("Sẵn sàng.", StatusKind.Ready);
    }

    public void ToggleLog()
    {
        showingLogOverlay = !showingLogOverlay;
        ShowActiveToolView();
    }

    private void ToggleLog_Click(object sender, RoutedEventArgs e) => ToggleLog();

    private async void RunPrimary(object sender, RoutedEventArgs e) => await RunLoggedAsync(Current.Command);

    private async void RunApply(object sender, RoutedEventArgs e) => await RunApplyAsync(Current.Command);

    private async void RunExtra(object sender, RoutedEventArgs e)
    {
        var command = Current.ExtraCommand;
        if (command != null && (command != ToolCommand.Update || Confirm("Cập nhật bản Mole CLI cài riêng trên máy?")))
            await RunLoggedAsync(command);
    }

    public async Task RunApplyAsync(string pageCommand)
    {
        if (pageCommand == ToolCommand.Clean)
        {
            await RunCleanSelectionAsync();
            return;
        }
        var message = pageCommand switch
        {
            ToolCommand.Optimize => "Chạy các bước bảo trì đã xem trước với quyền hiện tại?",
            ToolCommand.About => "Mở trình gỡ bản Mole CLI cài riêng trên máy?",
            _ => throw new InvalidOperationException()
        };
        if (Confirm(message)) await RunLoggedAsync(ToolCommand.ApplyFor(pageCommand));
    }

    /// <summary>Step 2 of clean: hands the checked preview groups to the CLI, which rescans and removes only those.</summary>
    private async Task RunCleanSelectionAsync()
    {
        var chosen = overview.Groups.Where(g => g.IsSelected).ToList();
        if (chosen.Count == 0)
        {
            Report("Chưa chọn nhóm nào để dọn.", StatusKind.Info);
            return;
        }
        var bytes = chosen.Where(g => !g.Owner).Sum(g => g.SizeBytes);
        if (!Confirm($"Dọn {chosen.Count} nhóm đã chọn (khoảng {Format.Bytes(bytes)})?\n\n" +
                     "Mole sẽ quét lại và kiểm tra an toàn từng mục trước khi xóa. Nhóm không chọn được giữ nguyên.")) return;

        var file = Path.Combine(Path.GetTempPath(), $"dondia-clean-{Guid.NewGuid():N}.json");
        File.WriteAllText(file, System.Text.Json.JsonSerializer.Serialize(chosen.Select(g => g.Id)));
        pendingCleanSelection = chosen;
        try { await RunLoggedAsync(ToolCommand.CleanApply, file); }
        finally { try { File.Delete(file); } catch (IOException) { } }
    }

    /// <summary>Runs a bridge task whose output goes to the shared log.</summary>
    public Task RunLoggedAsync(string command) => RunLoggedAsync(command, null);

    private async Task RunLoggedAsync(string command, string? target)
    {
        if (!gate.TryEnter(ToolCommand.IsCancellable(command), lockNavigation: true)) return;

        Clean.IsEnabled = Extra.IsEnabled = Scan.IsEnabled = false;
        overview.LockApply();
        CancelBtn.Visibility = gate.Cancellable ? Visibility.Visible : Hidden;
        CancelBtn.Content = "Hủy";
        CancelBtn.IsEnabled = true;
        SummaryBanner.Visibility = Hidden;
        showingLogOverlay = true;
        ShowActiveToolView();

        Log.Text = "Đang khởi động công cụ…" + Environment.NewLine;
        Report("Đang chạy…", StatusKind.Busy);

        try
        {
            using var process = MoleProcess.Start(MoleProcess.Bridge(command, target));
            gate.Attach(process);

            string resultLine = "";
            var errors = await MoleProcess.PumpAsync(process, line =>
            {
                if (line.StartsWith("===RESULT===", StringComparison.Ordinal)) { resultLine = line; return; }
                Log.AppendText(MoleProcess.StripAnsi(line) + Environment.NewLine);
                Log.ScrollToEnd();
            });
            if (!string.IsNullOrWhiteSpace(errors)) Log.AppendText(errors);

            if (gate.Stopped)
            {
                Report("Đã hủy tác vụ.", StatusKind.Info);
                return;
            }
            bool ok = process.ExitCode == 0 && string.IsNullOrWhiteSpace(errors);
            if (command == ToolCommand.OptimizeApply)
                ok &= CliOutcome.OperationSucceeded(resultLine, preview: false);

            if (command is ToolCommand.Clean or ToolCommand.Optimize)
            {
                ok &= CliOutcome.PreviewSucceeded(Log.Text + Environment.NewLine + resultLine);
                Clean.IsEnabled = ok;
                var totals = CliOutcome.ExtractCleanTotals(Log.Text);
                if (command == ToolCommand.Clean)
                {
                    overview.SetPreviewResult(ok, totals, ok ? CliOutcome.CleanGroups(resultLine) : null);
                    Clean.IsEnabled = ok && overview.HasSelection;
                    ActionBarGrid.Visibility = Visibility.Visible;
                    Scan.Visibility = Visibility.Visible;
                    Clean.Visibility = Visibility.Visible;
                    ToggleLogBtn.Visibility = Visibility.Visible;
                    // A successful preview goes back to the page, where its groups are chosen.
                    if (ok && overview.HasGroups)
                    {
                        showingLogOverlay = false;
                        ShowActiveToolView();
                    }
                }
                StepHint.Text = ok
                    ? "Đã xem trước xong. Bạn có thể nhấn bước 2 để thực thi."
                    : "Chưa đủ điều kiện mở khóa bước 2. Xem nhật ký chi tiết.";

                var summaryLine = totals != null ? $"Có thể giải phóng {totals}." : CliOutcome.ExtractSummaryLine(Log.Text);
                ShowSummary(
                    ok ? "Quét xem trước hoàn tất (chưa thay đổi hệ thống)" : "Quét xem trước chưa hoàn tất",
                    ok ? (string.IsNullOrWhiteSpace(summaryLine) ? "Kiểm tra nhật ký chi tiết ở dưới rồi nhấn Bước 2 nếu muốn thực thi." : summaryLine)
                       : "Có cảnh báo hoặc lỗi xảy ra trong quá trình quét. Xem nhật ký bên dưới.",
                    isError: !ok);
            }
            else if (command == ToolCommand.CleanApply)
            {
                ok &= CliOutcome.CleanupSucceeded(Log.Text + Environment.NewLine + resultLine);
                overview.SetPreviewResult(null); // the groups described the previous preview
                overview.SetCleanResults(CliOutcome.ReconcileClean(pendingCleanSelection, CliOutcome.CleanGroups(resultLine)),
                    CliOutcome.Retained(resultLine));
                if (overview.HasResults)
                {
                    showingLogOverlay = false;
                    ShowActiveToolView();
                }
                overview.RefreshDisk();
                var removed = CliOutcome.ExtractCleanTotals(Log.Text);
                ShowSummary(
                    ok ? "Dọn dẹp hoàn tất" : "Dọn dẹp chưa hoàn tất",
                    ok ? (removed != null ? $"Đã giải phóng {removed}. " : "") + "Dung lượng ổ đĩa đã được làm mới. Xem chi tiết các mục đã xử lý trong nhật ký." : "Một số mục gặp lỗi. Xem chi tiết bên dưới.",
                    isError: !ok);
            }

            Report(ok ? "Đã hoàn tất." : "Chưa hoàn tất. Xem chi tiết trong nhật ký.", ok ? StatusKind.Success : StatusKind.Error);
        }
        catch (Exception ex)
        {
            if (!gate.Stopped)
            {
                Report("Không thể hoàn tất.", StatusKind.Error);
                Log.AppendText(ex.Message + Environment.NewLine);
            }
        }
        finally
        {
            gate.Exit();
            CancelBtn.Visibility = Hidden;
            Scan.IsEnabled = Extra.IsEnabled = true;
            if (Current.Command == ToolCommand.About) Clean.IsEnabled = true;
        }
    }

    /// <summary>F5 refreshes the page, Ctrl+F jumps to its search box, Esc cancels what is running.</summary>
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled) return;

        if (e.Key == Key.F5 && Keyboard.Modifiers == ModifierKeys.None)
            e.Handled = Run(activePage?.RefreshShortcut);
        else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control && FindSearchBox() is { } box)
        {
            box.Focus();
            box.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
        {
            if (gate.Cancellable && gate.Cancel())
            {
                CancelBtn.IsEnabled = false;
                e.Handled = true;
            }
            else e.Handled = Run(activePage?.CancelShortcut);
        }

        static bool Run(ICommand? command)
        {
            if (command == null || !command.CanExecute(null)) return false;
            command.Execute(null);
            return true;
        }
    }

    private TextBox? FindSearchBox()
    {
        if (activePage == null || !pages.TryGetValue(Current.Command, out var page)) return null;
        var style = (Style)FindResource("SearchBox");
        var pending = new Queue<DependencyObject>();
        pending.Enqueue(page.View);
        while (pending.Count > 0)
        {
            var node = pending.Dequeue();
            if (node is TextBox { IsVisible: true } box && box.Style == style) return box;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) pending.Enqueue(VisualTreeHelper.GetChild(node, i));
        }
        return null;
    }

    private void CancelRunning_Click(object sender, RoutedEventArgs e)
    {
        if (gate.Cancel()) CancelBtn.IsEnabled = false;
    }

    public bool Confirm(string message) => MessageBox.Show(this, message, Current.Title,
        MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    public string? PickFolder(string title)
    {
        var picker = new OpenFolderDialog { Title = title };
        return picker.ShowDialog(this) == true ? picker.FolderName : null;
    }

    public void OpenInExplorer(string path, bool selectItem)
    {
        try
        {
            var psi = new ProcessStartInfo { FileName = "explorer.exe", UseShellExecute = false };
            psi.ArgumentList.Add(selectItem ? "/select," + path : path);
            Process.Start(psi);
        }
        catch { }
    }

    public void DiskChanged() => overview.RefreshDisk();

    public void ShowLog(string text) => Log.Text = text;

    public void RelaunchAsAdmin()
    {
        if (gate.IsBusy)
        {
            MessageBox.Show(this, "Vui lòng đợi thao tác hiện tại hoàn tất trước khi mở lại.", "Tối ưu Windows");
            return;
        }
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exe)) return;
            ShutdownPages();
            Process.Start(new ProcessStartInfo { FileName = exe, UseShellExecute = true, Verb = "runas" });
            Application.Current.Shutdown();
        }
        catch (Win32Exception)
        {
            // User declined the UAC prompt; stay open.
            Report("Đã hủy yêu cầu nâng quyền Quản trị viên.", StatusKind.Info);
        }
    }

    private void CopyLog_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(Log.Text)) return;
        try
        {
            Clipboard.SetText(Log.Text);
            Report("Đã sao chép nhật ký vào bộ nhớ tạm.", StatusKind.Success);
        }
        catch
        {
            Report("Không thể sao chép vào bộ nhớ tạm.", StatusKind.Error);
        }
    }

    private void ClearLog_Click(object sender, RoutedEventArgs e)
    {
        Log.Clear();
        Report("Đã xóa nội dung nhật ký.", StatusKind.Ready);
    }

    private void ShutdownPages()
    {
        foreach (var (model, _) in pages.Values) model.Shutdown();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        ShutdownPages();
        if (!gate.IsBusy) return;
        if (gate.Cancellable && gate.Cancel()) return;
        e.Cancel = true;
        MessageBox.Show(this, "Vui lòng đợi thao tác thực thi hiện tại hoàn tất để đảm bảo an toàn.", "Dọn đĩa");
    }
}
