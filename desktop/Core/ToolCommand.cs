namespace DonDia;

/// <summary>
/// Task names accepted by desktop/tools.ps1 (its ValidateSet). Keep both lists in step:
/// ToolCommandTests checks every name here against the script.
/// </summary>
internal static class ToolCommand
{
    public const string Clean = "clean";
    public const string CleanApply = "clean-apply";
    public const string Protect = "protect";
    public const string Optimize = "optimize";
    public const string OptimizeApply = "optimize-apply";
    public const string Analyze = "analyze";
    public const string Status = "status";
    public const string History = "history";
    public const string About = "about";
    public const string UninstallList = "uninstall-list";
    public const string UninstallPreview = "uninstall-preview";
    public const string UninstallApply = "uninstall-apply";
    public const string PurgeList = "purge-list";
    public const string PurgePreview = "purge-preview";
    public const string PurgeApply = "purge-apply";
    public const string Paths = "paths";
    public const string Update = "update";
    public const string Remove = "remove";

    public static readonly string[] All =
    {
        Clean, CleanApply, Protect, Optimize, OptimizeApply, Analyze, Status, History, About,
        UninstallList, UninstallPreview, UninstallApply, PurgeList, PurgePreview, PurgeApply,
        Paths, Update, Remove
    };

    /// <summary>Read-only tasks the user may cancel; destructive ones run to completion.</summary>
    public static bool IsCancellable(string command) =>
        command is Clean or Optimize or Analyze or Status
            or UninstallList or PurgeList
            or UninstallPreview or PurgePreview
            or History or About;

    /// <summary>Step-2 task of a page's primary button: clean → clean-apply, about → remove.</summary>
    public static string ApplyFor(string page) => page == About ? Remove : page + "-apply";
}
