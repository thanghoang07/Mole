using System;
using System.Diagnostics;

namespace DonDia;

/// <summary>
/// The one foreground task the app allows at a time (log runner, inline preview/apply,
/// optimize apply). Background scans use <see cref="ScanSlot"/> instead and never enter here.
/// </summary>
public sealed class TaskGate : ObservableObject
{
    private Process? active;

    public bool IsBusy { get; private set; }
    public bool LocksNavigation { get; private set; }
    public bool Cancellable { get; private set; }
    public bool Stopped { get; private set; }

    public bool TryEnter(bool cancellable, bool lockNavigation)
    {
        if (IsBusy) return false;
        IsBusy = true;
        Stopped = false;
        Cancellable = cancellable;
        LocksNavigation = lockNavigation;
        RaiseAll();
        return true;
    }

    public void Attach(Process process) => active = process;

    public void Exit()
    {
        active = null;
        IsBusy = false;
        Cancellable = false;
        LocksNavigation = false;
        RaiseAll();
    }

    /// <summary>Kills the running process tree; false when nothing was running.</summary>
    public bool Cancel()
    {
        if (active is not { HasExited: false }) return false;
        Stopped = true;
        try { active.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
        return true;
    }

    private void RaiseAll()
    {
        Raise(nameof(IsBusy));
        Raise(nameof(LocksNavigation));
        Raise(nameof(Cancellable));
        Raise(nameof(Stopped));
    }
}
