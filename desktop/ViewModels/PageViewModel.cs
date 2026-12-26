using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace DonDia;

public enum StatusKind { Default, Ready, Success, Busy, Error, Info }

/// <summary>What a page needs from the window. MainWindow implements it; tests fake it.</summary>
public interface IAppHost
{
    TaskGate Gate { get; }
    void Report(string message, StatusKind kind);
    bool Confirm(string message);
    string? PickFolder(string title);
    void OpenInExplorer(string path, bool selectItem);
    void DiskChanged();
    void ShowLog(string text);
    void ToggleLog();
    Task RunLoggedAsync(string command);
    Task RunApplyAsync(string pageCommand);
    void RelaunchAsAdmin();
}

/// <summary>Base for a page with its own view: activation, status reporting and command refresh.</summary>
public abstract class PageViewModel : ObservableObject
{
    private readonly List<RelayCommand> commands = new();

    protected PageViewModel(IAppHost host)
    {
        Host = host;
        host.Gate.PropertyChanged += (_, _) => OnGateChanged();
    }

    protected IAppHost Host { get; }
    protected TaskGate Gate => Host.Gate;
    public bool IsActive { get; private set; }

    /// <summary>Text the shared log shows when this page opens; null keeps the page hint.</summary>
    public virtual string? LogText => null;

    /// <summary>Clears any page-owned log when the user clears the shared log box.</summary>
    public virtual void ClearLog() { }

    public virtual PageAction? PrimaryAction => null;
    public virtual IReadOnlyList<PageAction> SecondaryActions => Array.Empty<PageAction>();
    public virtual string? ActionHint => null;

    protected void ActionsChanged()
    {
        Raise(nameof(PrimaryAction));
        Raise(nameof(SecondaryActions));
        Raise(nameof(ActionHint));
    }

    public void Activate()
    {
        IsActive = true;
        OnActivated();
    }

    public void Deactivate()
    {
        IsActive = false;
        OnDeactivated();
    }

    protected virtual void OnActivated() => Host.Report("Sẵn sàng.", StatusKind.Ready);
    protected virtual void OnDeactivated() { }

    /// <summary>Stops background work when the window closes or relaunches.</summary>
    public virtual void Shutdown() { }

    /// <summary>What F5 runs on this page, if anything.</summary>
    public virtual System.Windows.Input.ICommand? RefreshShortcut => null;

    /// <summary>What Esc stops on this page, besides a cancellable foreground task.</summary>
    public virtual System.Windows.Input.ICommand? CancelShortcut => null;

    protected virtual void OnGateChanged() => RefreshCommands();

    protected void ReportIfActive(string message, StatusKind kind)
    {
        if (IsActive) Host.Report(message, kind);
    }

    /// <summary>Passes a background scan's running time ("0:42") to show once a second, until running() is false.</summary>
    protected static async Task ShowElapsedAsync(System.Func<bool> running, System.Action<string> show)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            await Task.Delay(1000);
            if (!running()) return;
            show(watch.Elapsed.ToString(@"m\:ss"));
        }
    }

    protected RelayCommand Command(System.Action execute, System.Func<bool>? canExecute = null) =>
        Track(new RelayCommand(execute, canExecute));

    protected RelayCommand Command(System.Action<object?> execute, System.Func<object?, bool>? canExecute = null) =>
        Track(new RelayCommand(execute, canExecute));

    protected void RefreshCommands()
    {
        foreach (var command in commands) command.Refresh();
    }

    private RelayCommand Track(RelayCommand command)
    {
        commands.Add(command);
        return command;
    }
}
