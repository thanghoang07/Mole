using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace DonDia;

public partial class MainWindow
{
    // Independent Disk Space Analyzer state (non-blocking, drill-down history)
    private readonly ScanSlot analyzeScan = new();
    private bool analyzeLoading;
    private string? analyzedRootPath;
    private readonly Stack<string> analyzeHistory = new();
    private List<AnalyzeRow> analyzeEntries = new();
    private List<AnalyzeRow> analyzeLargeFiles = new();
    private string analyzeMode = "entries";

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
        if (Current.Command == ToolCommand.Analyze) UpdateStatus("Đã hủy phân tích dung lượng.", "info");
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
        if (Current.Command == ToolCommand.Analyze)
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
                start = MoleProcess.Bridge(ToolCommand.Analyze, folder);
            }

            var process = MoleProcess.Start(start, "Không thể khởi chạy công cụ phân tích.");
            if (!analyzeScan.Attach(scanId, process)) return;

            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            var stdout = await stdoutTask;
            var errors = await stderrTask;
            if (!analyzeScan.IsCurrent(scanId)) return;

            var jsonPayload = AnalyzeReport.ExtractJson(stdout, fromNativeTool: directExe);
            if (process.ExitCode == 0 && AnalyzeReport.LooksLikeReport(jsonPayload))
            {
                LoadAnalyzeResult(jsonPayload!);
                if (Current.Command == ToolCommand.Analyze)
                    UpdateStatus($"Đã phân tích xong: {analyzedRootPath}", "ready");
            }
            else
            {
                AnalyzeMetaText.Text = string.IsNullOrWhiteSpace(errors) ? "Không đọc được kết quả phân tích." : errors.Trim();
                if (Current.Command == ToolCommand.Analyze)
                    UpdateStatus("Phân tích dung lượng chưa hoàn tất.", "error");
            }
        }
        catch (Exception ex)
        {
            if (analyzeScan.IsCurrent(scanId))
            {
                AnalyzeMetaText.Text = ex.Message;
                if (Current.Command == ToolCommand.Analyze)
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
        var filtered = AnalyzeReport.Filter(source, AnalyzeSearch?.Text ?? "");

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

    private void LoadAnalyzeResult(string json)
    {
        var report = AnalyzeReport.Parse(json);
        analyzedRootPath = report.RootPath;

        AnalyzePathText.Text = analyzedRootPath;
        AnalyzeMetaText.Text = $"Tổng dung lượng: {Format.Bytes(report.TotalSize)}  ·  {report.StatusText}";
        AnalyzeBackBtn.IsEnabled = analyzeHistory.Count > 0;
        AnalyzeUpBtn.IsEnabled = !string.IsNullOrWhiteSpace(analyzedRootPath) && Directory.GetParent(analyzedRootPath.TrimEnd('\\', '/')) != null;
        AnalyzeOpenBtn.IsEnabled = !string.IsNullOrWhiteSpace(analyzedRootPath) && Directory.Exists(analyzedRootPath);

        analyzeEntries = report.Entries;
        analyzeLargeFiles = report.LargeFiles;
        analyzeMode = "entries";
        AnalyzeSearch.Text = "";
        RefreshAnalyzeGrid();
    }
}
