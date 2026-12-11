using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace DonDia.Tests;

/// <summary>
/// The GUI talks to the CLI through task names and console phrases, not a typed API.
/// These tests fail after an upstream merge that silently breaks either side.
/// </summary>
public class ContractTests
{
    [Fact]
    public void ToolCommandMatchesBridgeValidateSet()
    {
        var script = RepoFiles.Read("desktop", "tools.ps1");
        var set = Regex.Match(script, @"\[ValidateSet\((?<names>[^)]*)\)\]", RegexOptions.Singleline).Groups["names"].Value;
        var names = Regex.Matches(set, "'([^']+)'").Select(m => m.Groups[1].Value).OrderBy(s => s).ToArray();

        Assert.NotEmpty(names);
        Assert.Equal(names, ToolCommand.All.OrderBy(s => s).ToArray());
    }

    [Fact]
    public void EveryBridgeTaskHasAHandler()
    {
        var script = RepoFiles.Read("desktop", "tools.ps1");
        // Once in ValidateSet, at least once more in the switch.
        foreach (var task in ToolCommand.All)
            Assert.True(Regex.Matches(script, $"'{Regex.Escape(task)}'").Count >= 2, task);
    }

    [Theory]
    [InlineData("clean.ps1", CliOutcome.DryRunComplete)]
    [InlineData("clean.ps1", CliOutcome.CleanupComplete)]
    [InlineData("clean.ps1", CliOutcome.CleanupError)]
    [InlineData("clean.ps1", CliOutcome.PotentialSpace)]
    [InlineData("clean.ps1", CliOutcome.Removed)]
    [InlineData("clean.ps1", "| Items: ")]
    [InlineData("optimize.ps1", CliOutcome.DryRunComplete)]
    [InlineData("optimize.ps1", "Requires administrator privileges")]
    [InlineData("optimize.ps1", "Would flush DNS cache")]
    public void CliStillPrintsPhrasesTheGuiReads(string script, string phrase)
    {
        Assert.Contains(phrase, RepoFiles.Read("bin", script));
    }

    [Fact]
    public void BridgePrintsTheMarkersTheGuiParses()
    {
        var script = RepoFiles.Read("desktop", "tools.ps1");
        Assert.Contains($"'{MoleProcess.JsonMarker}'", script);
        Assert.Contains($"'{MoleProcess.StatusMarker}'", script);
        Assert.Contains($"'{MoleProcess.PathsMarker}'", script);
    }
}
