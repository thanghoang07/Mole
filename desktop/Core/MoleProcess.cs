using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace DonDia;

/// <summary>
/// One place that knows how the GUI starts the Mole CLI bridge (desktop/tools.ps1)
/// and the native Go tools, and how their output protocol is framed.
/// </summary>
internal static partial class MoleProcess
{
    public const string JsonMarker = "===JSON===";
    public const string StatusMarker = "===STATUS===";
    public const string PathsMarker = "===PATHS===";

    private static string? cachedRoot;

    [GeneratedRegex(@"\x1b\[[0-?]*[ -/]*[@-~]")]
    private static partial Regex AnsiEscape();

    public static string StripAnsi(string line) => AnsiEscape().Replace(line, "");

    /// <summary>The checkout folder that holds mole.ps1, found by walking up from the app folder.</summary>
    public static string Root
    {
        get
        {
            if (cachedRoot != null) return cachedRoot;
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "mole.ps1"))) dir = dir.Parent;
            // Not cached on failure: the user may fix the layout without restarting.
            return cachedRoot = dir?.FullName ?? throw new IOException("Không tìm thấy thư mục mã nguồn (mole.ps1).");
        }
    }

    /// <summary>Path of bin\{name} when the native tool has been built, otherwise null.</summary>
    public static string? FindNativeTool(string name)
    {
        var path = Path.Combine(Root, "bin", name);
        return File.Exists(path) ? path : null;
    }

    private static ProcessStartInfo BaseInfo(string fileName) => new()
    {
        FileName = fileName,
        WorkingDirectory = Root,
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        StandardOutputEncoding = Encoding.UTF8,
        StandardErrorEncoding = Encoding.UTF8
    };

    /// <summary>Windows PowerShell 5.1 running desktop/tools.ps1 with the given task and optional target.</summary>
    public static ProcessStartInfo Bridge(string task, string? target = null, bool sta = true)
    {
        var start = BaseInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"));
        start.ArgumentList.Add("-NoProfile");
        if (sta) start.ArgumentList.Add("-STA");
        start.ArgumentList.Add("-NonInteractive");
        start.ArgumentList.Add("-File");
        start.ArgumentList.Add(Path.Combine(Root, "desktop", "tools.ps1"));
        start.ArgumentList.Add(task);
        if (target != null) start.ArgumentList.Add(target);
        return start;
    }

    public static ProcessStartInfo Native(string exePath, params string[] args)
    {
        var start = BaseInfo(exePath);
        foreach (var arg in args) start.ArgumentList.Add(arg);
        return start;
    }

    public static Process Start(ProcessStartInfo start, string failureMessage = "Không thể mở PowerShell.") =>
        Process.Start(start) ?? throw new IOException(failureMessage);

    /// <summary>
    /// Reads stdout line by line until it ends or <paramref name="keepReading"/> turns false,
    /// drains stderr concurrently so a chatty tool never blocks on a full pipe, and returns stderr.
    /// The caller reads ExitCode afterwards, once it knows the run is still current.
    /// </summary>
    public static async Task<string> PumpAsync(Process process, Action<string> onLine, Func<bool>? keepReading = null)
    {
        var stderr = process.StandardError.ReadToEndAsync();
        string? line;
        while ((keepReading?.Invoke() ?? true) && (line = await process.StandardOutput.ReadLineAsync()) != null)
            onLine(line);
        await process.WaitForExitAsync();
        return await stderr;
    }

    /// <summary>Kills the whole tree and disposes; never throws.</summary>
    public static void KillQuietly(Process? process)
    {
        if (process == null) return;
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
        try { process.Dispose(); } catch { }
    }
}

/// <summary>
/// A cancellable background scan: each Begin() supersedes the previous run, so a late
/// result from an older run is recognised by its id and dropped.
/// </summary>
internal sealed class ScanSlot
{
    private int runId;
    private Process? process;

    public bool IsCurrent(int id) => id == Volatile.Read(ref runId);

    /// <summary>Cancels the running scan (if any) and returns the id of a new run.</summary>
    public int Begin()
    {
        Stop();
        return Interlocked.Increment(ref runId);
    }

    /// <summary>Records the started process; returns false (and kills it) when the run was superseded meanwhile.</summary>
    public bool Attach(int id, Process started)
    {
        if (!IsCurrent(id))
        {
            MoleProcess.KillQuietly(started);
            return false;
        }
        process = started;
        return true;
    }

    /// <summary>Releases the process of a finished current run.</summary>
    public void Complete(int id)
    {
        if (!IsCurrent(id)) return;
        var finished = process;
        process = null;
        try { finished?.Dispose(); } catch { }
    }

    public void Stop()
    {
        Interlocked.Increment(ref runId);
        var running = process;
        process = null;
        MoleProcess.KillQuietly(running);
    }
}
