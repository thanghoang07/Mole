namespace DonDia;

public enum ActionKind { Safe, Danger }

public sealed record PageAction(string Label, RelayCommand Command, ActionKind Kind = ActionKind.Safe);
