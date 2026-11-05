using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;

namespace DonDia;

public partial class MainWindow : Window
{
    private sealed record Tool(string Title, string Description, string Hint, string Action,
        string Command, string? Apply = null, string? ExtraLabel = null, string? ExtraCommand = null);
    private readonly Tool[] tools =
    {
        new("Dọn tệp", "Dọn bộ nhớ đệm, nhật ký và tệp tạm của tài khoản Windows.", "", "Quét xem trước", "clean", "Dọn dẹp…", "Đường dẫn bảo vệ", "protect"),
        new("Gỡ ứng dụng", "Chọn một ứng dụng để xem cách gỡ và thư mục còn sót.", "Danh sách lấy từ các ứng dụng Windows đã cài. Bạn có thể hủy sau khi xem trước.", "Chọn ứng dụng…", "uninstall"),
        new("Tối ưu Windows", "Kiểm tra ổ đĩa và các tác vụ bảo trì mạng, bộ nhớ đệm.", "Xem trước để biết bước nào có thể thực hiện với quyền hiện tại.", "Xem trước", "optimize", "Chạy tối ưu…"),
        new("Phân tích dung lượng", "Xem dung lượng từng mục và các tệp lớn trong thư mục bạn chọn.", "Chọn thư mục hoặc ổ đĩa để phân tích.", "Chọn thư mục…", "analyze"),
        new("Theo dõi hệ thống", "Theo dõi CPU, RAM, ổ đĩa, mạng và các tiến trình đang hoạt động.", "Bắt đầu theo dõi để xem số liệu trên máy này.", "Bắt đầu theo dõi", "status"),
        new("Dọn dự án", "Tìm thư mục build và bộ nhớ đệm trong các dự án.", "Chọn thư mục quét nếu dự án nằm ngoài các vị trí mặc định.", "Tìm và chọn dự án…", "purge", null, "Thư mục quét", "paths"),
        new("Lịch sử", "Xem những thao tác Mole CLI đã ghi nhận trên máy.", "Nhấn Đọc lịch sử để xem các thao tác gần đây.", "Đọc lịch sử", "history"),
        new("Quản lý CLI", "Xem phiên bản, trợ giúp và quản lý bản CLI cài riêng.", "Cập nhật và gỡ chỉ áp dụng cho bản cài riêng trong LocalAppData. Nhánh my-gui được cập nhật qua Git.", "Phiên bản và trợ giúp", "about", "Gỡ CLI cài riêng…", "Cập nhật CLI cài riêng…", "update")
    };
    private Tool Current => tools[Menu.SelectedIndex];
    private bool busy;
    private bool stopped;
    private Process? monitor;
    private static readonly Visibility Hidden = Visibility.Collapsed;

    public MainWindow()
    {
        InitializeComponent();
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
            var free = drive.AvailableFreeSpace;
            var total = drive.TotalSize;
            DiskInfo.Text = $"{drive.Name}   {free / 1073741824d:N1} GiB trống trên {total / 1073741824d:N1} GiB";
            DiskUsage.Value = 100d * (total - free) / total;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiskInfo.Text = "Chưa đọc được dung lượng ổ đĩa.";
            DiskUsage.Visibility = Hidden;
        }
        foreach (var tool in tools) Menu.Items.Add(tool.Title);
        Menu.SelectedIndex = 0;
    }

    private void ChangePage(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        var page = Current;
        Heading.Text = page.Title;
        Intro.Text = page.Description;
        Scan.Content = page.Action;
        Clean.Content = page.Apply;
        Clean.Visibility = page.Apply == null ? Hidden : Visibility.Visible;
        Clean.IsEnabled = page.Command == "about";
        Extra.Content = page.ExtraLabel;
        Extra.Visibility = page.ExtraLabel == null ? Hidden : Visibility.Visible;
        bool home = page.Command == "clean";
        Overview.Visibility = home ? Visibility.Visible : Hidden;
        Log.Visibility = home ? Hidden : Visibility.Visible;
        Log.Text = page.Hint;
        Status.Text = "Sẵn sàng.";
    }

    private async void RunPrimary(object sender, RoutedEventArgs e)
    {
        if (busy)
        {
            StopMonitoring();
            return;
        }
        string? folder = null;
        if (Current.Command == "analyze")
        {
            var picker = new OpenFolderDialog { Title = "Chọn thư mục hoặc ổ đĩa cần phân tích" };
            if (picker.ShowDialog(this) != true) return;
            folder = picker.FolderName;
        }
        await RunAsync(Current.Command, folder);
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

    private bool Confirm(string message) => MessageBox.Show(this, message, Current.Title,
        MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    private async void RunExtra(object sender, RoutedEventArgs e)
    {
        var command = Current.ExtraCommand;
        if (command != null && (command != "update" || Confirm("Cập nhật bản Mole CLI cài riêng trên máy?")))
            await RunAsync(command);
    }

    private async Task RunAsync(string command, string? folder = null)
    {
        if (busy) return;
        busy = true;
        stopped = false;
        bool live = command == "status";
        Menu.IsEnabled = Clean.IsEnabled = Extra.IsEnabled = Scan.IsEnabled = false;
        Overview.Visibility = Hidden;
        Log.Visibility = Visibility.Visible;
        Log.Text = "Đang khởi động công cụ…" + Environment.NewLine;
        Status.Text = "Đang chạy…";
        try
        {
            var root = new DirectoryInfo(AppContext.BaseDirectory);
            while (root != null && !File.Exists(Path.Combine(root.FullName, "mole.ps1"))) root = root.Parent;
            if (root == null) throw new IOException("Không tìm thấy thư mục mã nguồn.");
            var start = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                WorkingDirectory = root.FullName, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            foreach (var arg in new[] { "-NoProfile", "-STA", "-NonInteractive", "-File",
                Path.Combine(root.FullName, "desktop", "tools.ps1"), command }) start.ArgumentList.Add(arg);
            if (folder != null) start.ArgumentList.Add(folder);
            using var process = Process.Start(start) ?? throw new IOException("Không thể mở PowerShell.");
            if (live)
            {
                monitor = process;
                Scan.Content = "Dừng theo dõi";
                Scan.IsEnabled = true;
            }
            var stderr = process.StandardError.ReadToEndAsync();
            string? line;
            while ((line = await process.StandardOutput.ReadLineAsync()) != null)
            {
                if (live && line == "===SNAPSHOT===") { Log.Clear(); continue; }
                Log.AppendText(Regex.Replace(line, @"\x1b\[[0-?]*[ -/]*[@-~]", "") + Environment.NewLine);
                if (!live) Log.ScrollToEnd();
            }
            await process.WaitForExitAsync();
            var errors = await stderr;
            Log.AppendText(errors);
            bool ok = process.ExitCode == 0 && string.IsNullOrWhiteSpace(errors);
            if (command is "clean" or "optimize")
            {
                ok &= Log.Text.Contains("Dry run complete") && !Log.Text.Contains("Cleanup error:");
                Clean.IsEnabled = ok;
            }
            if (command == "clean-apply") ok &= Log.Text.Contains("Cleanup complete") && !Log.Text.Contains("Cleanup error:");
            Status.Text = stopped ? "Đã dừng theo dõi." : ok ? "Đã kết thúc. Xem kết quả ở trên." : "Chưa hoàn tất. Xem chi tiết ở trên.";
        }
        catch (Exception ex) { Status.Text = "Không thể hoàn tất."; Log.AppendText(ex.Message); }
        finally
        {
            monitor = null;
            busy = false;
            Menu.IsEnabled = Scan.IsEnabled = Extra.IsEnabled = true;
            Scan.Content = Current.Action;
            if (Current.Command == "about") Clean.IsEnabled = true;
        }
    }

    private void StopMonitoring()
    {
        if (monitor is not { HasExited: false }) return;
        stopped = true;
        try { monitor.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
        Scan.IsEnabled = false;
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!busy) return;
        if (monitor != null) { StopMonitoring(); return; }
        e.Cancel = true;
        MessageBox.Show(this, "Vui lòng đợi thao tác hiện tại hoàn tất.", "Dọn đĩa");
    }
}
