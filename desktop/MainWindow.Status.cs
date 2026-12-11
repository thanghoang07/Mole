using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DonDia;

public partial class MainWindow
{
    // Independent live system monitor state (never blocks tab switching)
    private readonly ScanSlot statusScan = new();
    private bool statusPausedByUser;
    private readonly Queue<double> cpuHistory = new();
    private readonly Queue<double> ramHistory = new();
    private const int SparklineMaxPoints = 30;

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
        StatusLivePill.Background = running ? Palette.Emerald50 : Palette.Gray100;
        StatusLivePill.BorderBrush = running ? Palette.Emerald200 : Palette.Gray300;
        StatusLiveDot.Fill = running ? Palette.Emerald500 : Palette.Gray500;
        StatusLiveLabel.Text = running ? "Trực tiếp" : paused ? "Tạm dừng" : "Đã dừng";
        StatusLiveLabel.Foreground = running ? Palette.Emerald800 : Palette.Gray600;
        StatusPauseBtn.Content = running ? "Tạm dừng" : "Tiếp tục";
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
                : MoleProcess.Bridge(ToolCommand.Status, sta: false);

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
            if (statusScan.IsCurrent(runId) && Current.Command == ToolCommand.Status)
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
        // A malformed sample is skipped, as before; the next one arrives in 2 s.
        try { ApplyStatusSnapshot(StatusSnapshot.Parse(json)); }
        catch { }
    }

    private void ApplyStatusSnapshot(StatusSnapshot s)
    {
        StatusHostText.Text = s.HostText;
        StatusHardwareSub.Text = s.HardwareText;
        StatusUptimeText.Text = s.UptimeText;
        StatusTimeText.Text = $"Cập nhật lúc {DateTime.Now:HH:mm:ss}";

        if (s.CpuCoresText != null) CpuCoresText.Text = s.CpuCoresText;
        CpuValText.Text = $"{s.Cpu:N1}%";
        CpuBar.Value = Math.Clamp(s.Cpu, 0, 100);
        UpdateSparkline(CpuSparkline, CpuSparkCanvas, cpuHistory, s.Cpu);

        if (s.Memory != null)
        {
            RamValText.Text = s.Memory.Value;
            RamDetailText.Text = s.Memory.Detail;
            RamBar.Value = Math.Clamp(s.MemoryPercent, 0, 100);
            RamExtraText.Text = s.Memory.Extra;
        }
        UpdateSparkline(RamSparkline, RamSparkCanvas, ramHistory, s.MemoryPercent);

        HealthValText.Text = $"{s.Health:N0}";
        HealthMsgText.Text = s.HealthMessage;
        HealthBar.Value = Math.Clamp(s.Health, 0, 100);
        HealthValText.Foreground = s.HealthBrush;
        HealthBar.Foreground = s.HealthBrush;
        HealthMsgText.Foreground = s.HealthBrush;
        HealthBadge.Background = s.HealthBackground;

        if (s.DiskIoText != null) StatusDiskIoText.Text = s.DiskIoText;
        StatusDisksList.ItemsSource = s.Disks;
        StatusNetList.ItemsSource = s.Network;
        ProcessGrid.ItemsSource = s.TopProcesses;
    }
}
