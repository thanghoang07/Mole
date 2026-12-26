using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;

namespace DonDia;

/// <summary>
/// Shared bottom action bar: reflects the active page's primary/secondary actions and hint,
/// swaps to Cancel while a cancellable task runs, and locks newly appearing Danger or Cancel
/// buttons for 600 ms so a double-click or double-Enter cannot trigger them by accident.
/// </summary>
public sealed class ActionBarViewModel : ObservableObject
{
    private enum MainSlot { None, Safe, Danger, Cancel }

    private static readonly TimeSpan LockDuration = TimeSpan.FromMilliseconds(600);

    private readonly TaskGate gate;
    private readonly Func<TimeSpan, Task> delay;

    private PageViewModel? page;
    private PageViewModel? busyOwner;
    private bool wasBusy;
    private PageAction? safeAction;
    private PageAction? dangerAction;
    private bool showCancel;
    private string cancelLabel = "Hủy";
    private IReadOnlyList<PageAction> secondary = Array.Empty<PageAction>();
    private string? hint;

    private MainSlot currentSlot = MainSlot.None;
    private RelayCommand? primaryCommand;
    private int lockVersion;
    private bool locked;
    private bool cancelRequested;

    public ActionBarViewModel(TaskGate gate, Func<TimeSpan, Task>? delay = null)
    {
        this.gate = gate;
        this.delay = delay ?? Task.Delay;

        RunSafe = new RelayCommand(
            () => safeAction?.Command.Execute(null),
            () => safeAction != null && safeAction.Command.CanExecute(null));
        RunDanger = new RelayCommand(
            () => dangerAction?.Command.Execute(null),
            () => dangerAction != null && !locked && dangerAction.Command.CanExecute(null));
        Cancel = new RelayCommand(
            CancelRunning,
            () => showCancel && !locked && !cancelRequested && !gate.Stopped);

        gate.PropertyChanged += OnGateChanged;
        Sync(pageChanged: false);
    }

    public PageViewModel? Page
    {
        get => page;
        set
        {
            if (ReferenceEquals(page, value)) return;
            if (page != null) page.PropertyChanged -= OnPageChanged;
            page = value;
            if (page != null) page.PropertyChanged += OnPageChanged;
            Raise();
            Sync(pageChanged: true);
        }
    }

    public PageAction? SafeAction => safeAction;
    public PageAction? DangerAction => dangerAction;
    public bool ShowCancel => showCancel;
    public string CancelLabel => cancelLabel;
    public IReadOnlyList<PageAction> Secondary => secondary;
    public string? Hint => hint;

    public RelayCommand RunSafe { get; }
    public RelayCommand RunDanger { get; }
    public RelayCommand Cancel { get; }

    private void OnGateChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (null or "" or nameof(TaskGate.IsBusy) or nameof(TaskGate.Cancellable)))
            return;
        Sync(pageChanged: false);
    }

    private void OnPageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (null or "" or nameof(PageViewModel.PrimaryAction)
            or nameof(PageViewModel.SecondaryActions) or nameof(PageViewModel.ActionHint)))
            return;
        Sync(pageChanged: false);
    }

    private void OnPrimaryCanExecuteChanged(object? sender, EventArgs e)
    {
        RunSafe.Refresh();
        RunDanger.Refresh();
    }

    private void CancelRunning()
    {
        if (!gate.Cancel()) return;
        cancelRequested = true;
        Cancel.Refresh();
    }

    private void Sync(bool pageChanged)
    {
        var previousSlot = currentSlot;
        if (gate.IsBusy)
        {
            if (!wasBusy)
            {
                wasBusy = true;
                busyOwner = page;
            }
        }
        else
        {
            wasBusy = false;
            busyOwner = null;
        }

        var nextShowCancel = gate.IsBusy && gate.Cancellable;
        var nextCancelLabel = busyOwner == null || ReferenceEquals(busyOwner, page)
            ? "Hủy"
            : "Hủy tác vụ ở trang khác";
        var primary = gate.IsBusy ? null : page?.PrimaryAction;
        var nextSafe = primary is { Kind: ActionKind.Safe } ? primary : null;
        var nextDanger = primary is { Kind: ActionKind.Danger } ? primary : null;
        var nextSecondary = page?.SecondaryActions ?? Array.Empty<PageAction>();
        var nextHint = page?.ActionHint;

        var nextSlot = gate.IsBusy
            ? (gate.Cancellable ? MainSlot.Cancel : MainSlot.None)
            : primary?.Kind switch
            {
                ActionKind.Safe => MainSlot.Safe,
                ActionKind.Danger => MainSlot.Danger,
                _ => MainSlot.None
            };

        if (!gate.IsBusy) cancelRequested = false;

        var nextPrimaryCommand = nextSafe?.Command ?? nextDanger?.Command;
        if (!ReferenceEquals(primaryCommand, nextPrimaryCommand))
        {
            if (primaryCommand != null) primaryCommand.CanExecuteChanged -= OnPrimaryCanExecuteChanged;
            primaryCommand = nextPrimaryCommand;
            if (primaryCommand != null) primaryCommand.CanExecuteChanged += OnPrimaryCanExecuteChanged;
        }

        currentSlot = nextSlot;

        bool shouldLock = (nextSlot == MainSlot.Cancel && previousSlot != MainSlot.Cancel)
            || (nextSlot == MainSlot.Danger && (pageChanged || previousSlot != MainSlot.Danger));

        int startedVersion = 0;
        if (shouldLock)
        {
            startedVersion = ++lockVersion;
            locked = true;
        }
        else if (nextSlot is MainSlot.Safe or MainSlot.None)
        {
            lockVersion++;
            locked = false;
        }

        // Update visibility-driving properties before refreshing commands so a focused
        // button hides while still enabled and transfers focus cleanly to the page host.
        Set(ref safeAction, nextSafe, nameof(SafeAction));
        Set(ref dangerAction, nextDanger, nameof(DangerAction));
        Set(ref showCancel, nextShowCancel, nameof(ShowCancel));
        Set(ref cancelLabel, nextCancelLabel, nameof(CancelLabel));
        if (!secondary.SequenceEqual(nextSecondary))
        {
            secondary = nextSecondary;
            Raise(nameof(Secondary));
        }
        Set(ref hint, nextHint, nameof(Hint));

        RefreshMainCommands();

        if (shouldLock) _ = UnlockAfterDelayAsync(startedVersion);
    }

    private async Task UnlockAfterDelayAsync(int version)
    {
        try
        {
            await delay(LockDuration);
        }
        catch
        {
            return;
        }
        if (version != lockVersion) return;
        locked = false;
        RefreshMainCommands();
    }

    private void RefreshMainCommands()
    {
        RunSafe.Refresh();
        RunDanger.Refresh();
        Cancel.Refresh();
    }
}
