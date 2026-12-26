using System;
using System.Collections.Generic;

namespace DonDia;

/// <summary>Shared view model for log-only pages (Lịch sử, Quản lý CLI).</summary>
public sealed class LogPageViewModel : PageViewModel
{
    public LogPageViewModel(IAppHost host, Tool tool) : base(host)
    {
        PrimaryAction = new PageAction(
            tool.Action,
            Command(() => _ = Host.RunLoggedAsync(tool.Command), () => !Gate.IsBusy),
            ActionKind.Safe);

        var secondary = new List<PageAction>();
        if (tool.ExtraLabel != null && tool.ExtraCommand != null)
        {
            var extraCommand = tool.ExtraCommand;
            secondary.Add(new PageAction(
                tool.ExtraLabel,
                Command(() =>
                {
                    if (extraCommand != ToolCommand.Update || Host.Confirm("Cập nhật bản Mole CLI cài riêng trên máy?"))
                        _ = Host.RunLoggedAsync(extraCommand);
                }, () => !Gate.IsBusy),
                ActionKind.Safe));
        }
        if (tool.Apply != null)
        {
            secondary.Add(new PageAction(
                tool.Apply,
                Command(() => _ = Host.RunApplyAsync(tool.Command), () => !Gate.IsBusy),
                ActionKind.Danger));
        }
        SecondaryActions = secondary.Count == 0 ? Array.Empty<PageAction>() : secondary;
    }

    public override PageAction? PrimaryAction { get; }
    public override IReadOnlyList<PageAction> SecondaryActions { get; }
}
