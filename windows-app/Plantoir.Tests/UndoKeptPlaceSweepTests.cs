using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #1071 eve batch 7 (Round 39 number 5; the mac's batch 6): a deploy's kept
/// folder that no step names and whose process is gone is removed, silently,
/// at the first prune of its working folder in a process, after recovery;
/// nothing else is ever removed (<c>shared-rules.json</c> →
/// <c>undo.keptPlaceSweepCases</c>, <c>file-formats.json</c> →
/// <c>undoJournal.opKinds.folderDeploy</c>). Every folder is one the test
/// makes in its own temporary folders.
/// </summary>
// Process-wide: the activity trail's path (SharedActivityState, CLAUDE.md "Tests").
[Collection(SharedActivityState.Name)]
public sealed class UndoKeptPlaceSweepTests : IDisposable
{
    // MARK: - Stored properties

    private const int TheCasesPid = 4242;
    private const string AnotherUuid = "0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d";

    private readonly string _site = RunOwnedTempFolders.Create("plantoir-eb7-site-");
    private readonly string _trailFolder = RunOwnedTempFolders.Create("plantoir-eb7-trail-");
    private readonly List<UndoScribe> _scribes = [];
    private readonly HashSet<int> _running = [];

    // MARK: - Initializer

    public UndoKeptPlaceSweepTests()
    {
        ActivityTrail.SetCustomLogPathForTesting(TrailPath);
        File.WriteAllText(Path.Combine(_site, "Day 1.html"), "new page");
    }

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        foreach (UndoScribe scribe in _scribes) scribe.Dispose();
        try { Directory.Delete(_site, recursive: true); } catch { }
        try { Directory.Delete(_trailFolder, recursive: true); } catch { }
    }

    // MARK: - Computed properties

    private string TrailPath => Path.Combine(_trailFolder, "trail.txt");

    private static string AGonePidsName => "deploy-" + UndoScribe.AProcessThatIsGone + "-6f1c2a9e-0b3d-4e5f-8a7b-1c2d3e4f5a6b";

    private static string AnotherStepsName => "deploy-" + UndoScribe.AProcessThatIsGone + "-" + AnotherUuid;

    // MARK: - Functions

    /// <summary>A list of its own (so its sweep has not run in this process), its kept folders' processes judged by <see cref="_running"/>, or by this computer when <paramref name="realProcesses"/>.</summary>
    private UndoScribe NewScribe(bool realProcesses = false)
    {
        var scribe = realProcesses ? new UndoScribe() : new UndoScribe(keptPlaceOwnerMayBeRunning: pid => _running.Contains(pid));
        _scribes.Add(scribe);
        return scribe;
    }

    private static string HeldPlace(UndoScribe scribe) =>
        Path.Combine(scribe.FolderPath("A"), UndoHeldByZip.HeldPlace.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>A kept folder as deploy.ps1 leaves it, directly in the held place (or in a subfolder of it).</summary>
    private static string MakeKeptFolder(UndoScribe scribe, string name, string? subfolder = null)
    {
        string parent = subfolder is null ? HeldPlace(scribe) : Path.Combine(HeldPlace(scribe), subfolder);
        string folder = Path.Combine(parent, name);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "Day 1.html"), "old page");
        return folder;
    }

    private JsonObject FolderOp(string keptName) => UndoDeployStep.FolderDeployOp(
        _site, 1, UndoHeldByZip.HeldPlace + "/" + keptName,
        new Dictionary<string, string> { ["Day 1.html"] = Sha("old page") },
        new Dictionary<string, string> { ["Day 1.html"] = Sha("new page") }, []);

    /// <summary>A deploy's step naming <paramref name="keptName"/>: on the list when applied, else in flight.</summary>
    private void StepNaming(UndoScribe scribe, long seq, string keptName, bool applied = true, long? pid = null)
    {
        scribe.Append(scribe.BeginLine(seq, new JsonArray(FolderOp(keptName)), "A", pid: pid));
        if (applied) scribe.Event(seq, "applied");
    }

    private static string Sha(string text) => UndoCheck.Sha(System.Text.Encoding.UTF8.GetBytes(text));

    private string TrailText() => File.Exists(TrailPath) ? File.ReadAllText(TrailPath) : "";

    /// <summary>One row of the cases, through the real prune (the step closed in flight through the sweep alone, as the mac's: the prune's own release removes that step's folder by its own rule). True when the entry was removed.</summary>
    private bool Replay(JsonElement given)
    {
        JsonElement entry = given.GetProperty("entry");
        string name = entry.GetProperty("name").GetString()!;
        bool isFolder = entry.GetProperty("isFolder").GetBoolean();
        string? subfolder = entry.GetProperty("inSubfolder").GetBoolean() ? "step-6f1c2a9e" : null;
        string namedBy = given.GetProperty("namedBy").GetString()!;
        string process = given.GetProperty("process").GetString()!;
        bool alreadyRan = given.GetProperty("sweepAlreadyRanInThisProcess").GetBoolean();
        bool holdsAnUnreadableLine = given.TryGetProperty("listHoldsALineItCannotRead", out JsonElement unreadable) && unreadable.GetBoolean();
        _running.Clear();
        if (process is "running" or "cannotTell") _running.Add(TheCasesPid);

        UndoScribe scribe = NewScribe();
        string place = subfolder is null ? Path.Combine(HeldPlace(scribe), name) : Path.Combine(HeldPlace(scribe), subfolder, name);
        void MakeEntry()
        {
            if (isFolder)
            {
                MakeKeptFolder(scribe, name, subfolder);
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(place)!);
                File.WriteAllText(place, "a file");
            }
        }

        if (namedBy == "aStepClosedInFlightNotYetPruned")
        {
            MakeEntry();
            StepNaming(scribe, 1, name, applied: false, pid: UndoScribe.AProcessThatIsGone);
            scribe.Event(1, "interrupted", new JsonObject { ["phase"] = "begin", ["reason"] = "unsettled", ["paths"] = new JsonArray() });
            UndoKeptPlaceSweep.Sweep(scribe.FolderPath("A"), UndoKeptPlaceSweep.KeptFolderNames(scribe.Fold()), pid => _running.Contains(pid));
        }
        else
        {
            if (!alreadyRan) MakeEntry();
            // The step on the list names the entry, or another kept folder (the sweep needs a step to find the working folder).
            string stepNames = namedBy == "aStepOnTheList" ? name : AnotherStepsName;
            if (stepNames == AnotherStepsName) MakeKeptFolder(scribe, AnotherStepsName);
            StepNaming(scribe, 1, stepNames);
            string listBefore = File.ReadAllText(scribe.SegmentPath);
            if (holdsAnUnreadableLine) scribe.AppendRaw("{\"v\":2,\"seq\":2,\"event\":\"begin\",\"step\":{\"seq\":2,\"ops\":[]}}");
            scribe.Prune();
            if (holdsAnUnreadableLine)
            {
                bool removedWhileItWasThere = !Path.Exists(place);
                // Not marked as run: once the line is gone, a later prune still owes the sweep.
                File.WriteAllText(scribe.SegmentPath, listBefore);
                scribe.Prune();
                Assert.False(Path.Exists(place), "the sweep was spent while the list held a line it cannot read");
                return removedWhileItWasThere;
            }
            if (alreadyRan)
            {
                MakeEntry();
                scribe.Prune();
            }
            if (stepNames == AnotherStepsName) Assert.True(Directory.Exists(Path.Combine(HeldPlace(scribe), AnotherStepsName)), "a folder a step names was removed");
        }
        return isFolder ? !Directory.Exists(place) : !File.Exists(place);
    }

    // ---- The contract's rows --------------------------------------------------

    /// <summary>(1) Every row of undo.keptPlaceSweepCases holds, replayed on real folders.</summary>
    [Fact]
    public void EverySweepCaseIsTheContracts()
    {
        var wrong = new List<string>();
        int rows = 0;
        foreach (JsonElement row in UndoContract.Undo.GetProperty("keptPlaceSweepCases").EnumerateArray())
        {
            rows++;
            bool expected = row.GetProperty("expect").GetProperty("removed").GetBoolean();
            bool removed = Replay(row.GetProperty("given"));
            if (removed != expected) wrong.Add($"{row.GetProperty("why").GetString()} (removed: {removed})");
        }
        Assert.Equal(14, rows);
        Assert.Empty(wrong);
    }

    // ---- The prune ------------------------------------------------------------

    /// <summary>(2) A folder left by a Quit Anyway (no step, its process gone) is gone at the next start; nothing else in the held place is touched.</summary>
    [Fact]
    public void AFolderLeftByAQuitAnywayIsGoneAtTheNextStart()
    {
        UndoScribe scribe = NewScribe();
        string leftover = MakeKeptFolder(scribe, AGonePidsName);
        string named = MakeKeptFolder(scribe, AnotherStepsName);
        string notADeploys = MakeKeptFolder(scribe, "step-6f1c2a9e");
        string aZip = Path.Combine(HeldPlace(scribe), "deploy-held.zip");
        File.WriteAllText(aZip, "zip");
        StepNaming(scribe, 1, AnotherStepsName);
        scribe.Prune();
        Assert.False(Directory.Exists(leftover), "the Quit Anyway leftover stayed");
        Assert.True(Directory.Exists(named));
        Assert.True(Directory.Exists(notADeploys));
        Assert.True(File.Exists(aZip));
        Assert.True(Directory.Exists(HeldPlace(scribe)), "the held place itself stays");
        Assert.DoesNotContain(UndoDeployRecord.RemovingAKeptFolder, TrailText());
    }

    /// <summary>
    /// A leftover holding a read-only file is still removed, and the trail
    /// gets no error line (the review of batch 7, LOW 1): the read-only marks
    /// are cleared first, as the step's own prune does.
    /// </summary>
    [Fact]
    public void ALeftoverHoldingAReadOnlyFileIsStillRemoved()
    {
        UndoScribe scribe = NewScribe();
        string leftover = MakeKeptFolder(scribe, AGonePidsName);
        string inner = Path.Combine(leftover, "media");
        Directory.CreateDirectory(inner);
        string readOnly = Path.Combine(inner, "photo.png");
        File.WriteAllText(readOnly, "png");
        File.SetAttributes(readOnly, FileAttributes.ReadOnly);
        string readOnlyPage = Path.Combine(leftover, "Day 1.html");
        File.SetAttributes(readOnlyPage, FileAttributes.ReadOnly);
        MakeKeptFolder(scribe, AnotherStepsName);
        StepNaming(scribe, 1, AnotherStepsName);
        try
        {
            scribe.Prune();
            Assert.False(Directory.Exists(leftover), "the leftover with a read-only file stayed");
            Assert.DoesNotContain(UndoDeployRecord.RemovingAKeptFolder, TrailText());
        }
        finally
        {
            // Both cleared, so a failed run leaves no folder in temp (the review of #1112, L3).
            if (File.Exists(readOnly)) File.SetAttributes(readOnly, FileAttributes.Normal);
            if (File.Exists(readOnlyPage)) File.SetAttributes(readOnlyPage, FileAttributes.Normal);
        }
    }

    /// <summary>
    /// A kept folder no recorded op names, holding a read-only file, is
    /// removed by <see cref="UndoDeployRecord.RemoveKeptPlaces"/> with no
    /// error noted: the marks are cleared first (the review of #1112, L2).
    /// </summary>
    [Fact]
    public void AKeptFolderNoOpNamesHoldingAReadOnlyFileIsRemoved()
    {
        string kept = Path.Combine(_site, ".plantoir-undo-held", AGonePidsName);
        Directory.CreateDirectory(Path.Combine(kept, "media"));
        string readOnly = Path.Combine(kept, "media", "photo.png");
        File.WriteAllText(readOnly, "png");
        File.SetAttributes(readOnly, FileAttributes.ReadOnly);
        var notes = new List<string>();
        try
        {
            UndoDeployLeg leg = new("folder", "a folder", Succeeded: true, ReplacedLine: null, KeptPlace: kept);
            UndoDeployRecord.RemoveKeptPlaces([leg], new HashSet<string>(), notes.Add);
            Assert.False(Directory.Exists(kept), "the kept folder with a read-only file stayed");
            Assert.Empty(notes);
        }
        finally
        {
            if (File.Exists(readOnly)) File.SetAttributes(readOnly, FileAttributes.Normal);
        }
    }

    /// <summary>(3) A folder of a process running on this computer (a deploy under way) is kept, asked of the real process table.</summary>
    [Fact]
    public void ARunningDeploysFolderIsKept()
    {
        UndoScribe scribe = NewScribe(realProcesses: true);
        string running = MakeKeptFolder(scribe, Path.GetFileName(UndoDeployRecord.NewKeptPlace(scribe.FolderPath("A"))));
        MakeKeptFolder(scribe, AnotherStepsName);
        StepNaming(scribe, 1, AnotherStepsName);
        scribe.Prune();
        Assert.True(Directory.Exists(running), "a running deploy's kept folder was removed");
    }

    /// <summary>(4) A folder a step on the list names is kept, though its process is gone, whatever the case of its name in the step.</summary>
    [Fact]
    public void AFolderAStepNamesIsKept()
    {
        UndoScribe scribe = NewScribe();
        string named = MakeKeptFolder(scribe, AGonePidsName);
        StepNaming(scribe, 1, AGonePidsName.ToUpperInvariant().Replace("DEPLOY-", "deploy-"));
        scribe.Prune();
        Assert.True(Directory.Exists(named), "a folder a step names was removed");
    }

    /// <summary>(5) A folder a step left in flight names is kept (a refused put-back, the teacher's old page only in the held place).</summary>
    [Fact]
    public void AFolderAnInFlightStepNamesIsKept()
    {
        UndoScribe scribe = NewScribe();
        string named = MakeKeptFolder(scribe, AGonePidsName);
        StepNaming(scribe, 1, AGonePidsName, applied: false, pid: Environment.ProcessId);
        scribe.Prune();
        Assert.True(scribe.Fold().Steps[1].IsInFlight, "the step is no longer in flight");
        Assert.True(Directory.Exists(named), "a folder an in-flight step names was removed");
        Assert.Contains(AGonePidsName, UndoKeptPlaceSweep.KeptFolderNames(scribe.Fold()));
    }

    /// <summary>(6) The sweep runs at the first prune of a working folder in a process, and at no later one.</summary>
    [Fact]
    public void TheSweepRunsOncePerWorkingFolder()
    {
        UndoScribe scribe = NewScribe();
        string first = MakeKeptFolder(scribe, AGonePidsName);
        MakeKeptFolder(scribe, AnotherStepsName);
        StepNaming(scribe, 1, AnotherStepsName);
        scribe.Prune();
        Assert.False(Directory.Exists(first), "the sweep did not run at the first prune");
        string second = MakeKeptFolder(scribe, AGonePidsName);
        scribe.Prune();
        Assert.True(Directory.Exists(second), "the sweep ran at a second prune");
        UndoScribe another = NewScribe();
        string ofAnother = MakeKeptFolder(another, AGonePidsName);
        MakeKeptFolder(another, AnotherStepsName);
        StepNaming(another, 1, AnotherStepsName);
        another.Prune();
        Assert.False(Directory.Exists(ofAnother), "another working folder's first prune did not sweep");
    }

    /// <summary>(6b) The sweep runs only after recovery, in the same hold: a prune with no recovery is refused and sweeps nothing.</summary>
    [Fact]
    public void TheSweepNeverRunsBeforeRecovery()
    {
        UndoScribe scribe = NewScribe();
        string leftover = MakeKeptFolder(scribe, AGonePidsName);
        MakeKeptFolder(scribe, AnotherStepsName);
        StepNaming(scribe, 1, AnotherStepsName);
        scribe.Journal.WithLock(writer => Assert.Throws<InvalidOperationException>(() => scribe.Journal.Prune(writer)));
        Assert.True(Directory.Exists(leftover), "the sweep ran before recovery");
        scribe.Prune();
        Assert.False(Directory.Exists(leftover), "the first prune after recovery did not sweep");
    }

    /// <summary>(7) While the list holds a line this version cannot read, nothing is swept: that line may name the folder.</summary>
    [Fact]
    public void ALineThatCannotBeReadStopsTheSweep()
    {
        UndoScribe scribe = NewScribe();
        string leftover = MakeKeptFolder(scribe, AGonePidsName);
        MakeKeptFolder(scribe, AnotherStepsName);
        StepNaming(scribe, 1, AnotherStepsName);
        scribe.AppendRaw("{\"seq\":2,\"event\":\"somethingNoReaderKnows\",\"v\":1}");
        Assert.NotEmpty(scribe.Fold().Barriers);
        scribe.Prune();
        Assert.True(Directory.Exists(leftover), "a folder was swept while a line could not be read");
    }

    /// <summary>(7b) While the list holds a step this version cannot read, nothing is swept: that step may name the folder (the review of batch 7, LOW 2).</summary>
    [Fact]
    public void AStepThatCannotBeReadStopsTheSweep()
    {
        UndoScribe scribe = NewScribe();
        string leftover = MakeKeptFolder(scribe, AGonePidsName);
        MakeKeptFolder(scribe, AnotherStepsName);
        StepNaming(scribe, 1, AnotherStepsName);
        scribe.Append(scribe.BeginLine(2, new JsonArray(new JsonObject { ["kind"] = "aKindNoReaderKnows" }), "A"));
        UndoFolded folded = scribe.Fold();
        Assert.Empty(folded.Barriers);
        Assert.False(folded.Steps[2].Readable, "the step was read");
        scribe.Prune();
        Assert.True(Directory.Exists(leftover), "a folder was swept while a step could not be read");
    }

    /// <summary>(8) A scheduled run's kept folder (its process gone by the next start) stays while its step is listed, and goes when no step names it.</summary>
    [Fact]
    public void AScheduledRunsFolderStaysWhileItsStepIsListedAndGoesWhenNoneNamesIt()
    {
        UndoScribe listed = NewScribe();
        string kept = MakeKeptFolder(listed, AGonePidsName);
        StepNaming(listed, 1, AGonePidsName, pid: UndoScribe.AProcessThatIsGone);
        listed.Prune();
        Assert.True(Directory.Exists(kept), "a scheduled run's listed kept folder was removed");

        UndoScribe unnamed = NewScribe();
        string left = MakeKeptFolder(unnamed, AGonePidsName);
        MakeKeptFolder(unnamed, AnotherStepsName);
        StepNaming(unnamed, 1, AnotherStepsName, pid: UndoScribe.AProcessThatIsGone);
        unnamed.Prune();
        Assert.False(Directory.Exists(left), "a scheduled run's kept folder no step names stayed");
    }

    // ---- The name ------------------------------------------------------------

    /// <summary>(9) A new kept place carries this process's id: deploy-&lt;pid&gt;-&lt;uuid&gt;.</summary>
    [Fact]
    public void ANewKeptPlaceNamesItsProcess()
    {
        string name = Path.GetFileName(UndoDeployRecord.NewKeptPlace(_site));
        string start = UndoDeployRecord.KeptFolderPrefix + Environment.ProcessId + "-";
        Assert.StartsWith(start, name, StringComparison.Ordinal);
        Assert.True(Guid.TryParseExact(name[start.Length..], "D", out _), "the rest of the name is not a UUID");
        Assert.Equal((UndoKeptPlaceSweep.NameReading.Process, Environment.ProcessId), UndoKeptPlaceSweep.Reading(name));
    }

    // ---- A folder that cannot be removed -----------------------------------------

    /// <summary>(10) A folder in use is left, the trail says so as the run's own removal does, and the prune goes on.</summary>
    [Fact]
    public void AFolderInUseIsLeftAndTheTrailSaysSo()
    {
        UndoScribe scribe = NewScribe();
        string inUse = MakeKeptFolder(scribe, AGonePidsName);
        MakeKeptFolder(scribe, AnotherStepsName);
        StepNaming(scribe, 1, AnotherStepsName);
        using (new FileStream(Path.Combine(inUse, "Day 1.html"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            scribe.Prune();
        }
        Assert.True(Directory.Exists(inUse), "a folder in use was removed");
        string words = ActivityTrail.ActionMetAnErrorWords(UndoRecovery.RecordingAChange, UndoDeployRecord.RemovingAKeptFolder,
            UndoDeployOffer.DeployActionKey, "x", "The folder is left as it was.");
        Assert.Contains(words[..words.IndexOf(UndoDeployRecord.RemovingAKeptFolder, StringComparison.Ordinal)], TrailText());
        Assert.Contains(UndoDeployRecord.RemovingAKeptFolder, TrailText());
    }
}
