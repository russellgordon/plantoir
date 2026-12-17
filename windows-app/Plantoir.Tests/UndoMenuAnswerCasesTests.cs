using System.Linq;

namespace Plantoir.Tests;

/// <summary>
/// #899 u7-13 (the mac, 2026-12-16): <c>shared-rules.json</c> →
/// <c>undo.menuAnswerCases</c> (what Edit ▸ Undo and Edit ▸ Redo show for the
/// front window) and <c>undo.menuTitleCases</c> (each step's title, by action
/// key). Windows has no Edit ▸ Undo until its copy, so every row is held by
/// name in <see cref="NamedGapLedger"/>; these tests keep the held names in
/// step with the contract.
/// </summary>
public sealed class UndoMenuAnswerCasesTests
{
    [Fact]
    public void EveryMenuAnswerCaseIsHeldByName()
    {
        var cases = ContractLoader.LoadJson("shared-rules.json")["undo"]!["menuAnswerCases"]!.AsArray();
        Assert.True(cases.Count >= 14);
        NamedGapLedger.StillNamed(
            NamedGapLedger.UndoMenuAnswerCases,
            cases.Select(c => c!["name"]!.ToString()));
    }

    [Fact]
    public void EveryMenuTitleCaseIsHeldByItsActionKey()
    {
        var cases = ContractLoader.LoadJson("shared-rules.json")["undo"]!["menuTitleCases"]!.AsArray();
        Assert.True(cases.Count >= 50);
        NamedGapLedger.StillNamed(
            NamedGapLedger.UndoMenuTitleCases,
            cases.Select(c => c!["section"] is null
                ? c!["action"]!.ToString()
                : c!["action"]!.ToString() + " section " + c!["section"]!.ToString()));
    }
}
