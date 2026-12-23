using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #1071 D4a1 (Windows' copy of the mac's D4b folder half, with D6b's
/// copy-beside-then-rename): Undo Deploy and Redo Deploy put a deploy's folder
/// back, each file by a copy made beside its target, then one rename; a file
/// changed since, a destination not there, a file in use or not writable, each
/// refused in its own words. The destination is a temporary folder the test
/// makes, never a teacher's folder.
/// </summary>
public sealed class UndoDeployFolderTests : IDisposable
{
    private const string Netlify = "website:TST1O/section1/netlify";
    private const string Deploy = "Deploy";

    private readonly UndoScribe _scribe = new();
    private readonly FakeWebsiteHost _host = new();
    private readonly string _outside = RunOwnedTempFolders.Create("plantoir-d4a1-site-");
    private readonly string _site;
    private readonly string _root;
    private readonly string _keptIn = UndoHeldByZip.HeldPlace + "/deploy-" + Guid.NewGuid().ToString("N");
    private readonly Dictionary<string, string> _before = new(StringComparer.Ordinal)
    {
        ["index.html"] = "old index\n",
        ["lessons/one.html"] = "old one\n",
        ["gone.html"] = "removed by the deploy\n",
        ["lessons/stays.html"] = "not touched\n",
    };
    private readonly Dictionary<string, string> _deployed = new(StringComparer.Ordinal)
    {
        ["index.html"] = "new index\n",
        ["lessons/one.html"] = "new one\n",
        ["new.html"] = "added\n",
        ["extra/deep/page.html"] = "added deep\n",
        ["lessons/stays.html"] = "not touched\n",
    };

    public UndoDeployFolderTests()
    {
        _site = Path.Combine(_outside, "site");
        _root = _scribe.FullPath("A", "");
    }

    public void Dispose()
    {
        foreach (string file in Directory.Exists(_outside) ? Directory.EnumerateFiles(_outside, "*", SearchOption.AllDirectories) : [])
        {
            try { File.SetAttributes(file, FileAttributes.Normal); } catch (IOException) { }
        }
        try { Directory.Delete(_outside, recursive: true); } catch (IOException) { }
        _scribe.Dispose();
    }

    // ---- The step and the move ------------------------------------------------------

    private static string Sha(string text) => UndoCheck.Sha(Encoding.UTF8.GetBytes(text));

    private static void Write(string folder, string path, string text)
    {
        string full = Path.Combine(folder, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    private string At(string path) => Path.Combine(_site, path.Replace('/', Path.DirectorySeparatorChar));

    private string KeptPlace => Path.Combine(_root, _keptIn.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>Every file under <paramref name="folder"/> by its path, with its text.</summary>
    private static Dictionary<string, string> Files(string folder)
    {
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!Directory.Exists(folder)) return files;
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            files[Path.GetRelativePath(folder, file).Replace('\\', '/')] = File.ReadAllText(file);
        return files;
    }

    /// <summary>The folder op as D2b records it, the destination as the deploy left it, the replaced files in the held place.</summary>
    private JsonObject FolderOp() => FolderOp(_site, _keptIn);

    private JsonObject FolderOp(string site, string keptIn)
    {
        foreach ((string path, string text) in _deployed) Write(site, path, text);
        var keptFiles = new Dictionary<string, string>(StringComparer.Ordinal);
        string keptPlace = Path.Combine(_root, keptIn.Replace('/', Path.DirectorySeparatorChar));
        foreach (string path in new[] { "index.html", "lessons/one.html", "gone.html" })
        {
            Write(keptPlace, path, _before[path]);
            keptFiles[path] = Sha(_before[path]);
        }
        var written = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string path in new[] { "index.html", "lessons/one.html", "new.html", "extra/deep/page.html" }) written[path] = Sha(_deployed[path]);
        return UndoDeployStep.FolderDeployOp(site, 1, keptIn, keptFiles, written, ["new.html", "extra/deep/page.html", "extra/deep", "extra"]);
    }

    private Dictionary<string, string> SiteBefore()
    {
        var before = new Dictionary<string, string>(_before, StringComparer.Ordinal);
        return before;
    }

    private void Deployed(params JsonObject[] otherOps) => DeployedBy(null, otherOps);

    /// <summary>The deploy, its step written by <paramref name="pid"/> (a process now gone, for recovery's tests).</summary>
    private void DeployedBy(long? pid, params JsonObject[] otherOps)
    {
        var ops = new JsonArray();
        foreach (JsonObject op in otherOps) ops.Add(op);
        ops.Add(FolderOp());
        _scribe.Append(pid is { } writer ? _scribe.BeginLine(1, ops, "A", pid: writer) : _scribe.BeginLine(1, ops, "A"));
        _scribe.Event(1, "applied");
        _host.Show("netlify", "s-1", new UndoWebsiteLive.Version("d-new"));
    }

    private async Task<UndoOutcome> Choose(bool backward, UndoSeams? seams = null, long? pid = null)
    {
        var places = new UndoMovePlaces(_scribe.Places, _host);
        await places.ReadAheadAsync(_scribe.Fold().Steps[1].Step);
        UndoDoor door = _scribe.Door(seams: seams, pid: pid, places: places);
        return backward ? door.Undo() : door.Redo();
    }

    private static EditUndoSaid? Said(UndoOutcome outcome, bool backward, FileHolders? holders = null) =>
        EditUndoWording.WhatToSay(outcome, backward, new UndoMenuJudged { Backward = backward, IsEnabled = true, Name = Deploy, Seq = 1, Course = "TST1O", Section = 1 }, holders);

    private static string Whole(EditUndoSaid? said)
    {
        Assert.NotNull(said);
        return said!.Title + " " + said.Message;
    }

    // ---- Tests ----------------------------------------------------------------------

    [Fact]
    public void TheDeployIsRecordedAsOneFolderOp()
    {
        Deployed();
        UndoStep step = _scribe.Fold().Steps[1].Step;
        UndoOp op = Assert.Single(step.Ops);
        Assert.True(op.Readable, "op readable");
        Assert.True(step.Readable, "step readable");
        Assert.Equal(UndoAnswerKind.Step, _scribe.Offer().Undo.Kind);
        Assert.Equal(UndoOp.FolderDeploy, op.Kind);
        Assert.True(UndoDeployStep.FolderShapeIsKnown(op));
        Assert.Equal(["new.html", "extra/deep/page.html", "extra/deep", "extra"], op.Added);
        Assert.Equal(3, op.KeptFiles!.Count);
    }

    [Fact]
    public async Task UndoPutsTheFolderBackAsItWas()
    {
        Deployed();
        UndoOutcome outcome = await Choose(backward: true);
        Assert.Equal(UndoOutcomeKind.Undone, outcome.Kind);
        Assert.Null(Said(outcome, backward: true));
        Assert.Equal(SiteBefore(), Files(_site));
        Assert.False(Directory.Exists(At("extra")), "the folders the deploy added are gone");
        Assert.True(Directory.Exists(At("lessons")), "a folder that was there before stays");
        Assert.True(File.Exists(Path.Combine(KeptPlace, "new.html")), "the held place keeps the deploy's files for Redo");
    }

    [Fact]
    public async Task RedoPutsTheDeploysFilesBack()
    {
        Deployed();
        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true)).Kind);
        UndoOutcome redone = await Choose(backward: false);
        Assert.Equal(UndoOutcomeKind.Redone, redone.Kind);
        Assert.Null(Said(redone, backward: false));
        Assert.Equal(_deployed, Files(_site));
        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true)).Kind);
        Assert.Equal(SiteBefore(), Files(_site));
    }

    [Fact]
    public async Task AnAddedFileChangedSinceIsRefusedWithTheFirstAlert()
    {
        Deployed();
        File.WriteAllText(At("new.html"), "changed by hand\n");
        Dictionary<string, string> siteNow = Files(_site);
        UndoOutcome outcome = await Choose(backward: true);
        Assert.Equal(UndoOutcomeKind.Refused, outcome.Kind);
        Assert.Equal(UndoRefusalKind.ChangedSince, outcome.Refusal!.Kind);
        Assert.True(outcome.ClearedTheList, "the list is cleared");
        Assert.Equal(siteNow, Files(_site));
        string said = Whole(Said(outcome, backward: true));
        Assert.StartsWith("Plantoir did not undo Deploy, because “site” has been changed since then.", said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AReplacedFileChangedSinceIsRefusedWithTheFirstAlert()
    {
        Deployed();
        File.WriteAllText(At("lessons/one.html"), "changed by hand\n");
        Dictionary<string, string> siteNow = Files(_site);
        UndoOutcome outcome = await Choose(backward: true);
        Assert.Equal(UndoRefusalKind.ChangedSince, outcome.Refusal!.Kind);
        Assert.True(outcome.ClearedTheList);
        Assert.Equal(siteNow, Files(_site));
    }

    [Fact]
    public async Task ADestinationNotThereKeepsTheList()
    {
        Deployed();
        Directory.Move(_site, _site + "-unplugged");
        UndoOutcome outcome = await Choose(backward: true);
        Assert.Equal(UndoOutcomeKind.Refused, outcome.Kind);
        Assert.Equal(UndoRefusalKind.CannotTellNow, outcome.Refusal!.Kind);
        Assert.False(outcome.ClearedTheList, "the list is kept");
        Assert.False(Directory.Exists(_site), "nothing was made where the disk was");
        Assert.NotNull(_scribe.Offer().Head);
    }

    [Fact]
    public async Task TheHeldPlaceIsPrunedWithTheStep()
    {
        Deployed();
        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true)).Kind);
        UndoStep step = _scribe.Fold().Steps[1].Step;
        Assert.True(File.Exists(Path.Combine(KeptPlace, "new.html")));
        UndoHeldByZip.ReleaseZipsInTheHeldPlace(step, _root);
        Assert.False(Directory.Exists(KeptPlace));
    }

    [Fact]
    public async Task AFolderThatCannotBeWrittenNamesTheDeploysFolder()
    {
        Deployed();
        File.SetAttributes(At("lessons/one.html"), FileAttributes.ReadOnly);
        UndoOutcome outcome = await Choose(backward: true);
        Assert.Equal(UndoOutcomeKind.Refused, outcome.Kind);
        EditUndoSaid? said = Said(outcome, backward: true);
        Assert.NotNull(said);
        Assert.Equal("Plantoir could not undo Deploy, because “site” could not be changed.", said!.Title);
        Assert.Equal("Wait a moment, then choose Edit > Undo again.", said.Message);
        Assert.Equal(_deployed, Files(_site));
        Assert.Contains("in a folder deploy's folder", EditUndoWording.Reason(outcome), StringComparison.Ordinal);
        Assert.NotNull(_scribe.Offer().Head);
    }

    /// <summary>The trail puts a file that could not be written in the deploy's folder only when it is there: a kept copy is inside the working folder (as the in-use line, Round 42 number 16).</summary>
    [Fact]
    public void TheTrailNeverPutsAKeptCopyThatCouldNotBeWrittenInTheDeploysFolder()
    {
        string kept = Path.Combine(KeptPlace, "index.html");
        var keptCopy = new UndoRefusal(UndoRefusalKind.CouldNotWrite, kept) { DeployFolder = _site };
        Assert.Equal("nothing could be written to " + kept, EditUndoWording.Reason(new UndoOutcome(UndoOutcomeKind.Refused, Refusal: keptCopy)));

        string published = At("index.html");
        var websiteFile = new UndoRefusal(UndoRefusalKind.CouldNotWrite, published) { DeployFolder = _site };
        Assert.Equal("could not write " + published + " in a folder deploy's folder", EditUndoWording.Reason(new UndoOutcome(UndoOutcomeKind.Refused, Refusal: websiteFile)));
    }

    [Fact]
    public async Task AFileInUseSaysOneOfTheWebsitesFiles()
    {
        Deployed();
        UndoOutcome undo;
        using (new FileStream(At("index.html"), FileMode.Open, FileAccess.Read, FileShare.None))
            undo = await Choose(backward: true);
        Assert.Equal(UndoRefusalKind.FileIsInUse, undo.Refusal!.Kind);
        Assert.Equal(_deployed, Files(_site));
        Assert.Equal(At("index.html"), EditUndoWording.FileToAskAbout(undo));
        Assert.Equal("Plantoir could not undo Deploy, because OneDrive is using one of the website's files. Close OneDrive, then choose Edit > Undo again.",
                     Whole(Said(undo, true, new FileHolders(FileHoldersKind.OneName, "OneDrive"))));
        Assert.Equal("Plantoir could not undo Deploy, because another program is using one of the website's files. Close any program that has the website's folder open, then choose Edit > Undo again.",
                     Whole(Said(undo, true, FileHolders.NoneOrCannotTell)));

        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true)).Kind);
        UndoOutcome redo;
        using (new FileStream(At("index.html"), FileMode.Open, FileAccess.Read, FileShare.None))
            redo = await Choose(backward: false);
        Assert.Equal(UndoRefusalKind.FileIsInUse, redo.Refusal!.Kind);
        Assert.Equal("Plantoir could not redo Deploy, because OneDrive is using one of the website's files. Close OneDrive, then choose Edit > Redo again.",
                     Whole(Said(redo, false, new FileHolders(FileHoldersKind.OneName, "OneDrive"))));
        Assert.Equal("Plantoir could not redo Deploy, because another program is using one of the website's files. Close any program that has the website's folder open, then choose Edit > Redo again.",
                     Whole(Said(redo, false, FileHolders.NoneOrCannotTell)));
        Assert.Equal(SiteBefore(), Files(_site));
    }

    [Fact]
    public async Task NothingIsRemovedBeforeItsCopyStands()
    {
        Deployed();
        var seen = new List<string>();
        var seams = new UndoSeams
        {
            FolderExchangeStopsAfterTheCopies = destinationFile =>
            {
                // Between the copies and the renames: every original whole in both places.
                lock (seen)
                {
                    seen.Add(destinationFile);
                    string path = Path.GetRelativePath(_site, destinationFile).Replace('\\', '/');
                    if (_deployed.ContainsKey(path) && !(File.Exists(destinationFile) && File.ReadAllText(destinationFile) == _deployed[path])
                        && seen.Count == 1)
                        seen.Add("destination not whole: " + path);
                    if (seen.Count == 1 && path == "extra/deep/page.html" && !File.Exists(UndoFolderDeploy.CopyPlace(Path.Combine(KeptPlace, "extra", "deep", "page.html"))))
                        seen.Add("no copy beside the held place's file");
                }
                return false;
            },
        };
        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true, seams)).Kind);
        Assert.Equal("extra/deep/page.html", Path.GetRelativePath(_site, seen[0]).Replace('\\', '/'));
        Assert.DoesNotContain(seen, entry => entry.StartsWith("destination not whole", StringComparison.Ordinal) || entry.StartsWith("no copy", StringComparison.Ordinal));
        Assert.Equal(SiteBefore(), Files(_site));
        foreach (string file in Directory.EnumerateFiles(_site, "*", SearchOption.AllDirectories))
            Assert.DoesNotContain(UndoFolderDeploy.CopyPrefix, Path.GetFileName(file), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AWebsiteAndAFolderLegAreBothPutBack()
    {
        var netlify = new JsonObject
        {
            ["kind"] = "external", ["target"] = Netlify,
            ["before"] = new JsonObject { ["site"] = "s-1", ["version"] = "d-old" },
            ["after"] = new JsonObject { ["site"] = "s-1", ["version"] = "d-new" },
        };
        Deployed(netlify);
        File.SetAttributes(At("lessons/one.html"), FileAttributes.ReadOnly);
        UndoOutcome refused = await Choose(backward: true);
        Assert.Equal(UndoOutcomeKind.Refused, refused.Kind);
        Assert.Equal(["makeLive netlify s-1 d-old", "makeLive netlify s-1 d-new"], _host.RollBacks());
        Assert.Equal(_deployed, Files(_site));

        File.SetAttributes(At("lessons/one.html"), FileAttributes.Normal);
        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true)).Kind);
        Assert.Equal("d-old", ((UndoWebsiteLive.Version)_host.Shown("netlify", "s-1")!).Id);
        Assert.Equal(SiteBefore(), Files(_site));
    }

    // ---- A move cut off part way (#1071 D4a2) ----------------------------------------

    /// <summary>Every temporary copy an exchange left, in the destination or the working folder.</summary>
    private List<string> CopiesLeft()
    {
        var copies = new List<string>();
        foreach (string folder in new[] { _site, _root })
        {
            if (!Directory.Exists(folder)) continue;
            foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                if (Path.GetFileName(file).StartsWith(UndoFolderDeploy.CopyPrefix, StringComparison.Ordinal)) copies.Add(file);
            }
        }
        copies.Sort(StringComparer.Ordinal);
        return copies;
    }

    /// <summary>Cuts the exchange of the destination's index.html off once at <paramref name="stop"/>, as a process killed there.</summary>
    private static UndoSeams CutOnce(UndoFolderDeploy.ExchangeStop stop, string file = "index.html")
    {
        var cut = new StrongBox<bool>(false);
        return new UndoSeams
        {
            FolderExchangeStopsAt = (point, destinationFile) =>
            {
                lock (cut)
                {
                    if (cut.Value || point != stop || Path.GetFileName(destinationFile) != file) return false;
                    cut.Value = true;
                    return true;
                }
            },
        };
    }

    private bool TrailSays(string words)
    {
        lock (_scribe.TrailLines)
        {
            foreach (UndoTrailLine line in _scribe.TrailLines)
            {
                if (line.Words.Contains(words, StringComparison.Ordinal)) return true;
            }
        }
        return false;
    }

    [Fact]
    public async Task AnUndoCutAfterTheCopiesGoesInNextTime()
    {
        DeployedBy(UndoScribe.AProcessThatIsGone);
        Assert.Equal(UndoOutcomeKind.StoppedByATest, (await Choose(backward: true, CutOnce(UndoFolderDeploy.ExchangeStop.AfterTheCopies), UndoScribe.AProcessThatIsGone)).Kind);
        Assert.NotEmpty(CopiesLeft());

        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true)).Kind);
        Assert.Equal(SiteBefore(), Files(_site));
        Assert.Empty(CopiesLeft());
        // Recovery settled the leftover and put back what took effect: its one
        // line says so; the settle's own line is folded into it (fix D, L2).
        Assert.False(TrailSays("finishing a folder deploy's move that was cut off"), "one trail line for the recovered cut");
        Assert.Equal(1, RolledBackLines());
    }

    [Fact]
    public async Task AnUndoCutAfterTheFirstRenameIsFinishedAndNothingIsLost()
    {
        DeployedBy(UndoScribe.AProcessThatIsGone);
        Dictionary<string, string> deployed = Files(_site);
        Assert.Equal(UndoOutcomeKind.StoppedByATest, (await Choose(backward: true, CutOnce(UndoFolderDeploy.ExchangeStop.AfterTheFirstRename), UndoScribe.AProcessThatIsGone)).Kind);
        Assert.NotEmpty(CopiesLeft());

        // The menu judges the move as it will stand once settled: never changed since; nothing written by the reading.
        List<string> copiesBefore = CopiesLeft();
        UndoOp op = Assert.Single(_scribe.Fold().Steps[1].Step.Ops);
        Assert.NotEqual(UndoFolderDeploy.VerdictKind.ChangedSince, UndoFolderDeploy.VerdictOf(op, backward: true, _root).Kind);
        Assert.NotEqual(UndoFolderDeploy.VerdictKind.ChangedSince, UndoFolderDeploy.VerdictOf(op, backward: false, _root).Kind);
        Assert.Equal(copiesBefore, CopiesLeft());

        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true)).Kind);
        Assert.Equal(SiteBefore(), Files(_site));
        Assert.Empty(CopiesLeft());
        // Recovery settled the leftover and put back what took effect: its one
        // line says so; the settle's own line is folded into it (fix D, L2).
        Assert.False(TrailSays("finishing a folder deploy's move that was cut off"), "one trail line for the recovered cut");
        Assert.Equal(1, RolledBackLines());
        Assert.False(TrailSays("index.html"), "the line names no path");

        Assert.Equal(UndoOutcomeKind.Redone, (await Choose(backward: false)).Kind);
        Assert.Equal(deployed, Files(_site));
    }

    [Fact]
    public async Task ASettleThatCannotRenameStopsTheMoveAndKeepsTheOnlyCopy()
    {
        DeployedBy(UndoScribe.AProcessThatIsGone);
        Assert.Equal(UndoOutcomeKind.StoppedByATest, (await Choose(backward: true, CutOnce(UndoFolderDeploy.ExchangeStop.AfterTheFirstRename), UndoScribe.AProcessThatIsGone)).Kind);
        List<string> copies = CopiesLeft();
        string heldCopy = Assert.Single(copies, copy => copy.StartsWith(_root, StringComparison.Ordinal));
        string heldText = File.ReadAllText(heldCopy);

        var refusing = new UndoSeams { FolderExchangeStopsAt = (point, destinationFile) => point == UndoFolderDeploy.ExchangeStop.AtTheSettleRename };
        UndoOutcome outcome = await Choose(backward: true, refusing);
        Assert.NotEqual(UndoOutcomeKind.Undone, outcome.Kind);
        Assert.Equal(copies, CopiesLeft());
        Assert.Equal(heldText, File.ReadAllText(heldCopy));
        Assert.True(TrailSays("could not finish a folder deploy's move that was cut off"), "one trail line names the leg");
        Assert.Equal(UndoStepState.Undoing, _scribe.Fold().Steps[1].State);
    }

    // ---- A move refused part way (#1071, D4a2 fix A) ---------------------------------

    /// <summary>
    /// D4a2's review, HIGH 1 and point 3 (D4a1's review, L4): a read-only
    /// HELD file (Plantoir's own kept copy, which takes a read-only deployed
    /// file's attribute) no longer refuses the rename onto it; and once the
    /// step leaves the list the prune can delete the kept folder.
    /// </summary>
    [Fact]
    public async Task ARedoOntoAReadOnlyHeldFileGoesInAndTheKeptFolderIsPruned()
    {
        Deployed();
        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true)).Kind);
        string heldIndex = Path.Combine(KeptPlace, "index.html");
        File.SetAttributes(heldIndex, FileAttributes.ReadOnly);

        Assert.Equal(UndoOutcomeKind.Redone, (await Choose(backward: false)).Kind);
        Assert.Equal(_deployed, Files(_site));
        Assert.Equal("old index\n", File.ReadAllText(heldIndex));
        Assert.Empty(CopiesLeft());

        UndoHeldByZip.ReleaseZipsInTheHeldPlace(_scribe.Fold().Steps[1].Step, _root);
        Assert.False(Directory.Exists(KeptPlace), "the prune deletes the kept folder");
    }

    /// <summary>
    /// D4a2's review, HIGH 1: a Redo whose rename onto the held file is
    /// refused (the held file open in another program) leaves every file on
    /// the side it started from, so a new step, which drops the Redo list and
    /// prunes the kept folder, cannot take the teacher's only copy with it.
    /// </summary>
    [Fact]
    public async Task ARedoRefusedAtTheHeldFileLeavesTheTeachersFilesInTheFolder()
    {
        Deployed();
        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true)).Kind);
        string heldIndex = Path.Combine(KeptPlace, "index.html");
        UndoOutcome refused;
        using (new FileStream(heldIndex, FileMode.Open, FileAccess.Read, FileShare.Read))
            refused = await Choose(backward: false);
        Assert.Equal(UndoOutcomeKind.Refused, refused.Kind);
        Assert.Equal(UndoRefusalKind.FileIsInUse, refused.Refusal!.Kind);
        Assert.Equal(SiteBefore(), Files(_site));
        Assert.Empty(CopiesLeft());

        // What any new step does once the Redo list is dropped.
        UndoHeldByZip.ReleaseZipsInTheHeldPlace(_scribe.Fold().Steps[1].Step, _root);
        Assert.Equal(SiteBefore(), Files(_site));
    }

    /// <summary>D4a2's review, LOW 1: the same refusal on an Undo leaves the deploy's files where they were.</summary>
    [Fact]
    public async Task AnUndoRefusedAtTheHeldFileLeavesTheDeploysFilesInTheFolder()
    {
        Deployed();
        string heldIndex = Path.Combine(KeptPlace, "index.html");
        UndoOutcome refused;
        using (new FileStream(heldIndex, FileMode.Open, FileAccess.Read, FileShare.Read))
            refused = await Choose(backward: true);
        Assert.Equal(UndoOutcomeKind.Refused, refused.Kind);
        Assert.Equal(UndoRefusalKind.FileIsInUse, refused.Refusal!.Kind);
        Assert.Equal(_deployed, Files(_site));
        Assert.Equal("old index\n", File.ReadAllText(heldIndex));
        Assert.Empty(CopiesLeft());
        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true)).Kind);
        Assert.Equal(SiteBefore(), Files(_site));
    }

    /// <summary>
    /// D4a2's review, HIGH 1: when the file cannot be put back either, the
    /// step is left part way, in flight for recovery, never "failed" on its
    /// list; the copy beside the held file, the only copy of the teacher's
    /// file, is kept.
    /// </summary>
    [Fact]
    public async Task APutBackRefusedLeavesTheStepInFlightAndKeepsTheOnlyCopy()
    {
        Deployed();
        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true)).Kind);
        string heldIndex = Path.Combine(KeptPlace, "index.html");
        var refusing = new UndoSeams { FolderExchangeStopsAt = (point, destinationFile) => point == UndoFolderDeploy.ExchangeStop.AtThePutBack };
        UndoOutcome refused;
        using (new FileStream(heldIndex, FileMode.Open, FileAccess.Read, FileShare.Read))
            refused = await Choose(backward: false, refusing);
        Assert.Equal(UndoOutcomeKind.Refused, refused.Kind);
        Assert.Equal(UndoStepState.Redoing, _scribe.Fold().Steps[1].State);
        Assert.Equal("old index\n", File.ReadAllText(UndoFolderDeploy.CopyPlace(heldIndex)));
    }

    // ---- A step left part way can be chosen again (#1071, D4a2 fix C) -----------------

    /// <summary>The Edit menu's answer for one item, as the menu reads it in this process.</summary>
    private UndoMenuJudged Menu(bool backward) => _scribe.Door().JudgeForTheMenu(backward);

    /// <summary>A put-back refused for every file while <paramref name="heldIndex"/> is open: the move is left part way.</summary>
    private static UndoSeams PutBackRefused() =>
        new() { FolderExchangeStopsAt = (point, destinationFile) => point == UndoFolderDeploy.ExchangeStop.AtThePutBack };

    /// <summary>
    /// The re-review of fix A, MEDIUM 1 and L4: a Redo left part way by a
    /// refused put-back keeps Edit > Redo live, named, as the alert says
    /// ("choose Edit > Redo again"), and Edit > Undo as it was. Chosen again
    /// with the file still in use: the same alert, the only copy kept, the
    /// item still live. Chosen again once the file is let go: settled, then
    /// redone, every file right, no copies left, the step done.
    /// </summary>
    [Fact]
    public async Task ARedoLeftPartWayCanBeChosenAgain()
    {
        Deployed();
        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true)).Kind);
        UndoMenuJudged undoBefore = Menu(backward: true);
        UndoMenuJudged redoBefore = Menu(backward: false);
        Assert.True(redoBefore.IsEnabled);
        string heldIndex = Path.Combine(KeptPlace, "index.html");
        UndoOutcome refused;
        UndoOutcome again;
        using (new FileStream(heldIndex, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            refused = await Choose(backward: false, PutBackRefused());
            Assert.Equal(UndoOutcomeKind.Refused, refused.Kind);
            Assert.Equal(UndoStepState.Redoing, StateNow);

            UndoMenuJudged redo = Menu(backward: false);
            Assert.True(redo.IsEnabled, "Edit > Redo stays live for a step this process left part way");
            Assert.Equal(1, redo.Seq);
            Assert.Equal(redoBefore.Name, redo.Name);
            UndoMenuJudged undo = Menu(backward: true);
            Assert.Equal(undoBefore.IsEnabled, undo.IsEnabled);
            Assert.Equal(undoBefore.Seq, undo.Seq);

            again = await Choose(backward: false, PutBackRefused());
            Assert.Equal(UndoOutcomeKind.Refused, again.Kind);
            Assert.Equal(Whole(Said(refused, backward: false)), Whole(Said(again, backward: false)));
            Assert.Equal(heldIndex, EditUndoWording.FileToAskAbout(again));
            Assert.Equal("old index\n", File.ReadAllText(UndoFolderDeploy.CopyPlace(heldIndex)));
            Assert.True(Menu(backward: false).IsEnabled, "still live after the same refusal");
        }

        Assert.Equal(UndoOutcomeKind.Redone, (await Choose(backward: false)).Kind);
        Assert.Equal(_deployed, Files(_site));
        Assert.Equal("old index\n", File.ReadAllText(heldIndex));
        Assert.Empty(CopiesLeft());
        Assert.Equal(UndoStepState.Done, StateNow);
    }

    /// <summary>The same three for an Undo left part way by a refused put-back.</summary>
    [Fact]
    public async Task AnUndoLeftPartWayCanBeChosenAgain()
    {
        Deployed();
        UndoMenuJudged redoBefore = Menu(backward: false);
        UndoMenuJudged undoBefore = Menu(backward: true);
        Assert.True(undoBefore.IsEnabled);
        string heldIndex = Path.Combine(KeptPlace, "index.html");
        UndoOutcome refused;
        UndoOutcome again;
        using (new FileStream(heldIndex, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            refused = await Choose(backward: true, PutBackRefused());
            Assert.Equal(UndoOutcomeKind.Refused, refused.Kind);
            Assert.Equal(UndoStepState.Undoing, StateNow);
            List<string> copies = CopiesLeft();
            Assert.NotEmpty(copies);

            UndoMenuJudged undo = Menu(backward: true);
            Assert.True(undo.IsEnabled, "Edit > Undo stays live for a step this process left part way");
            Assert.Equal(1, undo.Seq);
            Assert.Equal(undoBefore.Name, undo.Name);
            UndoMenuJudged redo = Menu(backward: false);
            Assert.Equal(redoBefore.IsEnabled, redo.IsEnabled);
            Assert.Equal(redoBefore.Seq, redo.Seq);

            again = await Choose(backward: true, PutBackRefused());
            Assert.Equal(UndoOutcomeKind.Refused, again.Kind);
            Assert.Equal(Whole(Said(refused, backward: true)), Whole(Said(again, backward: true)));
            foreach (string copy in copies) Assert.True(File.Exists(copy), "the only copy is kept: " + copy);
            Assert.True(Menu(backward: true).IsEnabled, "still live after the same refusal");
        }

        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true)).Kind);
        Assert.Equal(SiteBefore(), Files(_site));
        Assert.Empty(CopiesLeft());
        Assert.Equal(UndoStepState.Undone, StateNow);
    }

    /// <summary>
    /// The re-review of fix A, L1: an Undo whose put-back is refused leaves
    /// the teacher's restored page in the deploy folder with the read-only
    /// mark its kept copy carried.
    /// </summary>
    [Fact]
    public async Task ARefusedPutBackLeavesTheTeachersFileItsReadOnlyMark()
    {
        Deployed();
        string heldIndex = Path.Combine(KeptPlace, "index.html");
        File.SetAttributes(heldIndex, FileAttributes.ReadOnly);
        UndoOutcome refused;
        using (new FileStream(heldIndex, FileMode.Open, FileAccess.Read, FileShare.Read))
            refused = await Choose(backward: true, PutBackRefused());
        Assert.Equal(UndoOutcomeKind.Refused, refused.Kind);
        Assert.Equal("old index\n", File.ReadAllText(At("index.html")));
        Assert.True((File.GetAttributes(At("index.html")) & FileAttributes.ReadOnly) != 0, "the teacher's file keeps its read-only mark");
    }

    /// <summary>The re-review of fix A, L3: the prune deletes a kept folder that still holds a read-only file.</summary>
    [Fact]
    public void TheKeptFolderIsPrunedWhileItHoldsAReadOnlyFile()
    {
        Deployed();
        File.SetAttributes(Path.Combine(KeptPlace, "index.html"), FileAttributes.ReadOnly);
        UndoHeldByZip.ReleaseZipsInTheHeldPlace(_scribe.Fold().Steps[1].Step, _root);
        Assert.False(Directory.Exists(KeptPlace), "the prune deletes the kept folder");
    }

    private static JsonObject NetlifyLeg() => new()
    {
        ["kind"] = "external", ["target"] = Netlify,
        ["before"] = new JsonObject { ["site"] = "s-1", ["version"] = "d-old" },
        ["after"] = new JsonObject { ["site"] = "s-1", ["version"] = "d-new" },
    };

    /// <summary>The deploy with a Netlify leg and a folder leg, its step named as the Deploy button names it.</summary>
    private void DeployedWithANetlifyLeg()
    {
        var ops = new JsonArray { NetlifyLeg(), FolderOp() };
        JsonObject line = _scribe.BeginLine(1, ops, "A");
        line["step"]!["action"] = new JsonObject { ["key"] = UndoDeployOffer.DeployActionKey, ["arguments"] = new JsonObject() };
        line["step"]!["madeAt"] = UndoMoment.Format(DateTimeOffset.UtcNow);
        _scribe.Append(line);
        _scribe.Event(1, "applied");
        _host.Show("netlify", "s-1", new UndoWebsiteLive.Version("d-new"));
    }

    /// <summary>
    /// The sweep of int/49: a Redo Deploy this process left part way is the
    /// Redo the menu offers (fix C), so it is the one the host is asked about
    /// (D5b's <see cref="UndoRedoChangedSince.Candidate"/>), by the menu's own rule.
    /// </summary>
    [Fact]
    public async Task ARedoDeployLeftPartWayIsTheOneTheHostIsAskedAbout()
    {
        DeployedWithANetlifyLeg();
        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true)).Kind);
        string heldIndex = Path.Combine(KeptPlace, "index.html");
        using (new FileStream(heldIndex, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Equal(UndoOutcomeKind.Refused, (await Choose(backward: false, PutBackRefused())).Kind);
            Assert.Equal(UndoStepState.Redoing, StateNow);
            Assert.True(Menu(backward: false).IsEnabled, "the menu offers the Redo left part way");
            var candidate = UndoRedoChangedSince.Candidate(_scribe.Journal);
            Assert.Equal(1, candidate?.Asked.Seq);
            // The host's answer leaves the Redo offered (the lows piece 2 review's low).
            Assert.Null(await UndoRedoChangedSince.ReasonFromTheHostAsync(candidate!.Value.Record, _host));
        }
    }

    /// <summary>
    /// The sweep of int/49, point (c): a step left part way whose web-host leg
    /// a fact known now also stops (offline) is greyed WITH its line under it,
    /// as any deploy the facts grey, while the file is still in use and after.
    /// </summary>
    [Fact]
    public async Task AStepLeftPartWayThatAFactGreysShowsItsLine()
    {
        DeployedWithANetlifyLeg();
        var offline = new UndoDeployFacts(() => false, (destination, root) => true, () => DateTimeOffset.UtcNow);
        string? line = UndoDeployGreying.Reason(_scribe.Fold().Steps[1].Step, backward: true, offline, _root);
        Assert.NotNull(line);
        string heldIndex = Path.Combine(KeptPlace, "index.html");
        using (new FileStream(heldIndex, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Equal(UndoOutcomeKind.Refused, (await Choose(backward: true, PutBackRefused())).Kind);
            Assert.Equal(UndoStepState.Undoing, StateNow);
            UndoMenuJudged held = _scribe.Door().JudgeForTheMenu(backward: true, offline);
            Assert.False(held.IsEnabled);
            Assert.Equal(line, held.Reason);
        }
        UndoMenuJudged after = _scribe.Door().JudgeForTheMenu(backward: true, offline);
        Assert.False(after.IsEnabled);
        Assert.Equal(line, after.Reason);
    }

    /// <summary>A step another LIVE process holds in flight is still not offered here: the lease decides.</summary>
    [Fact]
    public async Task AStepAnotherLiveProcessLeftInFlightIsStillNotOffered()
    {
        _scribe.MarkAlive(UndoScribe.AnotherRunningProcess);
        DeployedBy(UndoScribe.AnotherRunningProcess);
        Assert.Equal(UndoOutcomeKind.StoppedByATest, (await Choose(backward: true, CutOnce(UndoFolderDeploy.ExchangeStop.AfterTheFirstRename), UndoScribe.AnotherRunningProcess)).Kind);
        Assert.False(Menu(backward: true).IsEnabled);
        Assert.False(Menu(backward: false).IsEnabled);
    }

    // ---- A cut-off move recovered at the next start (#1071, D4a2 fix B) -------------

    /// <summary>Recovery's lines that say what took effect was put back (<c>rolledBack</c>).</summary>
    private int RolledBackLines()
    {
        int count = 0;
        lock (_scribe.TrailLines)
        {
            foreach (UndoTrailLine line in _scribe.TrailLines)
            {
                if (line.Event == ActivityTrail.Event.UndoRolledBack) count += 1;
            }
        }
        return count;
    }

    private UndoStepState StateNow => _scribe.Fold().Steps[1].State;

    /// <summary>The next start: a new door's recovery of what a dead process left.</summary>
    private void TheNextStart() => _scribe.Door().Recover();

    /// <summary>
    /// undo.recoveryCases, some of each: a Redo cut after some files is put
    /// back file by file, the step on the Redo list, one rolledBack line.
    /// </summary>
    [Fact]
    public async Task ARedoCutAfterSomeFilesIsPutBackAtTheNextStart()
    {
        DeployedBy(UndoScribe.AProcessThatIsGone);
        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true, pid: UndoScribe.AProcessThatIsGone)).Kind);
        Assert.Equal(UndoOutcomeKind.StoppedByATest, (await Choose(backward: false, CutOnce(UndoFolderDeploy.ExchangeStop.AfterTheFirstRename), UndoScribe.AProcessThatIsGone)).Kind);
        Assert.Equal("old index\n", File.ReadAllText(UndoFolderDeploy.CopyPlace(Path.Combine(KeptPlace, "index.html"))));

        TheNextStart();
        Assert.Equal(SiteBefore(), Files(_site));
        Assert.Empty(CopiesLeft());
        Assert.Equal(UndoStepState.Undone, StateNow);
        Assert.Equal(1, RolledBackLines());
    }

    /// <summary>Some of each, an Undo: every file is the deployed one again, the step on the Undo list.</summary>
    [Fact]
    public async Task AnUndoCutAfterSomeFilesIsPutBackAtTheNextStart()
    {
        DeployedBy(UndoScribe.AProcessThatIsGone);
        Dictionary<string, string> deployed = Files(_site);
        Assert.Equal(UndoOutcomeKind.StoppedByATest, (await Choose(backward: true, CutOnce(UndoFolderDeploy.ExchangeStop.AfterTheFirstRename), UndoScribe.AProcessThatIsGone)).Kind);

        TheNextStart();
        Assert.Equal(deployed, Files(_site));
        Assert.Empty(CopiesLeft());
        Assert.Equal(UndoStepState.Done, StateNow);
        Assert.Equal(1, RolledBackLines());
    }

    /// <summary>None took effect: the first file cut after its copies; recorded as not made, nothing moved, the copies gone.</summary>
    [Fact]
    public async Task AnUndoCutBeforeAnyFileIsRecordedAsNotMade()
    {
        DeployedBy(UndoScribe.AProcessThatIsGone);
        Dictionary<string, string> deployed = Files(_site);
        Assert.Equal(UndoOutcomeKind.StoppedByATest, (await Choose(backward: true, CutOnce(UndoFolderDeploy.ExchangeStop.AfterTheCopies, "page.html"), UndoScribe.AProcessThatIsGone)).Kind);

        TheNextStart();
        Assert.Equal(deployed, Files(_site));
        Assert.Empty(CopiesLeft());
        Assert.Equal(UndoStepState.Done, StateNow);
        Assert.Equal(0, RolledBackLines());
    }

    /// <summary>All took effect: the last file cut after its first rename; recorded as made, nothing moved back.</summary>
    [Fact]
    public async Task AnUndoCutAfterEveryFileIsRecordedAsMade()
    {
        DeployedBy(UndoScribe.AProcessThatIsGone);
        Assert.Equal(UndoOutcomeKind.StoppedByATest, (await Choose(backward: true, CutOnce(UndoFolderDeploy.ExchangeStop.AfterTheFirstRename, "new.html"), UndoScribe.AProcessThatIsGone)).Kind);

        TheNextStart();
        Assert.Equal(SiteBefore(), Files(_site));
        Assert.Empty(CopiesLeft());
        Assert.Equal(UndoStepState.Undone, StateNow);
        Assert.Equal(0, RolledBackLines());
    }

    /// <summary>A Redo cut between one file's copies and its renames: that file is whole on one side, its only copy never gone.</summary>
    [Fact]
    public async Task ARedoCutBetweenTheCopiesAndTheRenamesIsPutBackWhole()
    {
        DeployedBy(UndoScribe.AProcessThatIsGone);
        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true, pid: UndoScribe.AProcessThatIsGone)).Kind);
        Assert.Equal(UndoOutcomeKind.StoppedByATest, (await Choose(backward: false, CutOnce(UndoFolderDeploy.ExchangeStop.AfterTheCopies), UndoScribe.AProcessThatIsGone)).Kind);
        Assert.Equal("old index\n", File.ReadAllText(At("index.html")));
        Assert.Equal("new index\n", File.ReadAllText(Path.Combine(KeptPlace, "index.html")));

        TheNextStart();
        Assert.Equal(SiteBefore(), Files(_site));
        Assert.Empty(CopiesLeft());
        Assert.Equal(UndoStepState.Undone, StateNow);
        Assert.Equal(1, RolledBackLines());
    }

    /// <summary>A step a LIVE process holds is never recovered: the lease decides.</summary>
    [Fact]
    public async Task AStepALiveProcessHoldsIsNotTouched()
    {
        _scribe.MarkAlive(UndoScribe.AnotherRunningProcess);
        DeployedBy(UndoScribe.AnotherRunningProcess);
        Assert.Equal(UndoOutcomeKind.StoppedByATest, (await Choose(backward: true, CutOnce(UndoFolderDeploy.ExchangeStop.AfterTheFirstRename), UndoScribe.AnotherRunningProcess)).Kind);
        Dictionary<string, string> site = Files(_site);
        List<string> copies = CopiesLeft();

        TheNextStart();
        Assert.Equal(site, Files(_site));
        Assert.Equal(copies, CopiesLeft());
        Assert.Equal(UndoStepState.Undoing, StateNow);
    }

    /// <summary>
    /// A deploy to two folders is one step with two folder ops
    /// (MultiDestinationDeployRunner): recovery judges each op's files under
    /// its own places, never one shared entry.
    /// </summary>
    [Fact]
    public void TwoFolderOpsOfOneStepAreJudgedEachOnItsOwn()
    {
        string secondSite = Path.Combine(_outside, "second");
        string secondKeptIn = UndoHeldByZip.HeldPlace + "/deploy-" + Guid.NewGuid().ToString("N");
        var ops = new JsonArray { FolderOp(), FolderOp(secondSite, secondKeptIn) };
        _scribe.Append(_scribe.BeginLine(1, ops, "A"));
        _scribe.Event(1, "applied");
        UndoStep step = _scribe.Fold().Steps[1].Step;
        Assert.Null(UndoFolderDeploy.Move(step.Ops[1], backward: true, _root));

        int after = 0, before = 0;
        foreach ((string _, UndoOpState state) in UndoRecovery.FileStates(step, _root))
        {
            if (state == UndoOpState.After) after += 1;
            if (state == UndoOpState.Before) before += 1;
        }
        Assert.Equal(5, after);
        Assert.Equal(5, before);
    }

    // ---- A cut-off move, then a file changed by hand (#1071 D4a2 fix D) ----------------

    private const string ByHand = "changed by hand\n";

    private int TrailLineCount()
    {
        lock (_scribe.TrailLines) return _scribe.TrailLines.Count;
    }

    /// <summary>Every trail line written since <paramref name="from"/>, by its event.</summary>
    private List<ActivityTrail.Event> TrailEventsSince(int from)
    {
        var events = new List<ActivityTrail.Event>();
        lock (_scribe.TrailLines)
        {
            for (int index = from; index < _scribe.TrailLines.Count; index++) events.Add(_scribe.TrailLines[index].Event);
        }
        return events;
    }

    private Dictionary<string, string> With(Dictionary<string, string> files, string path, string text)
    {
        var changed = new Dictionary<string, string>(files, StringComparer.Ordinal) { [path] = text };
        return changed;
    }

    /// <summary>A Redo cut part way by a process now gone (at <paramref name="cutAt"/>'s first rename).</summary>
    private async Task ARedoCutAt(string cutAt)
    {
        DeployedBy(UndoScribe.AProcessThatIsGone);
        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true, pid: UndoScribe.AProcessThatIsGone)).Kind);
        Assert.Equal(UndoOutcomeKind.StoppedByATest, (await Choose(backward: false, CutOnce(UndoFolderDeploy.ExchangeStop.AfterTheFirstRename, cutAt), UndoScribe.AProcessThatIsGone)).Kind);
    }

    private async Task AnUndoCutAt(string cutAt)
    {
        DeployedBy(UndoScribe.AProcessThatIsGone);
        Assert.Equal(UndoOutcomeKind.StoppedByATest, (await Choose(backward: true, CutOnce(UndoFolderDeploy.ExchangeStop.AfterTheFirstRename, cutAt), UndoScribe.AProcessThatIsGone)).Kind);
    }

    /// <summary>
    /// undo.rule.recovery, any file NEITHER: a Redo cut part way, then a page
    /// it had not reached changed by hand. Every file that can be verified is
    /// put back (the teacher's old pages), the changed one left as it is, the
    /// step interrupted naming it by its path in the deploy folder, the list
    /// cleared, ONE trail line; the old pages are in the folder after the
    /// clearing too.
    /// </summary>
    [Fact]
    public async Task ARedoCutThenAPageItHadNotReachedChangedPutsBackEveryOtherFile()
    {
        await ARedoCutAt("index.html");
        Write(_site, "lessons/one.html", ByHand);
        int linesBefore = TrailLineCount();

        TheNextStart();
        Dictionary<string, string> expected = With(SiteBefore(), "lessons/one.html", ByHand);
        Assert.Equal(expected, Files(_site));
        Assert.Empty(CopiesLeft());
        Assert.Equal(["lessons/one.html"], UndoRecoveryContractTests.InterruptedPaths(_scribe, 1));
        Assert.NotNull(_scribe.Fold().LastClearing);
        Assert.Equal([ActivityTrail.Event.UndoRolledBack], TrailEventsSince(linesBefore));

        TheNextStart();
        Assert.Equal(expected, Files(_site));
    }

    /// <summary>
    /// The same, the page changed one the Redo had already moved: the teacher's
    /// old page is then only in the held place, so the step is left where it
    /// stands (the contract is silent; parked) and nothing is cleared away:
    /// every other file is put back, the changed one left, the old page kept.
    /// </summary>
    [Fact]
    public async Task ARedoCutThenAPageItHadMovedChangedPutsBackEveryOtherFileAndKeepsTheOldPage()
    {
        await ARedoCutAt("one.html");
        Write(_site, "index.html", ByHand);
        int linesBefore = TrailLineCount();

        TheNextStart();
        // One line for the exchange cut off, one for the files then put back in the deploy folder.
        int linesAfter = TrailLineCount();
        Assert.Equal(linesBefore + 2, linesAfter);
        Assert.True(TrailSays(UndoFolderDeploy.FinishingAMoveCutOff));
        Assert.Equal(With(SiteBefore(), "index.html", ByHand), Files(_site));
        Assert.Empty(CopiesLeft());
        Assert.Equal("old index\n", File.ReadAllText(Path.Combine(KeptPlace, "index.html")));
        Assert.Null(_scribe.Fold().LastClearing);
        Assert.Equal(UndoStepState.Redoing, StateNow);

        TheNextStart();
        Assert.Equal(With(SiteBefore(), "index.html", ByHand), Files(_site));
        Assert.Equal("old index\n", File.ReadAllText(Path.Combine(KeptPlace, "index.html")));
        Assert.Null(_scribe.Fold().LastClearing);
        Assert.Equal(linesAfter, TrailLineCount());

        // Chosen again: refused as changed since, the deploy folder named, the list and the old page kept.
        UndoOutcome chosen = await Choose(backward: false);
        Assert.Equal(UndoRefusalKind.ChangedSince, chosen.Refusal?.Kind);
        Assert.Equal(_site, chosen.Refusal!.Path);
        Assert.False(chosen.ClearedTheList);
        Assert.Equal("old index\n", File.ReadAllText(Path.Combine(KeptPlace, "index.html")));
    }

    /// <summary>D4a1's L2: a file of the held place another program has open is in use, never "changed since"; nothing is cleared.</summary>
    [Fact]
    public async Task AHeldPlaceFileInUseIsInUseNotChangedSince()
    {
        Deployed();
        string heldIndex = Path.Combine(KeptPlace, "index.html");
        UndoOutcome undo;
        using (new FileStream(heldIndex, FileMode.Open, FileAccess.Read, FileShare.None))
            undo = await Choose(backward: true);
        Assert.Equal(UndoRefusalKind.FileIsInUse, undo.Refusal?.Kind);
        Assert.Equal(heldIndex, EditUndoWording.FileToAskAbout(undo));
        // Round 42 number 16: a copy Plantoir keeps is one of the course's files, never the website's.
        Assert.Equal("Plantoir could not undo Deploy, because OneDrive is using one of this course's files. Close OneDrive, then choose Edit > Undo again.",
                     Whole(Said(undo, true, new FileHolders(FileHoldersKind.OneName, "OneDrive"))));
        Assert.Equal("Plantoir could not undo Deploy, because another program is using one of this course's files. Close any program that has this course open, then choose Edit > Undo again.",
                     Whole(Said(undo, true, FileHolders.NoneOrCannotTell)));
        Assert.DoesNotContain("folder deploy's folder", EditUndoWording.Reason(undo));
        Assert.False(undo.ClearedTheList);
        Assert.Equal(_deployed, Files(_site));
        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true)).Kind);
    }

    /// <summary>A Redo left part way, chosen again while ANOTHER of its files is in use: the alert has its sentence, by where that file is; nothing cleared.</summary>
    [Theory]
    [InlineData(false, "Plantoir could not redo Deploy, because another program is using one of the website's files. Close any program that has the website's folder open, then choose Edit > Redo again.")]
    [InlineData(true, "Plantoir could not redo Deploy, because another program is using one of this course's files. Close any program that has this course open, then choose Edit > Redo again.")]
    public async Task AStepLeftPartWayWithAnotherFileInUseSaysSo(bool theKeptCopy, string expected)
    {
        Deployed();
        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true)).Kind);
        using (new FileStream(Path.Combine(KeptPlace, "index.html"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Equal(UndoOutcomeKind.Refused, (await Choose(backward: false, PutBackRefused())).Kind);
        string locked = Path.Combine(theKeptCopy ? KeptPlace : _site, "lessons", "one.html");
        UndoOutcome again;
        using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None)) again = await Choose(backward: false);
        Assert.Equal(UndoRefusalKind.FileIsInUse, again.Refusal?.Kind);
        Assert.Equal(locked, EditUndoWording.FileToAskAbout(again));
        Assert.Equal(expected, Whole(Said(again, false, FileHolders.NoneOrCannotTell)));
        Assert.False(again.ClearedTheList);
        Assert.Equal(UndoOutcomeKind.Redone, (await Choose(backward: false)).Kind);
        Assert.Equal(_deployed, Files(_site));
    }

    /// <summary>D4a1's L2: a website file Plantoir may not read cannot be told, never "changed since"; nothing is cleared.</summary>
    [Fact]
    public async Task AWebsiteFileThatMayNotBeReadCannotBeTold()
    {
        Deployed();
        var file = new FileInfo(At("index.html"));
        var rule = new System.Security.AccessControl.FileSystemAccessRule(System.Security.Principal.WindowsIdentity.GetCurrent().User!,
            System.Security.AccessControl.FileSystemRights.ReadData, System.Security.AccessControl.AccessControlType.Deny);
        System.Security.AccessControl.FileSecurity security = file.GetAccessControl();
        security.AddAccessRule(rule);
        file.SetAccessControl(security);
        UndoOutcome undo;
        try { undo = await Choose(backward: true); }
        finally
        {
            security.RemoveAccessRule(rule);
            file.SetAccessControl(security);
        }
        Assert.NotEqual(UndoRefusalKind.ChangedSince, undo.Refusal?.Kind);
        Assert.NotEqual(UndoOutcomeKind.Undone, undo.Kind);
        Assert.Equal(_site, undo.Refusal?.DeployFolder);
        Assert.False(undo.ClearedTheList);
        Assert.Equal(_deployed, Files(_site));
        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true)).Kind);
    }

    /// <summary>An Undo cut part way, then a page it had not reached changed: the deploy's pages go forward again, the changed one left, interrupted, cleared, one line.</summary>
    [Fact]
    public async Task AnUndoCutThenAPageItHadNotReachedChangedPutsForwardEveryOtherFile()
    {
        await AnUndoCutAt("index.html");
        Dictionary<string, string> expected = With(new Dictionary<string, string>(_deployed, StringComparer.Ordinal), "lessons/one.html", ByHand);
        Write(_site, "lessons/one.html", ByHand);
        int linesBefore = TrailLineCount();

        TheNextStart();
        Assert.Equal(expected, Files(_site));
        Assert.Empty(CopiesLeft());
        Assert.Equal(["lessons/one.html"], UndoRecoveryContractTests.InterruptedPaths(_scribe, 1));
        Assert.NotNull(_scribe.Fold().LastClearing);
        Assert.Equal([ActivityTrail.Event.UndoRolledBack], TrailEventsSince(linesBefore));

        TheNextStart();
        Assert.Equal(expected, Files(_site));
    }

    /// <summary>An Undo cut part way, then a page it had moved back changed: every other file goes forward again, the changed one left, interrupted naming it, cleared.</summary>
    [Fact]
    public async Task AnUndoCutThenAPageItHadMovedChangedPutsForwardEveryOtherFile()
    {
        await AnUndoCutAt("one.html");
        Dictionary<string, string> expected = With(new Dictionary<string, string>(_deployed, StringComparer.Ordinal), "index.html", ByHand);
        Write(_site, "index.html", ByHand);
        int linesBefore = TrailLineCount();

        TheNextStart();
        Assert.Equal(expected, Files(_site));
        Assert.Empty(CopiesLeft());
        Assert.Equal(["index.html"], UndoRecoveryContractTests.InterruptedPaths(_scribe, 1));
        Assert.NotNull(_scribe.Fold().LastClearing);
        Assert.Equal([ActivityTrail.Event.UndoRolledBack], TrailEventsSince(linesBefore));
    }

    /// <summary>L2: a cut recovered at the next start writes ONE trail line (undo.rule.recovery), the settle's own line folded into it.</summary>
    [Fact]
    public async Task ARecoveredCutWritesOneTrailLine()
    {
        await ARedoCutAt("index.html");
        int linesBefore = TrailLineCount();

        TheNextStart();
        Assert.Equal(SiteBefore(), Files(_site));
        Assert.Equal([ActivityTrail.Event.UndoRolledBack], TrailEventsSince(linesBefore));
    }
}
