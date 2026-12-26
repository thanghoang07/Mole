using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;

namespace DonDia;

/// <summary>
/// One `status --watch` sample turned into display text. A section the tool omitted
/// stays null so the page keeps showing the previous value, as before the split.
/// </summary>
internal sealed record StatusSnapshot
{
    public required string HostText { get; init; }
    public required string HardwareText { get; init; }
    public required string UptimeText { get; init; }

    public required double Cpu { get; init; }
    public required string CpuWarning { get; init; }
    public string? CpuCoresText { get; init; }

    public required double MemoryPercent { get; init; }
    public required string RamWarning { get; init; }
    public MemoryText? Memory { get; init; }

    public required double Health { get; init; }
    public required string HealthMessage { get; init; }
    public required SolidColorBrush HealthBrush { get; init; }
    public required SolidColorBrush HealthBackground { get; init; }

    public string? DiskIoText { get; init; }
    public required List<DiskStatusItem> Disks { get; init; }
    public required List<NetStatusItem> Network { get; init; }
    public required List<ProcessRow> TopProcesses { get; init; }

    public sealed record MemoryText(string Value, string Detail, string Extra);

    public static StatusSnapshot Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        string host = root.Str("host");
        string uptime = root.Str("uptime");
        long procsCount = root.Long("procs");

        string model = "", cpuModel = "", osVer = "";
        if (root.TryObject("hardware", out var hw))
        {
            model = hw.Str("model");
            cpuModel = hw.Str("cpu_model");
            osVer = hw.Str("os_version");
        }

        var hardwareParts = new[] { cpuModel, osVer }.Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
        var uptimeParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(uptime)) uptimeParts.Add($"Hoạt động: {uptime}");
        if (procsCount > 0) uptimeParts.Add($"{procsCount} tiến trình");

        double cpu = 0;
        string? cores = null;
        if (root.TryObject("cpu", out var cpuEl))
        {
            cpu = cpuEl.Double("usage");
            long coreCount = cpuEl.Long("core_count");
            cores = coreCount > 0 ? $"{coreCount} nhân / {cpuEl.Long("logical_cpu")} luồng" : "";
        }

        double memPct = 0;
        MemoryText? memory = null;
        if (root.TryObject("memory", out var memEl))
        {
            memPct = memEl.Double("used_percent");
            memory = new MemoryText(
                $"{memPct:N1}%",
                $"{Format.Bytes(memEl.Long("used"))} / {Format.Bytes(memEl.Long("total"))}",
                $"Còn trống: {Format.Bytes(memEl.Long("available"))}, Đệm: {Format.Bytes(memEl.Long("cached"))}");
        }

        double health = root.Double("health_score");
        string healthMsg = root.Str("health_score_msg") switch
        {
            "Excellent" => "Rất tốt",
            "Good" => "Ổn định",
            "Fair" => "Trung bình",
            "Poor" => "Cần chú ý",
            var s when !string.IsNullOrWhiteSpace(s) => s,
            _ => health >= 80 ? "Rất tốt" : health >= 60 ? "Ổn định" : "Cần chú ý"
        };

        string? diskIo = root.TryObject("disk_io", out var ioEl)
            ? $"Đọc: {ioEl.Double("read_rate"):N1} MB/s, Ghi: {ioEl.Double("write_rate"):N1} MB/s"
            : null;

        var disks = root.ArrayOf("disks").Select(d =>
        {
            double pct = d.Double("used_percent");
            return new DiskStatusItem
            {
                Mount = d.Str("device") is { Length: > 0 } dev ? dev : d.Str("mount"),
                FsType = d.Str("fstype"),
                ExternalVisibility = d.IsTrue("external") ? Visibility.Visible : Visibility.Collapsed,
                UsedPercent = Math.Clamp(pct, 0, 100),
                PercentText = $"{pct:N1}%",
                UsageText = $"{Format.Bytes(d.Long("used"))} / {Format.Bytes(d.Long("total"))} đã dùng",
                BarBrush = Palette.Used,
                WarningText = pct > 90 ? "Sắp đầy" : ""
            };
        }).ToList();

        var network = root.ArrayOf("network").Select(n =>
        {
            var ip = n.Str("ip");
            return new NetStatusItem
            {
                Name = n.Str("name"),
                Ip = string.IsNullOrWhiteSpace(ip) ? "Chưa có IP" : $"IP: {ip}",
                RxText = $"↓ {n.Double("rx_rate_mbs"):N2} MB/s",
                TxText = $"↑ {n.Double("tx_rate_mbs"):N2} MB/s"
            };
        }).ToList();

        var processes = root.ArrayOf("top_processes").Take(10).Select(p =>
        {
            long pPid = p.Long("pid");
            double pCpu = p.Double("cpu");
            long pMem = p.Long("memory_bytes");
            return new ProcessRow
            {
                PidNumber = pPid,
                Pid = pPid.ToString(),
                Name = p.Str("name"),
                Cpu = pCpu,
                CpuClamped = Math.Clamp(pCpu, 0, 100),
                CpuText = $"{pCpu:N1}%",
                MemoryBytes = pMem,
                MemText = Format.Bytes(pMem)
            };
        }).ToList();

        return new StatusSnapshot
        {
            HostText = string.IsNullOrWhiteSpace(model) ? host : $"{host}, {model}",
            HardwareText = hardwareParts.Count > 0 ? string.Join(", ", hardwareParts) : root.Str("platform"),
            UptimeText = string.Join(", ", uptimeParts),
            Cpu = cpu,
            CpuWarning = cpu >= 90 ? "Cao" : "",
            CpuCoresText = cores,
            MemoryPercent = memPct,
            RamWarning = memPct >= 90 ? "Cao" : "",
            Memory = memory,
            Health = health,
            HealthMessage = healthMsg,
            HealthBrush = health >= 80 ? Palette.Action : health >= 60 ? Palette.Amber800 : Palette.Danger,
            HealthBackground = health >= 80 ? Palette.Selected : health >= 60 ? Palette.Amber50 : Palette.Canvas,
            DiskIoText = diskIo,
            Disks = disks,
            Network = network,
            TopProcesses = processes
        };
    }
}
