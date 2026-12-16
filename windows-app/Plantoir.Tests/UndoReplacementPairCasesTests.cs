using System.Linq;

namespace Plantoir.Tests;

/// <summary>
/// #899 u7-7a (the mac, 2026-12-15): <c>shared-rules.json</c> →
/// <c>undo.replacementPairCases</c>, a <c>removeTree</c> then a
/// <c>createTree</c> at one path, read, judged and moved as one. Windows'
/// reader still reads two ops at one path as an unreadable step, so every row
/// is held by name in <see cref="NamedGapLedger"/> under <c>Reason899U4c</c>;
/// this test keeps the held names in step with the contract.
/// </summary>
public sealed class UndoReplacementPairCasesTests
{
    [Fact]
    public void EveryReplacementPairCaseIsHeldByName()
    {
        var cases = ContractLoader.LoadJson("shared-rules.json")["undo"]!["replacementPairCases"]!.AsArray();
        Assert.True(cases.Count >= 10);
        NamedGapLedger.StillNamed(
            NamedGapLedger.UndoReplacementPairCases,
            cases.Select(c => c!["name"]!.ToString()));
    }
}
