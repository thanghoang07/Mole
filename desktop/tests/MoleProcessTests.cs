using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Xunit;

namespace DonDia.Tests;

public class MoleProcessTests
{
    private static Process StartCmd(string script)
    {
        var psi = new ProcessStartInfo("cmd.exe") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        psi.ArgumentList.Add("/c");
        psi.ArgumentList.Add(script);
        return Process.Start(psi)!;
    }

    [Fact]
    public void StripsAnsiEscapes() => Assert.Equal("green", MoleProcess.StripAnsi("\x1b[32mgreen\x1b[0m"));

    [Fact] // a real `mo clean --dry-run` line: nothing but the text is left
    public void StripsCleanDryRunColours() => Assert.Equal(
        "  ○ T3 Code cache (5 items, 544KB dry)",
        MoleProcess.StripAnsi("  \x1b[0;33m○ \x1b[0mT3 Code cache \x1b[0;33m(5 items, 544KB dry)\x1b[0m"));

    [Fact]
    public async Task PumpReadsStdoutAndReturnsStderr()
    {
        using var p = StartCmd("echo out& echo boom 1>&2");
        var lines = new List<string>();
        var errors = await MoleProcess.PumpAsync(p, lines.Add);
        Assert.Contains("out", lines);
        Assert.Equal("boom", errors.Trim());
        Assert.Equal(0, p.ExitCode);
    }

    [Fact]
    public async Task NewRunSupersedesOldAndStopEndsThePump()
    {
        var slot = new ScanSlot();
        int old = slot.Begin();
        int current = slot.Begin();
        Assert.False(slot.IsCurrent(old));

        Assert.False(slot.Attach(old, StartCmd("ping -n 30 127.0.0.1 >nul"))); // killed, not kept

        var p = StartCmd("echo hi& ping -n 30 127.0.0.1 >nul");
        Assert.True(slot.Attach(current, p));
        var pump = MoleProcess.PumpAsync(p, _ => { }, () => slot.IsCurrent(current));
        await Task.Delay(300);
        slot.Stop();

        Assert.Same(pump, await Task.WhenAny(pump, Task.Delay(10_000)));
        Assert.False(slot.IsCurrent(current));
    }
}
