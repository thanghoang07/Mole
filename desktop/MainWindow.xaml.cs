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
using System.Windows.Data;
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
    internal static readonly Tool[] Tools =
    {
        new("Dọn tệp", "Dọn tệp", "Dọn bộ nhớ đệm, nhật ký và tệp tạm của tài khoản Windows.",
            "", "", ToolCommand.Clean, "", Section: 1),
        new("Gỡ ứng dụng", "Gỡ ứng dụng", "Tìm kiếm, so sánh dung lượng và xem trước cách gỡ ứng dụng cùng thư mục còn sót.",
            "Nhấn 'Quét ứng dụng' để tải danh sách ứng dụng Windows đã cài.", "", ToolCommand.UninstallList, "", Section: 1),
        new("Dọn dự án", "Dọn dự án", "Tìm thư mục build và bộ nhớ đệm nặng trong các dự án phát triển.",
            "Nhấn 'Quét dự án' để tìm các thư mục build có thể dọn.", "", ToolCommand.PurgeList, "", Section: 1),
        new("Phân tích dung lượng", "Phân tích", "Xem trực quan dung lượng từng thư mục và các tệp lớn nhất trong thư mục bạn chọn.",
            "Chọn thư mục hoặc ổ đĩa để phân tích.", "", ToolCommand.Analyze, "", Section: 2),
        new("Theo dõi hệ thống", "Hệ thống", "Theo dõi CPU, RAM, điểm sức khỏe, ổ đĩa, mạng và tiến trình theo thời gian thực.",
            "Nhấn 'Bắt đầu theo dõi' để cập nhật số liệu trực tiếp.", "", ToolCommand.Status, "", Section: 2),
        new("Tối ưu Windows", "Tối ưu", "Kiểm tra ổ đĩa và các tác vụ bảo trì mạng, bộ nhớ đệm theo quyền hiện tại.",
            "Xem trước để biết bước nào có thể thực hiện với quyền hiện tại.", "", ToolCommand.Optimize, "", Section: 3),
        new("Lịch sử", "Lịch sử", "Xem những thao tác Mole CLI đã ghi nhận trong nhật ký hệ thống.",
            "Nhấn 'Đọc lịch sử' để xem các thao tác gần đây.", "Đọc lịch sử", ToolCommand.History, "", Section: 3),
        new("Quản lý CLI", "Quản lý CLI", "Xem phiên bản, trợ giúp và quản lý bản CLI cài riêng trong LocalAppData.",
            "Cập nhật và gỡ chỉ áp dụng cho bản cài riêng trong LocalAppData. Nhánh my-gui được cập nhật qua Git.",
            "Phiên bản và trợ giúp", ToolCommand.About, "", Section: 3,
            Apply: "Gỡ CLI cài riêng…", ExtraLabel: "Cập nhật CLI cài riêng…", ExtraCommand: ToolCommand.Update)
    };

    private static readonly Visibility Hidden = Visibility.Collapsed;

    private readonly TaskGate gate = new();
    private readonly ActionBarViewModel actionBar;
    private readonly Dictionary<string, string> pageLogs = new();
    private List<CleanGroup> pendingCleanSelection = new();
    private readonly OverviewViewModel overview;
    private readonly Dictionary<string, (PageViewModel Model, FrameworkElement View)> pages;
    private PageViewModel? activePage;
    private bool showingLogOverlay;

    public MainWindow()
    {
        InitializeComponent();
        bool isAdministrator = DetectPrivileges();

        actionBar = new ActionBarViewModel(gate);
        ActionBar.DataContext = actionBar;

        overview = new OverviewViewModel(this);
        var analyze = new AnalyzeViewModel(this);
        Tool FindTool(string command) => Tools.Single(t => t.Command == command);
        pages = new()
        {
            [ToolCommand.Clean] = (overview, OverviewView),
            [ToolCommand.UninstallList] = (new UninstallViewModel(this), UninstallView),
            [ToolCommand.PurgeList] = (new PurgeViewModel(this), PurgeView),
            [ToolCommand.Analyze] = (analyze, AnalyzeView),
            [ToolCommand.Status] = (new StatusViewModel(this), StatusView),
            [ToolCommand.Optimize] = (new OptimizeViewModel(this, isAdministrator), OptimizeView),
            [ToolCommand.History] = (new LogPageViewModel(this, FindTool(ToolCommand.History)), LogContainer),
            [ToolCommand.About] = (new LogPageViewModel(this, FindTool(ToolCommand.About)), LogContainer),
        };
        foreach (var (model, view) in pages.Values)
            if (view != LogContainer) view.DataContext = model;
        gate.PropertyChanged += (_, _) => OnGateChanged();

        overview.RefreshDisk();
        analyze.LoadQuickTargets();
        var menuView = new ListCollectionView(Tools);
        menuView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(Tool.Section)));
        Menu.ItemsSource = menuView;
        Menu.SelectedIndex = 0;
    }

    public TaskGate Gate => gate;

    private Tool Current => Menu.SelectedItem as Tool ?? Tools[0];

    private bool IsLogPage => activePage is LogPageViewModel;

    private bool DetectPrivileges()
    {
        bool admin = false;
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            admin = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            PrivBadgeBox.ToolTip = admin ? "Quyền: Quản trị viên (Administrator)" : "Quyền: Người dùng chuẩn";
        }
        catch { }
        PrivText.Text = admin ? "Quyền: Quản trị" : "Quyền: Chuẩn";
        PrivText.Foreground = admin ? Palette.Action : Palette.InkSoft;
        return admin;
    }

    private void OnGateChanged()
    {
        Menu.IsEnabled = !gate.LocksNavigation;
        BusyBar.Visibility = gate.IsBusy ? Visibility.Visible : Visibility.Hidden;
    }

    private void OnActionButtonVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is false && sender is UIElement el && el.IsKeyboardFocusWithin)
            Keyboard.Focus(PageContentHost);
    }

    public void Report(string message, StatusKind kind)
    {
        Status.Text = message;
        StatusDot.Fill = kind switch
        {
            StatusKind.Ready or StatusKind.Success => Palette.Action,
            StatusKind.Busy => Palette.Reclaimable,
            StatusKind.Error => Palette.Danger,
            StatusKind.Info => Palette.Used,
            _ => Palette.InkSoft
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

    private void UpdateLogToggle()
    {
        if (IsLogPage)
        {
            ToggleLogBtn.Visibility = Hidden;
            return;
        }
        bool hasLog = showingLogOverlay || pageLogs.ContainsKey(Current.Command) || activePage?.LogText != null;
        ToggleLogBtn.Visibility = hasLog ? Visibility.Visible : Hidden;
        ToggleLogBtn.Content = showingLogOverlay ? "Quay lại trang" : "Xem nhật ký";
    }

    private void ShowActiveToolView()
    {
        foreach (var (_, view) in pages.Values) view.Visibility = Hidden;
        LogContainer.Visibility = Hidden;

        if (IsLogPage || showingLogOverlay)
        {
            LogContainer.Visibility = Visibility.Visible;
        }
        else if (pages.TryGetValue(Current.Command, out var page))
        {
            page.View.Visibility = Visibility.Visible;
        }
        UpdateLogToggle();
    }

    private void ChangePage(object sender, SelectionChangedEventArgs e)
    {
        var tool = Current;
        activePage?.Deactivate();
        activePage = pages.TryGetValue(tool.Command, out var page) ? page.Model : null;

        Heading.Text = tool.Title;
        Intro.Text = tool.Description;
        SummaryBanner.Visibility = Hidden;
        showingLogOverlay = false;

        Log.Text = activePage?.LogText ?? (pageLogs.TryGetValue(tool.Command, out var saved) ? saved : tool.Hint);
        ShowActiveToolView();

        actionBar.Page = activePage;

        if (activePage != null) activePage.Activate();
        else Report("Sẵn sàng.", StatusKind.Ready);
    }

    public void ToggleLog()
    {
        if (IsLogPage) return;
        showingLogOverlay = !showingLogOverlay;
        ShowActiveToolView();
    }

    private void ToggleLog_Click(object sender, RoutedEventArgs e) => ToggleLog();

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
        bool hasSized = chosen.Any(g => !g.Owner);
        var bytes = chosen.Where(g => !g.Owner).Sum(g => g.SizeBytes);
        var header = hasSized
            ? $"Dọn {chosen.Count} nhóm đã chọn (khoảng {Format.Bytes(bytes)})?\n\n"
            : $"Dọn {chosen.Count} nhóm đã chọn (chưa ước tính được dung lượng)?\n\n";
        if (!Confirm(header +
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

        var pageCommand = Current.Command;
        bool staysOnPage = command is ToolCommand.Clean or ToolCommand.CleanApply;
        overview.BeginRun(command);
        SummaryBanner.Visibility = Hidden;
        showingLogOverlay = !staysOnPage;
        pageLogs[pageCommand] = "";
        ShowActiveToolView();

        Log.Text = "Đang khởi động công cụ…" + Environment.NewLine;
        Report(command switch
        {
            ToolCommand.Clean => "Đang quét…",
            ToolCommand.CleanApply => "Đang dọn…",
            _ => "Đang chạy…"
        }, StatusKind.Busy);

        try
        {
            using var process = MoleProcess.Start(MoleProcess.Bridge(command, target));
            gate.Attach(process);

            string resultLine = "";
            var errors = await MoleProcess.PumpAsync(process, line =>
            {
                if (line.StartsWith("===RESULT===", StringComparison.Ordinal)) { resultLine = line; return; }
                var cleanLine = MoleProcess.StripAnsi(line);
                Log.AppendText(cleanLine + Environment.NewLine);
                Log.ScrollToEnd();
                if (staysOnPage && CliOutcome.StepName(cleanLine) is { } step)
                    Report(command == ToolCommand.Clean ? $"Đang quét: {step}" : $"Đang dọn: {step}", StatusKind.Busy);
            });
            if (!string.IsNullOrWhiteSpace(errors)) Log.AppendText(errors);

            if (gate.Stopped)
            {
                if (command == ToolCommand.Clean) overview.SetCancelled();
                else if (command == ToolCommand.CleanApply) overview.SetCleaned(false, null);
                Report("Đã hủy tác vụ.", StatusKind.Info);
                return;
            }
            bool ok = process.ExitCode == 0 && string.IsNullOrWhiteSpace(errors);
            if (command == ToolCommand.OptimizeApply)
                ok &= CliOutcome.OperationSucceeded(resultLine, preview: false);

            if (command is ToolCommand.Clean or ToolCommand.Optimize)
            {
                ok &= CliOutcome.PreviewSucceeded(Log.Text + Environment.NewLine + resultLine);
                var totals = CliOutcome.ExtractCleanTotals(Log.Text);
                if (command == ToolCommand.Clean)
                    overview.SetPreviewResult(ok, totals, ok ? CliOutcome.CleanGroups(resultLine) : null);

                if (!ok)
                {
                    ShowSummary(
                        "Quét xem trước chưa hoàn tất",
                        "Có cảnh báo hoặc lỗi xảy ra trong quá trình quét. Mở nhật ký để xem lỗi.",
                        isError: true);
                }
            }
            else if (command == ToolCommand.CleanApply)
            {
                ok &= CliOutcome.CleanupSucceeded(Log.Text + Environment.NewLine + resultLine);
                var freedBytes = CliOutcome.FreedBytes(resultLine);
                overview.SetCleanResults(CliOutcome.ReconcileClean(pendingCleanSelection, CliOutcome.CleanGroups(resultLine)),
                    CliOutcome.Retained(resultLine));
                overview.SetCleaned(ok, freedBytes);
                if (!ok)
                {
                    ShowSummary(
                        "Dọn chưa hoàn tất",
                        "Một số mục gặp lỗi. Mở nhật ký để xem lỗi.",
                        isError: true);
                }
            }

            Report(ok ? "Đã hoàn tất." : "Chưa hoàn tất. Xem chi tiết trong nhật ký.", ok ? StatusKind.Success : StatusKind.Error);
        }
        catch (Exception ex)
        {
            if (gate.Stopped)
            {
                if (command == ToolCommand.Clean) overview.SetCancelled();
                else if (command == ToolCommand.CleanApply) overview.SetCleaned(false, null);
            }
            else
            {
                if (command == ToolCommand.Clean)
                {
                    overview.SetPreviewResult(false);
                    ShowSummary("Quét xem trước chưa hoàn tất", ex.Message, isError: true);
                }
                else if (command == ToolCommand.CleanApply)
                {
                    overview.SetCleaned(false, null);
                    ShowSummary("Dọn chưa hoàn tất", ex.Message, isError: true);
                }
                Report("Không thể hoàn tất.", StatusKind.Error);
                Log.AppendText(ex.Message + Environment.NewLine);
            }
        }
        finally
        {
            pageLogs[pageCommand] = Log.Text;
            gate.Exit();
            UpdateLogToggle();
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
                actionBar.Cancel.Refresh();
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
        if (activePage == null || IsLogPage || showingLogOverlay || !pages.TryGetValue(Current.Command, out var page)) return null;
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

    public void ShowLog(string text)
    {
        Log.Text = text;
        UpdateLogToggle();
    }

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
        if (gate.IsBusy)
        {
            if (pageLogs.ContainsKey(Current.Command)) pageLogs[Current.Command] = "";
        }
        else
        {
            pageLogs.Remove(Current.Command);
        }
        UpdateLogToggle();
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
