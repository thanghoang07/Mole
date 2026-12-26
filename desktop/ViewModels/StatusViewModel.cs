using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;

namespace DonDia;

public sealed class StatusViewModel : PageViewModel
{
    private enum LiveState { Running, Paused, Stopped }

    private readonly ScanSlot scan = new();
    private readonly Queue<double> cpuHistory = new();
    private readonly Queue<double> ramHistory = new();
    private readonly PageAction[] pauseSecondary;
    private readonly PageAction[] resumeSecondary;
    private LiveState live = LiveState.Running;
    private bool pausedByUser;

    private string hostText = "Đang kết nối cảm biến hệ thống…";
    private string hardwareText = "Tự động cập nhật mỗi 2 giây, có thể chuyển tab tự do";
    private string uptimeText = "";
    private string timeText = "Chưa có dữ liệu";
    private string cpuCoresText = "";
    private string cpuText = "--%";
    private string cpuWarning = "";
    private double cpuValue;
    private string ramText = "--%";
    private string ramWarning = "";
    private string ramDetail = "";
    private double ramValue;
    private string ramExtra = "Còn trống: —, Đệm: —";
    private string healthText = "--";
    private string healthMessage = "—";
    private double healthValue;
    private Brush healthBrush = Palette.Action;
    private Brush healthBackground = Palette.Selected;
    private string diskIoText = "Đọc: 0.0 MB/s, Ghi: 0.0 MB/s";
    private IReadOnlyList<DiskStatusItem> disks = Array.Empty<DiskStatusItem>();
    private IReadOnlyList<NetStatusItem> network = Array.Empty<NetStatusItem>();
    private IReadOnlyList<ProcessRow> processes = Array.Empty<ProcessRow>();

    public StatusViewModel(IAppHost host) : base(host)
    {
        PauseCommand = Command(TogglePause);
        RefreshCommand = Command(Refresh);
        pauseSecondary = new[] { new PageAction("Tạm dừng", PauseCommand, ActionKind.Safe) };
        resumeSecondary = new[] { new PageAction("Tiếp tục", PauseCommand, ActionKind.Safe) };
    }

    public RelayCommand PauseCommand { get; }
    public RelayCommand RefreshCommand { get; }
    public override System.Windows.Input.ICommand RefreshShortcut => RefreshCommand;

    public override IReadOnlyList<PageAction> SecondaryActions =>
        live == LiveState.Running ? pauseSecondary : resumeSecondary;

    public string HostText { get => hostText; private set => Set(ref hostText, value); }
    public string HardwareText { get => hardwareText; private set => Set(ref hardwareText, value); }
    public string UptimeText { get => uptimeText; private set => Set(ref uptimeText, value); }
    public string TimeText { get => timeText; private set => Set(ref timeText, value); }
    public string CpuCoresText { get => cpuCoresText; private set => Set(ref cpuCoresText, value); }
    public string CpuText { get => cpuText; private set => Set(ref cpuText, value); }
    public string CpuWarning { get => cpuWarning; private set => Set(ref cpuWarning, value); }
    public double CpuValue { get => cpuValue; private set => Set(ref cpuValue, value); }
    public string RamText { get => ramText; private set => Set(ref ramText, value); }
    public string RamWarning { get => ramWarning; private set => Set(ref ramWarning, value); }
    public string RamDetail { get => ramDetail; private set => Set(ref ramDetail, value); }
    public double RamValue { get => ramValue; private set => Set(ref ramValue, value); }
    public string RamExtra { get => ramExtra; private set => Set(ref ramExtra, value); }
    public string HealthText { get => healthText; private set => Set(ref healthText, value); }
    public string HealthMessage { get => healthMessage; private set => Set(ref healthMessage, value); }
    public double HealthValue { get => healthValue; private set => Set(ref healthValue, value); }
    public Brush HealthBrush { get => healthBrush; private set => Set(ref healthBrush, value); }
    public Brush HealthBackground { get => healthBackground; private set => Set(ref healthBackground, value); }
    public string DiskIoText { get => diskIoText; private set => Set(ref diskIoText, value); }
    public IReadOnlyList<DiskStatusItem> Disks { get => disks; private set => Set(ref disks, value); }
    public IReadOnlyList<NetStatusItem> Network { get => network; private set => Set(ref network, value); }
    public IReadOnlyList<ProcessRow> Processes { get => processes; private set => Set(ref processes, value); }

    /// <summary>Last samples, oldest first; the view redraws its sparkline when these change.</summary>
    public IReadOnlyList<double> CpuHistory => cpuHistory.ToArray();
    public IReadOnlyList<double> RamHistory => ramHistory.ToArray();

    public Brush LiveBackground => live == LiveState.Running ? Palette.Selected : Palette.Canvas;
    public Brush LiveBorder => Palette.Line;
    public Brush LiveDot => live == LiveState.Running ? Palette.Action : Palette.InkSoft;
    public Brush LiveForeground => live == LiveState.Running ? Palette.Action : Palette.InkSoft;
    public string LiveLabel => live switch
    {
        LiveState.Running => "Trực tiếp",
        LiveState.Paused => "Tạm dừng",
        _ => "Đã dừng"
    };
    public string PauseLabel => live == LiveState.Running ? "Tạm dừng" : "Tiếp tục";

    protected override void OnActivated() => Start();

    protected override void OnDeactivated()
    {
        pausedByUser = false;
        scan.Stop();
    }

    public override void Shutdown() => scan.Stop();

    private void Refresh()
    {
        pausedByUser = false;
        Start();
    }

    private void TogglePause()
    {
        if (pausedByUser || live != LiveState.Running)
        {
            pausedByUser = false;
            Start();
            return;
        }
        pausedByUser = true;
        scan.Stop();
        SetLive(LiveState.Paused);
        Host.Report("Đã tạm dừng cập nhật số liệu hệ thống.", StatusKind.Info);
    }

    private void Start()
    {
        int runId = scan.Begin();
        SetLive(LiveState.Running);
        Host.Report("Đang theo dõi hệ thống theo thời gian thực… (có thể chuyển tab tự do)", StatusKind.Ready);
        _ = RunLoopAsync(runId);
    }

    private void SetLive(LiveState state)
    {
        live = state;
        Raise(nameof(LiveBackground));
        Raise(nameof(LiveBorder));
        Raise(nameof(LiveDot));
        Raise(nameof(LiveForeground));
        Raise(nameof(LiveLabel));
        Raise(nameof(PauseLabel));
        ActionsChanged();
    }

    private async Task RunLoopAsync(int runId)
    {
        try
        {
            var statusExe = MoleProcess.FindNativeTool("status.exe");
            var start = statusExe != null
                ? MoleProcess.Native(statusExe, "--watch", "--interval=2s")
                : MoleProcess.Bridge(ToolCommand.Status, sta: false);

            var process = MoleProcess.Start(start);
            if (!scan.Attach(runId, process)) return;

            // PumpAsync also drains stderr; an undrained stderr pipe could stall the monitor.
            await MoleProcess.PumpAsync(process, line =>
            {
                if (!scan.IsCurrent(runId) || string.IsNullOrWhiteSpace(line)) return;
                var json = line.StartsWith(MoleProcess.StatusMarker, StringComparison.Ordinal)
                    ? line.Substring(MoleProcess.StatusMarker.Length)
                    : line.Trim();
                if (json.StartsWith("{", StringComparison.Ordinal))
                    ApplyJson(json);
            }, () => scan.IsCurrent(runId));
            scan.Complete(runId);
        }
        catch
        {
            if (scan.IsCurrent(runId) && IsActive)
            {
                SetLive(LiveState.Stopped);
                Host.Report("Không thể kết nối công cụ theo dõi hệ thống.", StatusKind.Error);
            }
        }
    }

    /// <summary>Applies one monitor sample; a malformed one is skipped and the next arrives in 2 s.</summary>
    internal void ApplyJson(string json)
    {
        StatusSnapshot snapshot;
        try { snapshot = StatusSnapshot.Parse(json); }
        catch { return; }
        Apply(snapshot);
    }

    private void Apply(StatusSnapshot s)
    {
        HostText = s.HostText;
        HardwareText = s.HardwareText;
        UptimeText = s.UptimeText;
        TimeText = $"Cập nhật lúc {DateTime.Now:HH:mm:ss}";

        if (s.CpuCoresText != null) CpuCoresText = s.CpuCoresText;
        CpuText = $"{s.Cpu:N1}%";
        CpuWarning = s.CpuWarning;
        CpuValue = Math.Clamp(s.Cpu, 0, 100);
        Push(cpuHistory, s.Cpu, nameof(CpuHistory));

        if (s.Memory != null)
        {
            RamText = s.Memory.Value;
            RamWarning = s.RamWarning;
            RamDetail = s.Memory.Detail;
            RamValue = Math.Clamp(s.MemoryPercent, 0, 100);
            RamExtra = s.Memory.Extra;
        }
        Push(ramHistory, s.MemoryPercent, nameof(RamHistory));

        HealthText = $"{s.Health:N0}";
        HealthMessage = s.HealthMessage;
        HealthValue = Math.Clamp(s.Health, 0, 100);
        HealthBrush = s.HealthBrush;
        HealthBackground = s.HealthBackground;

        if (s.DiskIoText != null) DiskIoText = s.DiskIoText;
        Disks = s.Disks;
        Network = s.Network;
        Processes = s.TopProcesses;
    }

    private void Push(Queue<double> history, double value, string property)
    {
        history.Enqueue(Math.Clamp(value, 0, 100));
        while (history.Count > Sparkline.MaxPoints) history.Dequeue();
        Raise(property);
    }
}
