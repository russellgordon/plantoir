using System.Linq;

namespace Plantoir.Tests;

/// <summary>
/// #899 u7-18 (the mac, 2026-12-16): <c>shared-rules.json</c> →
/// <c>undo.reachCases</c>, where a step's working folder is looked for: its
/// own path first, then the one recent folder carrying its id. Windows looks
/// only at the step's own path until its copy, so every row is held by name
/// in <see cref="NamedGapLedger"/>; this test keeps the held names in step
/// with the contract.
/// </summary>
public sealed class UndoReachCasesTests
{
    [Fact]
    public void EveryReachCaseIsHeldByName()
    {
        var cases = ContractLoader.LoadJson("shared-rules.json")["undo"]!["reachCases"]!.AsArray();
        Assert.True(cases.Count >= 8);
        NamedGapLedger.StillNamed(
            NamedGapLedger.UndoReachCases,
            cases.Select(c => c!["name"]!.ToString()));
    }
}
