using System.Linq;

namespace Plantoir.Tests;

/// <summary>
/// #899 u7-6b-1 (the mac, 2026-12-13): <c>shared-rules.json</c> →
/// <c>undo.replaceContentsSectionShapeCases</c>, a <c>replaceContents</c> at a
/// section's own folder naming its <c>outside</c> files. Replayed since #949
/// S5b: each row's op reads as a replaceContents exactly when the row says.
/// </summary>
public sealed class UndoReplaceContentsSectionShapeTests
{
    [Fact]
    public void EverySectionShapeCaseIsReplayed()
    {
        var cases = ContractLoader.LoadJson("shared-rules.json")["undo"]!["replaceContentsSectionShapeCases"]!.AsArray();
        Assert.True(cases.Count >= 5);
        foreach (var row in cases)
        {
            var op = Plantoir.Core.Undo.UndoFormat.ReadOp(System.Text.Json.JsonDocument.Parse(row!["op"]!.ToJsonString()).RootElement);
            bool readable = op.Readable && op.Kind == Plantoir.Core.Undo.UndoOp.ReplaceContents;
            Assert.True(row["readable"]!.GetValue<bool>() == readable, row["name"]!.ToString());
        }
    }
}
