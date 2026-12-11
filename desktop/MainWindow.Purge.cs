using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace DonDia;

public partial class MainWindow
{
    // Independent Purge Projects state (auto-scanned, cached per session, non-blocking scan)
    private readonly ScanSlot purgeScan = new();
    private bool purgeLoaded;
    private bool purgeLoading;
    private List<ProjectItem> allPurgeProjects = new();
    private string? previewedProjectPath;

    private void PurgeRefresh_Click(object sender, RoutedEventArgs e)
    {
        if (busy) return;
        _ = LoadPurgeProjectsAsync(forceRefresh: true);
    }

    private async void PurgePaths_Click(object sender, RoutedEventArgs e)
    {
        if (busy) return;
        await RunAsync(ToolCommand.Paths);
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
        if (Current.Command == ToolCommand.PurgeList)
            UpdateStatus("Đang quét thư mục build trong các dự án… (có thể chuyển tab tự do)", "busy");

        try
        {
            var process = MoleProcess.Start(MoleProcess.Bridge(ToolCommand.PurgeList));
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
                if (Current.Command == ToolCommand.PurgeList)
                    UpdateStatus($"Đã tìm thấy {allPurgeProjects.Count} dự án có thể dọn.", "ready");
            }
            else
            {
                PurgeSummaryCount.Text = "Không thể quét danh sách dự án.";
                PurgeSummarySize.Text = string.IsNullOrWhiteSpace(errors) ? "" : errors.Trim();
                if (Current.Command == ToolCommand.PurgeList)
                    UpdateStatus("Không thể quét danh sách dự án.", "error");
            }
        }
        catch (Exception ex)
        {
            if (purgeScan.IsCurrent(scanId))
            {
                PurgeSummaryCount.Text = "Lỗi khi quét dự án.";
                PurgeSummarySize.Text = ex.Message;
                if (Current.Command == ToolCommand.PurgeList)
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
        allPurgeProjects = PurgeCatalog.Parse(json);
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
        var list = PurgeCatalog.Filter(allPurgeProjects, PurgeSearch?.Text ?? "", PurgeSort?.SelectedIndex ?? PurgeCatalog.SortBySize);

        PurgeList.ItemsSource = list;
        PurgeEmptyState.Visibility = (list.Count == 0 && !purgeLoading) ? Visibility.Visible : Hidden;

        long totalBytes = list.Sum(p => p.TotalSizeKb) * 1024L;
        PurgeSummaryCount.Text = list.Count == allPurgeProjects.Count
            ? $"{list.Count} dự án có thể dọn"
            : $"Hiển thị {list.Count} / {allPurgeProjects.Count} dự án";
        PurgeSummarySize.Text = totalBytes > 0 ? $"·  Có thể giải phóng {Format.Bytes(totalBytes)}" : "";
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
        await RunInlinePurgeTaskAsync(ToolCommand.PurgePreview, proj);
    }

    private async void PurgeApply_Click(object sender, RoutedEventArgs e)
    {
        if (PurgeList.SelectedItem is not ProjectItem proj) return;
        if (!Confirm($"Xóa vĩnh viễn {proj.ArtifactCount} thư mục build ({proj.TotalSizeText}) trong dự án '{proj.Name}'?")) return;
        await RunInlinePurgeTaskAsync(ToolCommand.PurgeApply, proj);
    }

    private async Task RunInlinePurgeTaskAsync(string command, ProjectItem proj)
    {
        if (busy) return;
        busy = true;
        stopped = false;
        bool isApply = command == ToolCommand.PurgeApply;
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
}
