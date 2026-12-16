using System.Linq;

namespace Plantoir.Tests;

/// <summary>
/// #899 u7-6b-1 (the mac, 2026-12-13): <c>shared-rules.json</c> →
/// <c>undo.replaceContentsSectionShapeCases</c>, a <c>replaceContents</c> at a
/// section's own folder naming its <c>outside</c> files. Windows' reader
/// treats <c>replaceContents</c> as unknown until W9, so every row is held by
/// name in <see cref="NamedGapLedger"/> under <c>Reason899U5</c>; this test
/// keeps the held names in step with the contract.
/// </summary>
public sealed class UndoReplaceContentsSectionShapeTests
{
    [Fact]
    public void EverySectionShapeCaseIsHeldByName()
    {
        var cases = ContractLoader.LoadJson("shared-rules.json")["undo"]!["replaceContentsSectionShapeCases"]!.AsArray();
        Assert.True(cases.Count >= 5);
        NamedGapLedger.StillNamed(
            NamedGapLedger.UndoReplaceContentsSectionShapeCases,
            cases.Select(c => c!["name"]!.ToString()));
    }
}
