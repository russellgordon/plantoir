using System.Linq;

namespace Plantoir.Tests;

/// <summary>
/// #899 u7-12 (the mac, 2026-12-16): <c>shared-rules.json</c> →
/// <c>undo.holdCases</c>, an Undo or Redo taking the work lease its step names:
/// Windows takes no lease for an Undo
/// until its copy, so every row is held by name
/// in <see cref="NamedGapLedger"/>; this test keeps the held names in step
/// with the contract.
/// </summary>
public sealed class UndoHoldCasesTests
{
    [Fact]
    public void EveryHoldCaseIsHeldByName()
    {
        var cases = ContractLoader.LoadJson("shared-rules.json")["undo"]!["holdCases"]!.AsArray();
        Assert.True(cases.Count >= 16);
        NamedGapLedger.StillNamed(
            NamedGapLedger.UndoHoldCases,
            cases.Select(c => c!["name"]!.ToString()));
    }
}
