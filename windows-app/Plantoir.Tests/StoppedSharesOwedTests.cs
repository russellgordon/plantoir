using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Plantoir.Tests;

/// <summary>
/// #992 and #1087: the contract's rules for a share of unit plans that is
/// stopped, watched or still open. Every block is read by a test here since
/// #824; one the contract adds, or that a test stops reading, must be held by
/// name (<c>NamedGapLedger.StoppedShareRules</c>) or this fails.
/// </summary>
public sealed class StoppedSharesOwedTests
{
    /// <summary>The blocks of <c>unitPlanning.share</c> that #992 and #1087 wrote or changed.</summary>
    private static readonly string[] ShareBlocks =
    {
        "stopPutsBack", "interruptionCases", "barCases", "watchedAddresses", "lookAgain", "courseRowMark", "stillOpenSheet",
    };

    [Fact]
    public void EveryRuleOfAStoppedShareIsReadHereOrOwed()
    {
        JsonObject share = ContractLoader.LoadJson("shared-rules.json")["unitPlanning"]!["share"]!.AsObject();
        JsonObject arguments = ContractLoader.LoadJson("app-rules.json")["deployArguments"]!.AsObject();
        var named = ShareBlocks.Where(share.ContainsKey).ToList();
        if (arguments.ContainsKey("planPutBackCases")) named.Add("planPutBackCases");

        string tests = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Tests");
        var sources = Directory.EnumerateFiles(tests, "*.cs").Select(File.ReadAllText).ToList();
        var readHere = named.Where(block => sources.Any(source => Regex.IsMatch(source, $@"\[""{block}""\]"))).ToList();

        var owed = NamedGapLedger.GapsIn(NamedGapLedger.StoppedShareRules, named, readHere);
        Assert.Equal(named.OrderBy(block => block, StringComparer.Ordinal),
                     owed.Union(readHere).OrderBy(block => block, StringComparer.Ordinal));
        Assert.Equal(ShareBlocks.Length + 1, named.Count);
    }
}
