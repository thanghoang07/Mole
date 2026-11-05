using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;

namespace DonDia;

public partial class MainWindow : Window
{
    private bool busy;
    public MainWindow() => InitializeComponent();

    private async void ScanClick(object sender, RoutedEventArgs e) => await RunAsync(preview: true);

    private async void CleanClick(object sender, RoutedEventArgs e)
    {
        if (!Clean.IsEnabled || busy) return;
        var answer = MessageBox.Show(this,
            "Mole CLI sẽ quét lại và xóa các mục đủ điều kiện tại thời điểm chạy. Danh sách có thể khác bản xem trước. Tiếp tục?",
            "Xác nhận dọn dẹp", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (answer == MessageBoxResult.Yes) await RunAsync(preview: false);
    }

    private async Task RunAsync(bool preview)
    {
        if (busy) return;
        busy = true;
        Scan.IsEnabled = Clean.IsEnabled = false;
        Log.Clear();
        Status.Text = preview ? "Đang quét…" : "Đang dọn dẹp…";
        try
        {
            var root = new DirectoryInfo(AppContext.BaseDirectory);
            while (root != null && !File.Exists(Path.Combine(root.FullName, "mole.ps1")))
                root = root.Parent;
            if (root == null) throw new FileNotFoundException("Hãy chạy ứng dụng bên trong thư mục mã nguồn có mole.ps1.");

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
            foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-Command" })
                start.ArgumentList.Add(arg);
            start.ArgumentList.Add("[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false); & .\\mole.ps1 clean" +
                (preview ? " --dry-run" : "") + "; exit $LASTEXITCODE");
            if (preview) start.Environment["MOLE_DRY_RUN"] = "1";
            using var process = Process.Start(start) ?? throw new IOException("Không thể mở PowerShell.");
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            var errors = await stderr;
            var report = Regex.Replace(await stdout, @"\x1b\[[0-?]*[ -/]*[@-~]", "");
            Log.Text = (report + Environment.NewLine + errors).Trim();
            Log.ScrollToEnd();
            bool ok = process.ExitCode == 0 && string.IsNullOrWhiteSpace(errors)
                && !report.Contains("Cleanup error:", StringComparison.OrdinalIgnoreCase)
                && report.Contains(preview ? "Dry run complete" : "Cleanup complete", StringComparison.OrdinalIgnoreCase);
            Clean.IsEnabled = ok && preview;
            Status.Text = !ok ? "Chưa xác nhận được kết quả. Hãy kiểm tra nhật ký rồi quét lại."
                : preview ? "Đã quét xong. Hãy xem kết quả trước khi dọn." : "Đã dọn xong.";
        }
        catch (Exception ex)
        {
            Status.Text = "Không thể hoàn tất.";
            Log.Text = ex.Message;
        }
        finally
        {
            Scan.IsEnabled = true;
            busy = false;
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!busy) return;
        e.Cancel = true;
        MessageBox.Show(this, "Vui lòng đợi thao tác hiện tại hoàn tất.", "Dọn đĩa");
    }
}
