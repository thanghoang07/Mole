using System;
using System.IO;

namespace DonDia.Tests;

/// <summary>Reads checkout files (tools.ps1, bin/*.ps1) that the GUI's contracts depend on.</summary>
internal static class RepoFiles
{
    public static string Root
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "mole.ps1"))) dir = dir.Parent;
            return dir?.FullName ?? throw new InvalidOperationException("mole.ps1 not found above the test output folder.");
        }
    }

    public static string Read(params string[] relative) => File.ReadAllText(Path.Combine(Root, Path.Combine(relative)));
}
