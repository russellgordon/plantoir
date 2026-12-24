using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// The op kinds <c>moveApart</c> and <c>setAside</c> (#949 S7a; the mac's
/// U3b for #899; <c>opKinds.moveApart</c>, <c>opKinds.setAside</c>), over
/// steps written by hand (S7b makes the rollover's real step). Each is
/// judged as a move; an Undo or a Redo that finds one changed since leaves
/// it where it is, names it in <c>LeftApart</c> and goes on with the rest.
/// A step's <c>moveApart</c> ops move as a group (any one changed since: all
/// are left apart); a <c>setAside</c> stands apart on its own, never one of
/// that group. The contract's own rows are replayed by
/// <c>UndoCheckContractTests</c> and <c>UndoStackContractTests</c>.
/// </summary>
public sealed class UndoMoveApartTests
{
    // MARK: - Functions

    private static string NetlifyAway => UndoKindsForTheCases.MarkerTo;

    private static string? Text(UndoScribe scribe, string path) => UndoKindsForTheCases.Text(scribe.Page("A", path));

    private static UndoOutcome MakeTheRollover(UndoScribe scribe, bool twoHosts, bool leftover, UndoSeams? seams = null, long? pid = null)
    {
        JsonArray ops = UndoKindsForTheCases.RolloverOps(scribe, twoHosts, leftover);
        return scribe.Door(seams, pid).Perform(scribe.OpsDraft("A", ops, []));
    }

    private static UndoScribe AScribe()
    {
        var scribe = new UndoScribe();
        scribe.WriteFixture("A");
        return scribe;
    }

    /// <summary>Both kinds are read, and written back, byte for byte as the contract spells them; neither reads as a move.</summary>
    [Theory]
    [InlineData("moveApart")]
    [InlineData("setAside")]
    public void EachKindRoundTripsUnderItsOwnName(string kind)
    {
        JsonObject written = UndoKindsForTheCases.MoveOfKind(kind, UndoKindsForTheCases.MarkerFrom, NetlifyAway, Encoding.UTF8.GetBytes(UndoKindsForTheCases.OldMarker));
        UndoOp op = UndoFormat.ReadOp(System.Text.Json.JsonDocument.Parse(written.ToJsonString()).RootElement);
        Assert.True(op.Readable, kind + " is not readable");
        Assert.Equal(kind, op.Kind);
        Assert.True(op.StandsApart, kind + " does not stand apart");
        Assert.True(op.IsWhole, kind + " is not judged as a whole, as a move is");
        Assert.True(UndoKindsForTheCases.MarkerFrom == op.From && NetlifyAway == op.To);
        Assert.Contains(kind, UndoOp.KindsThisVersionKnows);
    }

    /// <summary>
    /// A move refused because another program holds the file leaves no empty
    /// folder it made for it (#958), at every depth, and leaves an empty folder
    /// that was there before. MUST FAIL with the move's folder made and not noted.
    /// </summary>
    [Theory]
    [InlineData("move", false)]
    [InlineData("move", true)]
    [InlineData("moveApart", false)]
    [InlineData("setAside", false)]
    public void ARefusedMoveLeavesNoFolderItMadeAndKeepsOneThatWasThere(string kind, bool theOuterFolderWasThere)
    {
        using UndoScribe scribe = AScribe();
        byte[] bytes = Encoding.UTF8.GetBytes("held");
        scribe.WritePage("A", "Before/held.md", bytes);
        string outer = scribe.FullPath("A", "Made");
        if (theOuterFolderWasThere) Directory.CreateDirectory(outer);
        var ops = new JsonArray(UndoKindsForTheCases.MoveOfKind(kind, "Before/held.md", "Made/Inner/held.md", bytes));

        UndoOutcome made;
        using (new FileStream(scribe.FullPath("A", "Before/held.md"), FileMode.Open, FileAccess.Read, FileShare.Read))
            made = scribe.Door().Perform(scribe.OpsDraft("A", ops, []));

        Assert.Equal(UndoOutcomeKind.Refused, made.Kind);
        Assert.Equal(bytes, scribe.Page("A", "Before/held.md"));
        Assert.False(Directory.Exists(Path.Combine(outer, "Inner")));
        Assert.Equal(theOuterFolderWasThere, Directory.Exists(outer));
    }

    /// <summary>The same when an UNDO of a move is refused: the folder the file came from, gone since, is not left behind empty.</summary>
    [Fact]
    public void ARefusedUndoOfAMoveLeavesNoFolderItMade()
    {
        using UndoScribe scribe = AScribe();
        byte[] bytes = Encoding.UTF8.GetBytes("held");
        scribe.WritePage("A", "Before/held.md", bytes);
        var ops = new JsonArray(UndoKindsForTheCases.MoveOfKind("move", "Before/held.md", "Made/held.md", bytes));
        Assert.Equal(UndoOutcomeKind.Applied, scribe.Door().Perform(scribe.OpsDraft("A", ops, [])).Kind);
        string before = scribe.FullPath("A", "Before");
        if (Directory.Exists(before)) Directory.Delete(before);

        UndoOutcome undone;
        using (new FileStream(scribe.FullPath("A", "Made/held.md"), FileMode.Open, FileAccess.Read, FileShare.Read))
            undone = scribe.Door().Undo();

        Assert.Equal(UndoOutcomeKind.Refused, undone.Kind);
        Assert.False(Directory.Exists(before));
        Assert.Equal(bytes, scribe.Page("A", "Made/held.md"));
    }

    /// <summary>With nothing changed between, Undo and Redo move every record and the leftover with the rest, leaving nothing apart.</summary>
    [Fact]
    public void WithNothingChangedTheGroupAndTheLeftoverMoveWithTheRest()
    {
        using UndoScribe scribe = AScribe();
        Assert.Equal(UndoOutcomeKind.Applied, MakeTheRollover(scribe, twoHosts: true, leftover: true).Kind);
        Assert.Equal("moved", UndoKindsForTheCases.Markers(scribe));
        UndoOutcome undone = scribe.Door().Undo();
        Assert.Equal(UndoOutcomeKind.Undone, undone.Kind);
        Assert.Empty(undone.LeftApart);
        Assert.Equal("movedBack", UndoKindsForTheCases.Markers(scribe));
        Assert.Equal("movedBack", UndoKindsForTheCases.CloudflareMarkers(scribe));
        Assert.Equal("movedBack", UndoKindsForTheCases.LeftoverMarkers(scribe));
        Assert.Equal("2025-2026", UndoKindsForTheCases.SchoolYear(scribe));
        UndoOutcome redone = scribe.Door().Redo();
        Assert.Equal(UndoOutcomeKind.Redone, redone.Kind);
        Assert.Empty(redone.LeftApart);
        Assert.Equal("moved", UndoKindsForTheCases.CloudflareMarkers(scribe));
        Assert.Equal("moved", UndoKindsForTheCases.LeftoverMarkers(scribe));
    }

    /// <summary>
    /// A group of two moveApart, one changed since: BOTH are left apart and
    /// named, never one back and one not; the year and the leftover go back;
    /// Redo then takes the rest forward and leaves the changed one named again.
    /// </summary>
    [Fact]
    public void OneRecordChangedSinceLeavesTheWholeGroupApartAndTheRestGoesBack()
    {
        using UndoScribe scribe = AScribe();
        MakeTheRollover(scribe, twoHosts: true, leftover: true);
        scribe.WritePage("A", UndoKindsForTheCases.MarkerFrom, Encoding.UTF8.GetBytes(UndoKindsForTheCases.NewMarker));

        UndoOutcome undone = scribe.Door().Undo();

        Assert.Equal(UndoOutcomeKind.Undone, undone.Kind);
        Assert.Equal(new[] { UndoKindsForTheCases.CloudflareFrom, UndoKindsForTheCases.MarkerFrom },
                     undone.LeftApart.Order(StringComparer.Ordinal).ToArray());
        Assert.Equal("bothKept", UndoKindsForTheCases.Markers(scribe));
        Assert.Equal("moved", UndoKindsForTheCases.CloudflareMarkers(scribe));
        Assert.Equal("movedBack", UndoKindsForTheCases.LeftoverMarkers(scribe));
        Assert.Equal("2025-2026", UndoKindsForTheCases.SchoolYear(scribe));

        UndoOutcome redone = scribe.Door().Redo();

        Assert.Equal(UndoOutcomeKind.Redone, redone.Kind);
        Assert.Equal(new[] { UndoKindsForTheCases.MarkerFrom }, redone.LeftApart.ToArray());
        Assert.Equal("bothKept", UndoKindsForTheCases.Markers(scribe));
        Assert.Equal("moved", UndoKindsForTheCases.CloudflareMarkers(scribe));
        Assert.Equal("moved", UndoKindsForTheCases.LeftoverMarkers(scribe));
        Assert.Equal("2026-2027", UndoKindsForTheCases.SchoolYear(scribe));
    }

    /// <summary>A setAside changed since is left alone and named; the records (the group) and the year go back; Redo names it again.</summary>
    [Fact]
    public void ALeftoverChangedSinceIsLeftAloneWhileTheGroupGoesBack()
    {
        using UndoScribe scribe = AScribe();
        MakeTheRollover(scribe, twoHosts: true, leftover: true);
        File.Delete(scribe.FullPath("A", UndoKindsForTheCases.LeftoverTo));

        UndoOutcome undone = scribe.Door().Undo();

        Assert.Equal(UndoOutcomeKind.Undone, undone.Kind);
        Assert.Equal(new[] { UndoKindsForTheCases.LeftoverFrom }, undone.LeftApart.ToArray());
        Assert.Equal("movedBack", UndoKindsForTheCases.Markers(scribe));
        Assert.Equal("movedBack", UndoKindsForTheCases.CloudflareMarkers(scribe));
        Assert.Equal("gone", UndoKindsForTheCases.LeftoverMarkers(scribe));

        UndoOutcome redone = scribe.Door().Redo();

        Assert.Equal(UndoOutcomeKind.Redone, redone.Kind);
        Assert.Equal(new[] { UndoKindsForTheCases.LeftoverFrom }, redone.LeftApart.ToArray());
        Assert.Equal("moved", UndoKindsForTheCases.Markers(scribe));
        Assert.Equal("moved", UndoKindsForTheCases.CloudflareMarkers(scribe));
    }

    /// <summary>A record changed since never keeps the leftover apart: the leftover goes back with the year.</summary>
    [Fact]
    public void ARecordChangedSinceNeverKeepsTheLeftoverApart()
    {
        using UndoScribe scribe = AScribe();
        MakeTheRollover(scribe, twoHosts: false, leftover: true);
        scribe.WritePage("A", UndoKindsForTheCases.MarkerFrom, Encoding.UTF8.GetBytes(UndoKindsForTheCases.NewMarker));

        UndoOutcome undone = scribe.Door().Undo();

        Assert.Equal(new[] { UndoKindsForTheCases.MarkerFrom }, undone.LeftApart.ToArray());
        Assert.Equal("movedBack", UndoKindsForTheCases.LeftoverMarkers(scribe));
    }

    /// <summary>A plain move of the same shape is still refused when changed since: only these two kinds stand apart.</summary>
    [Fact]
    public void APlainMoveChangedSinceIsStillRefused()
    {
        using UndoScribe scribe = AScribe();
        UndoKindsForTheCases.LayWhenNeitherHolds(scribe, UndoKindsForTheCases.MarkerFrom, NetlifyAway, UndoKindsForTheCases.OldMarker);
        var ops = new JsonArray(UndoKindsForTheCases.MoveFile(UndoKindsForTheCases.MarkerFrom, NetlifyAway, Encoding.UTF8.GetBytes(UndoKindsForTheCases.OldMarker)));
        scribe.Door().Perform(scribe.OpsDraft("A", ops, []));
        scribe.WritePage("A", UndoKindsForTheCases.MarkerFrom, Encoding.UTF8.GetBytes(UndoKindsForTheCases.NewMarker));
        Assert.Equal(UndoOutcomeKind.Refused, scribe.Door().Undo().Kind);
    }

    /// <summary>
    /// The kill test: an Undo of the group stopped before each of its swaps,
    /// by a process then gone, is settled by recovery all or none: both
    /// records back or both where the step left them, never one of each.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void AnUndoCutOffInTheMiddleOfTheGroupIsSettledWhole(int stopBefore)
    {
        using UndoScribe scribe = AScribe();
        MakeTheRollover(scribe, twoHosts: true, leftover: false);
        var seams = new UndoSeams { StopsHere = (at, where) => at == "beforeSwap" && where == stopBefore };
        Assert.Equal(UndoOutcomeKind.StoppedByATest, scribe.Door(seams, UndoScribe.AProcessThatIsGone).Undo().Kind);

        scribe.Door().Recover();

        string netlify = UndoKindsForTheCases.Markers(scribe);
        string cloudflare = UndoKindsForTheCases.CloudflareMarkers(scribe);
        Assert.True(netlify == cloudflare && netlify is "moved" or "movedBack", $"the group split: netlify {netlify}, cloudflare {cloudflare}");
        string? year = UndoKindsForTheCases.SchoolYear(scribe);
        Assert.Equal(netlify == "moved" ? "2026-2027" : "2025-2026", year);
        Assert.Empty(scribe.StagedLeftovers("A"));
    }

    /// <summary>Making the step cut off part way is settled as for a move: every place as before, or every place as made.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void AStepCutOffWhileBeingMadeIsSettledWhole(int stopBefore)
    {
        using UndoScribe scribe = AScribe();
        var seams = new UndoSeams { StopsHere = (at, where) => at == "beforeSwap" && where == stopBefore };
        Assert.Equal(UndoOutcomeKind.StoppedByATest, MakeTheRollover(scribe, twoHosts: false, leftover: true, seams, UndoScribe.AProcessThatIsGone).Kind);

        scribe.Door().Recover();

        string record = UndoKindsForTheCases.Markers(scribe);
        string leftover = UndoKindsForTheCases.LeftoverMarkers(scribe);
        Assert.True(record == leftover && record is "moved" or "movedBack", $"split: record {record}, leftover {leftover}");
        Assert.Equal(record == "moved" ? "2026-2027" : "2025-2026", UndoKindsForTheCases.SchoolYear(scribe));
    }
}
