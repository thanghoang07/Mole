using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace DonDia.Tests;

public class ActionBarTests
{
    private sealed class FakePage : PageViewModel
    {
        private PageAction? primary;
        private IReadOnlyList<PageAction> secondary = Array.Empty<PageAction>();
        private string? hint;

        public FakePage(IAppHost host) : base(host) { }

        public override PageAction? PrimaryAction => primary;
        public override IReadOnlyList<PageAction> SecondaryActions => secondary;
        public override string? ActionHint => hint;

        public void SetActions(
            PageAction? primaryAction,
            IReadOnlyList<PageAction>? secondaryActions = null,
            string? actionHint = null)
        {
            primary = primaryAction;
            secondary = secondaryActions ?? Array.Empty<PageAction>();
            hint = actionHint;
            ActionsChanged();
        }
    }

    private sealed class DelayQueue
    {
        public List<(TimeSpan Duration, TaskCompletionSource Done)> Pending { get; } = new();

        public Task Wait(TimeSpan duration)
        {
            var tcs = new TaskCompletionSource();
            Pending.Add((duration, tcs));
            return tcs.Task;
        }
    }

    [Fact]
    public void DangerStaysLockedUntilTheDelayEnds()
    {
        var host = new FakeHost();
        var delays = new DelayQueue();
        var bar = new ActionBarViewModel(host.Gate, delays.Wait);
        var page = new FakePage(host);
        bool ran = false;

        var safe = new PageAction("Quét", new RelayCommand(() => { }));
        var danger = new PageAction("Dọn 2,10 GB…", new RelayCommand(() => ran = true), ActionKind.Danger);

        page.SetActions(safe);
        bar.Page = page;
        Assert.Equal(safe, bar.SafeAction);
        Assert.Null(bar.DangerAction);
        Assert.True(bar.RunSafe.CanExecute(null));
        Assert.Empty(delays.Pending);

        page.SetActions(danger);
        Assert.Null(bar.SafeAction);
        Assert.Equal(danger, bar.DangerAction);
        Assert.False(bar.RunDanger.CanExecute(null));
        Assert.Equal(TimeSpan.FromMilliseconds(600), Assert.Single(delays.Pending).Duration);

        bar.RunDanger.Execute(null);
        Assert.False(ran);

        delays.Pending[0].Done.SetResult();
        Assert.True(bar.RunDanger.CanExecute(null));

        bar.RunDanger.Execute(null);
        Assert.True(ran);
    }

    [Fact]
    public void CancelIsLockedTheSameWay()
    {
        var host = new FakeHost();
        var delays = new DelayQueue();
        var bar = new ActionBarViewModel(host.Gate, delays.Wait);

        Assert.False(bar.ShowCancel);
        Assert.False(bar.Cancel.CanExecute(null));

        host.Gate.TryEnter(cancellable: true, lockNavigation: true);
        Assert.True(bar.ShowCancel);
        Assert.False(bar.Cancel.CanExecute(null));
        Assert.Equal(TimeSpan.FromMilliseconds(600), Assert.Single(delays.Pending).Duration);

        delays.Pending[0].Done.SetResult();
        Assert.True(bar.Cancel.CanExecute(null));
    }

    [Fact]
    public void ANewDangerLabelDoesNotLockAgain()
    {
        var host = new FakeHost();
        var delays = new DelayQueue();
        var bar = new ActionBarViewModel(host.Gate, delays.Wait);
        var page = new FakePage(host);
        var cmd = new RelayCommand(() => { });

        bar.Page = page;
        page.SetActions(new PageAction("Dọn 2,10 GB…", cmd, ActionKind.Danger));
        Assert.Single(delays.Pending);
        Assert.False(bar.RunDanger.CanExecute(null));

        delays.Pending[0].Done.SetResult();
        Assert.True(bar.RunDanger.CanExecute(null));

        page.SetActions(new PageAction("Dọn 1,20 GB…", cmd, ActionKind.Danger));
        Assert.Equal("Dọn 1,20 GB…", bar.DangerAction?.Label);
        Assert.Single(delays.Pending);
        Assert.True(bar.RunDanger.CanExecute(null));
    }

    [Fact]
    public void AnOldDelayDoesNotUnlockANewDangerAction()
    {
        var host = new FakeHost();
        var delays = new DelayQueue();
        var bar = new ActionBarViewModel(host.Gate, delays.Wait);
        var page = new FakePage(host);
        var safe = new PageAction("Quét", new RelayCommand(() => { }));
        var danger = new PageAction("Dọn 2,10 GB…", new RelayCommand(() => { }), ActionKind.Danger);

        bar.Page = page;
        page.SetActions(danger);
        page.SetActions(safe);
        page.SetActions(danger);

        Assert.Equal(2, delays.Pending.Count);
        Assert.False(bar.RunDanger.CanExecute(null));

        delays.Pending[0].Done.SetResult();
        Assert.False(bar.RunDanger.CanExecute(null));

        delays.Pending[1].Done.SetResult();
        Assert.True(bar.RunDanger.CanExecute(null));
    }

    [Fact]
    public void BusyHidesPageActions()
    {
        var host = new FakeHost();
        var delays = new DelayQueue();
        var bar = new ActionBarViewModel(host.Gate, delays.Wait);
        var page = new FakePage(host);

        page.SetActions(new PageAction("Quét", new RelayCommand(() => { })));
        bar.Page = page;
        Assert.NotNull(bar.SafeAction);

        host.Gate.TryEnter(cancellable: true, lockNavigation: true);
        Assert.Null(bar.SafeAction);
        Assert.Null(bar.DangerAction);
        Assert.True(bar.ShowCancel);

        host.Gate.Exit();
        page.SetActions(new PageAction("Dọn…", new RelayCommand(() => { }), ActionKind.Danger));
        Assert.NotNull(bar.DangerAction);

        host.Gate.TryEnter(cancellable: false, lockNavigation: true);
        Assert.Null(bar.SafeAction);
        Assert.Null(bar.DangerAction);
        Assert.False(bar.ShowCancel);
    }

    [Fact]
    public void SwitchingPagesUsesTheNewPagesActions()
    {
        var host = new FakeHost();
        var delays = new DelayQueue();
        var bar = new ActionBarViewModel(host.Gate, delays.Wait);
        var first = new FakePage(host);
        var second = new FakePage(host);

        first.SetActions(new PageAction("Trang 1", new RelayCommand(() => { })), actionHint: "Gợi ý 1");
        second.SetActions(new PageAction("Trang 2", new RelayCommand(() => { })), actionHint: "Gợi ý 2");

        bar.Page = first;
        Assert.Equal("Trang 1", bar.SafeAction?.Label);
        Assert.Equal("Gợi ý 1", bar.Hint);

        bar.Page = second;
        Assert.Equal("Trang 2", bar.SafeAction?.Label);
        Assert.Equal("Gợi ý 2", bar.Hint);

        first.SetActions(new PageAction("Đỏ cũ", new RelayCommand(() => { }), ActionKind.Danger), actionHint: "Gợi ý cũ");
        Assert.Equal("Trang 2", bar.SafeAction?.Label);
        Assert.Null(bar.DangerAction);
        Assert.Equal("Gợi ý 2", bar.Hint);
        Assert.Empty(delays.Pending);
    }

    [Fact]
    public void CancelNamesATaskFromAnotherPage()
    {
        var host = new FakeHost();
        var delays = new DelayQueue();
        var bar = new ActionBarViewModel(host.Gate, delays.Wait);
        var first = new FakePage(host);
        var second = new FakePage(host);

        bar.Page = first;
        host.Gate.TryEnter(cancellable: true, lockNavigation: false);
        Assert.Equal("Hủy", bar.CancelLabel);

        bar.Page = second;
        Assert.Equal("Hủy tác vụ ở trang khác", bar.CancelLabel);

        bar.Page = first;
        Assert.Equal("Hủy", bar.CancelLabel);

        host.Gate.Exit();
        bar.Page = second;
        host.Gate.TryEnter(cancellable: true, lockNavigation: false);
        Assert.Equal("Hủy", bar.CancelLabel);
    }

    [Fact]
    public void LogPageOffersItsToolActions()
    {
        var host = new FakeHost();
        var cliTool = MainWindow.Tools.Single(t => t.Command == ToolCommand.About);
        var cli = new LogPageViewModel(host, cliTool);

        Assert.NotNull(cli.PrimaryAction);
        Assert.Equal("Phiên bản và trợ giúp", cli.PrimaryAction!.Label);
        Assert.Equal(ActionKind.Safe, cli.PrimaryAction.Kind);
        Assert.Equal(2, cli.SecondaryActions.Count);
        Assert.Equal("Cập nhật CLI cài riêng…", cli.SecondaryActions[0].Label);
        Assert.Equal(ActionKind.Safe, cli.SecondaryActions[0].Kind);
        Assert.Equal("Gỡ CLI cài riêng…", cli.SecondaryActions[1].Label);
        Assert.Equal(ActionKind.Danger, cli.SecondaryActions[1].Kind);

        host.ConfirmAnswer = false;
        cli.SecondaryActions[0].Command.Execute(null);
        Assert.Empty(host.Logged);

        host.ConfirmAnswer = true;
        cli.SecondaryActions[0].Command.Execute(null);
        Assert.Equal(new[] { ToolCommand.Update }, host.Logged);

        var historyHost = new FakeHost();
        var historyTool = MainWindow.Tools.Single(t => t.Command == ToolCommand.History);
        var history = new LogPageViewModel(historyHost, historyTool);

        Assert.NotNull(history.PrimaryAction);
        Assert.Equal("Đọc lịch sử", history.PrimaryAction!.Label);
        Assert.Equal(ActionKind.Safe, history.PrimaryAction.Kind);
        Assert.Empty(history.SecondaryActions);

        history.PrimaryAction.Command.Execute(null);
        Assert.Equal(new[] { ToolCommand.History }, historyHost.Logged);
    }
}
