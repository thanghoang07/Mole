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

    protected virtual void OnGateChanged() => RefreshCommands();

    protected void ReportIfActive(string message, StatusKind kind)
    {
        if (IsActive) Host.Report(message, kind);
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
