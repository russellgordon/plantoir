using System.Text.Json.Nodes;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #899 Win-31 (the mac's U4d-7a, <c>UndoNoFolderStepTests</c>): a step made
/// with no course, no section and no working folder
/// (<see cref="UndoActionStep.WithNoWorkingFolder"/>), holding only
/// <c>external</c> ops (a value Plantoir keeps for itself, such as a setting).
/// Its begin has no <c>workingFolder</c> member, so no folder identity file is
/// read or written; it is undone, redone and recovered as any other step.
/// Anything that names a path planned into it (a file, a move, a folder, a
/// front page) is refused at the make before anything is written or recorded,
/// with an exception a caller can tell apart. These steps are the no-folder
/// stack's (Round 27 number 4); W5 hands them to the next folder opened.
/// </summary>
public sealed class UndoStepWithNoFolderTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly UndoScribe _scribe = new();
    private readonly string _outside = RunOwnedTempFolders.Create("plantoir-undo-no-folder-");

    private const string Target = "preference:theme";

    // ---- Computed properties -------------------------------------------------------

    private string? ValueNow => _scribe.Places.Read(Target).Value is UndoJson.Text text ? text.Value : null;

    // ---- Initializer ---------------------------------------------------------------

    public UndoStepWithNoFolderTests()
    {
        _scribe.Places.Write(Target, new UndoJson.Text("light"));
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        _scribe.Dispose();
        try { Directory.Delete(_outside, recursive: true); } catch { }
    }

    /// <summary>A step with no working folder over the scribe's list, live, through a door given (the scribe's own by default).</summary>
    private UndoActionStep NoFolderStep(UndoDoor? door = null)
    {
        var list = new UndoForThisProcess(_scribe.JournalFolder, UndoMode.Live, trail: null);
        return UndoActionStep.WithNoWorkingFolder(new UndoStepMaker("settings", "setPreference"), undo: list, door: door ?? _scribe.Door());
    }

    /// <summary>The step setting the theme from light to dark.</summary>
    private UndoActionStep ThemeStep(UndoDoor? door = null)
    {
        UndoActionStep step = NoFolderStep(door);
        step.SetExternal(Target, new UndoJson.Text("light"), new UndoJson.Text("dark"));
        return step;
    }

    /// <summary>Every begin line the list holds, in order.</summary>
    private List<JsonObject> Begins()
    {
        var begins = new List<JsonObject>();
        var segments = new List<string>(Directory.EnumerateFiles(_scribe.JournalFolder, "journal-*.jsonl"));
        segments.Sort(StringComparer.Ordinal);
        foreach (string segment in segments)
        {
            foreach (string line in File.ReadAllLines(segment))
            {
                if (JsonNode.Parse(line) is JsonObject read && (string?)read["event"] == "begin") begins.Add(read);
            }
        }
        return begins;
    }

    /// <summary>
    /// The step is made: the value is set, and the list holds ONE begin with no
    /// <c>workingFolder</c>, no <c>course</c>, no <c>section</c> and no
    /// <c>holds</c>, and one <c>external</c> op. MUST FAIL with the old path
    /// (a step with no folder refused as "cannot be named"), and with a
    /// placeholder working folder in the draft.
    /// </summary>
    [Fact]
    public void AnExternalOnlyStepIsOneStepWithNoWorkingFolder()
    {
        ThemeStep().Make();

        Assert.Equal("dark", ValueNow);
        JsonObject step = Assert.Single(Begins())["step"]!.AsObject();
        Assert.False(step.ContainsKey("workingFolder"), "a step with no working folder names none, so no identity file is read");
        Assert.False(step.ContainsKey("course"), "a step with no working folder carries no course");
        Assert.False(step.ContainsKey("section"), "a step with no working folder carries no section");
        Assert.False(step.ContainsKey("holds"), "a step with no working folder takes no lease");
        JsonObject op = Assert.Single(step["ops"]!.AsArray())!.AsObject();
        Assert.Equal("external", (string?)op["kind"]);
        Assert.Equal(Target, (string?)op["target"]);
    }

    /// <summary>Undo sets the value back, Redo sets it forward again, through the list's door.</summary>
    [Fact]
    public void AnExternalOnlyStepIsUndoneAndRedone()
    {
        ThemeStep().Make();

        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door().Undo().Kind);
        Assert.Equal("light", ValueNow);

        Assert.Equal(UndoOutcomeKind.Redone, _scribe.Door().Redo().Kind);
        Assert.Equal("dark", ValueNow);
    }

    /// <summary>
    /// A process that went away just after writing the begin leaves the step
    /// in flight; recovery settles it by the value (nothing took effect), and
    /// a second recovery finds nothing left.
    /// </summary>
    [Fact]
    public void AStepLeftInFlightIsSettledByRecovery()
    {
        UndoDoor stopping = _scribe.Door(new UndoSeams { StopsHere = (point, _) => point == "afterBegin" }, pid: UndoScribe.AProcessThatIsGone);
        Assert.Throws<UndoStepStoppedByATestException>(ThemeStep(stopping).Make);
        Assert.Single(Begins());

        UndoRecoveryRun run = _scribe.Door().Recover();

        Assert.Equal(UndoRecoveryOutcome.NothingTookEffect, Assert.Single(run.Settled).Outcome);
        Assert.Equal("light", ValueNow);
        Assert.Empty(_scribe.Door().Recover().Settled);
    }

    /// <summary>
    /// A file write, a file move, a folder or a front page planned into a step
    /// with no working folder is refused at the make with its own exception:
    /// nothing is written, the value is not set, nothing is recorded. MUST
    /// FAIL with the refusal dropped, and with it given as an ordinary
    /// refusal a caller cannot tell from a list that could not be written.
    /// </summary>
    [Fact]
    public void AnythingThatNamesAPathIsRefusedAndNothingIsWritten()
    {
        string page = Path.Combine(_outside, "page.md");
        File.WriteAllText(page, "old\n");
        string movedTo = Path.Combine(_outside, "moved.md");
        string folder = Path.Combine(_outside, "made");
        var plans = new List<(string What, Action<UndoActionStep> Plan)>
        {
            ("a file", step => step.Write(page, "new\n")),
            ("a move", step => step.MoveAFile(page, movedTo)),
            ("a folder", step => step.MakeTree(folder, [], new Dictionary<string, byte[]>())),
            ("a front page", step => step.KeepsTheFrontPageTrue(1, page)),
        };

        foreach ((string what, Action<UndoActionStep> plan) in plans)
        {
            UndoActionStep step = ThemeStep();
            plan(step);

            Assert.Throws<UndoStepWithNoWorkingFolderNamesAPathException>(step.Make);
            Assert.True(File.Exists(page), $"{what}: the page is where it was");
            Assert.Equal("old\n", File.ReadAllText(page));
            Assert.False(File.Exists(movedTo), $"{what}: nothing was moved");
            Assert.False(Directory.Exists(folder), $"{what}: no folder was made");
            Assert.Equal("light", ValueNow);
            Assert.Empty(Begins());
        }
    }
}
