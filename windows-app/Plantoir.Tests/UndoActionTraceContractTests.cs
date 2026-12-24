using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// <c>contracts/undo-traces.json</c> → <c>actionTraces</c> (#899 W7a): the
/// daily page actions' traces, made from the Mac's recorded steps
/// (<c>undo-action-steps.json</c>), replayed through the REAL door as
/// <c>actionNote</c> says. Each starts in an empty working folder with an
/// empty list, every file the recorded step names written from its
/// <c>before</c>; an <c>action</c> call makes the recorded step through
/// <see cref="UndoDoor.Perform(UndoStepDraft)"/> (each file's before and
/// after, its ops worked out by the door's own rule, then the recompute ops)
/// and must come to <c>expect</c> with the op kinds <c>ops</c> in order;
/// undo, redo, hand edits by <c>path</c> and notes as in the seeded traces;
/// <c>afterUndoingAll</c> and <c>final</c> by path. The front page is
/// re-derived as the app does (<see cref="UndoSectionFrontPage"/>: a course
/// with no settings is left alone). A recorded step with <c>members</c> is
/// made as its recorded <c>editJSON</c> ops (#899 W8-11); one with
/// <c>trees</c> is made by its Windows action, each folder hashed by its
/// listing (#899 W8-13); one with <c>folderMoves</c> is made by its Windows
/// action, each folder laid at its <c>from</c> as its listing, no carried
/// page's before written at its new place, and each folder and its pages
/// hashed at both places (#899 W8b-16); one with <c>moves</c> is held by name
/// in the ledger.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoActionTraceContractTests
{
    // ---- Functions -----------------------------------------------------------------

    public static IEnumerable<object[]> ActionTraces() =>
        UndoContract.Traces.RootElement.GetProperty("actionTraces").EnumerateArray()
            .Select(trace => new object[] { trace.GetProperty("name").GetString()! });

    private static readonly Lazy<JsonDocument> StepsDocument =
        new(() => JsonDocument.Parse(File.ReadAllText(ContractLoader.GetContractPath("undo-action-steps.json"))));

    [Fact]
    public void TheContractHoldsTheActionTraces() =>
        Assert.True(ActionTraces().Count() >= 120);

    /// <summary>Every action trace held open by name is one the contract still has.</summary>
    [Fact]
    public void EveryHeldActionTraceIsStillInTheContract() =>
        NamedGapLedger.StillNamed(NamedGapLedger.UndoActionTraces, ActionTraces().Select(row => (string)row[0]));

    /// <summary>Every action trace, every call; a held one must still stop at its step.</summary>
    [Theory]
    [MemberData(nameof(ActionTraces))]
    public void EveryCallOfEveryActionTrace(string name)
    {
        if (NamedGapLedger.Holding(NamedGapLedger.UndoActionTraces, name) is { } held)
        {
            NamedGapLedger.HeldCaseStillStopsAtItsGap(held, () => ReplayTheActionTrace(name), "a step this replay does not make", "named ");
            return;
        }
        ReplayTheActionTrace(name);
    }

    /// <summary>
    /// The part of a recorded step this replay stops at by name, before any
    /// door is asked, or null. The rollover's moves always (W7c).
    /// </summary>
    internal static string? WhatThisReplayDoesNotMake(JsonElement recorded, bool byTheWindowsAction)
    {
        // A file's own move, a moveApart among them (#949 S7a), is made only
        // by its step's Windows action (the unit-word rename's, #899 Win-17;
        // the rollover's once S7b converts it): a recorded move no Windows
        // action makes stops here by name.
        if (recorded.TryGetProperty("moves", out _) && !byTheWindowsAction) return "moves";
        // A step with folderMoves, members or trees is made only by its
        // Windows action (#899 W8-11 to 13, W8b-16; W8-11 to 13 review 1,
        // LOW 4): the recorded-step draft writes whole files, moves no folder
        // and makes none, so such a step that is not converted stops here by
        // name, never at the final hashes. Rename folder's steps hold members
        // AND folderMoves: folderMoves is named first.
        // An external op (a deploy set for later, set again and cancelled) is
        // made by no recorded-step draft either, so a step holding one that is
        // not converted stops by name too, after the three above.
        foreach (string onlyByTheAction in new[] { "folderMoves", "members", "trees", "externals" })
        {
            if (!byTheWindowsAction && recorded.TryGetProperty(onlyByTheAction, out _)) return onlyByTheAction;
        }
        return null;
    }

    /// <summary>
    /// A recorded step with folderMoves is made only by its Windows action
    /// (#899 W8b-16): the recorded-step draft cannot move a folder, so such a
    /// step that no Windows action makes stops by name at folderMoves, never
    /// later at members or at the final hashes; one the Windows action makes
    /// goes through. The rollover's moves stop it either way (W7c).
    /// </summary>
    [Fact]
    public void AStepWithFolderMovesStopsByNameUnlessItsWindowsActionMakesIt()
    {
        int withFolderMoves = 0;
        foreach (JsonElement recorded in StepsDocument.Value.RootElement.GetProperty("steps").EnumerateArray())
        {
            string stepName = recorded.GetProperty("name").GetString()!;
            if (recorded.TryGetProperty("moves", out _))
            {
                Assert.Equal("moves", WhatThisReplayDoesNotMake(recorded, byTheWindowsAction: false));
                continue;
            }
            if (!recorded.TryGetProperty("folderMoves", out _)) continue;
            withFolderMoves++;
            Assert.True(WhatThisReplayDoesNotMake(recorded, byTheWindowsAction: false) == "folderMoves", $"{stepName}: not stopped by folderMoves");
            Assert.True(WhatThisReplayDoesNotMake(recorded, byTheWindowsAction: true) is null, $"{stepName}: stopped although its Windows action makes it");
        }
        Assert.True(withFolderMoves >= 2, $"{withFolderMoves} recorded steps hold folderMoves");
    }

    private static JsonElement RecordedStep(string stepName) =>
        StepsDocument.Value.RootElement.GetProperty("steps").EnumerateArray()
            .Single(candidate => candidate.GetProperty("name").GetString() == stepName);

    private static byte[]? Bytes(JsonElement text) =>
        text.ValueKind == JsonValueKind.Null ? null : new UTF8Encoding(false).GetBytes(text.GetString()!);

    private static void ReplayTheActionTrace(string name)
    {
        JsonElement trace = UndoContract.Traces.RootElement.GetProperty("actionTraces").EnumerateArray()
            .Single(candidate => candidate.GetProperty("name").GetString() == name);
        JsonElement recorded = RecordedStep(trace.GetProperty("step").GetString()!);
        string stepName = recorded.GetProperty("name").GetString()!;
        bool byTheWindowsAction = WindowsActionsOnTheMacFixture.Converted.Contains(stepName);
        if (WhatThisReplayDoesNotMake(recorded, byTheWindowsAction) is { } unmade)
            Assert.Fail($"{name}: a step this replay does not make yet ({unmade})");

        using var scribe = new UndoScribe();
        var files = recorded.GetProperty("files").EnumerateArray().ToList();
        var paths = new List<string>();
        // Each folder a step moves is laid at its from as its listing holds it
        // (U4b2-12, #899 W8b-16), and hashed at both places: the folder by its
        // listing, and every page of its listing at the old place and the new.
        var movedTo = new List<string>();
        if (recorded.TryGetProperty("folderMoves", out JsonElement layFolderMoves))
        {
            foreach (JsonElement moved in layFolderMoves.EnumerateArray())
            {
                string from = moved.GetProperty("from").GetString()!;
                string to = moved.GetProperty("to").GetString()!;
                movedTo.Add(to);
                Directory.CreateDirectory(scribe.FullPath("A", from));
                foreach (JsonElement folder in moved.GetProperty("folders").EnumerateArray())
                    Directory.CreateDirectory(scribe.FullPath("A", from + "/" + folder.GetString()));
                paths.Add(from);
                paths.Add(to);
                foreach (JsonProperty page in moved.GetProperty("files").EnumerateObject())
                {
                    scribe.WritePage("A", from + "/" + page.Name, new UTF8Encoding(false).GetBytes(page.Value.GetString()!));
                    paths.Add(from + "/" + page.Name);
                    paths.Add(to + "/" + page.Name);
                }
            }
        }
        // Each file a step moves (the unit-word rename, #899 Win-17, as the
        // mac's make_undo_traces.py files_step and carried_by_a_file_move):
        // laid only at its from, as the move holds it, and hashed at both
        // places; a recorded file at a move's to is carried, never laid there.
        if (recorded.TryGetProperty("moves", out JsonElement layFileMoves))
        {
            foreach (JsonElement moved in layFileMoves.EnumerateArray())
            {
                string from = moved.GetProperty("from").GetString()!;
                string to = moved.GetProperty("to").GetString()!;
                movedTo.Add(to);
                scribe.WritePage("A", from, Bytes(moved.GetProperty("content")));
                paths.Add(from);
                paths.Add(to);
            }
        }
        foreach (JsonElement file in files)
        {
            string path = file.GetProperty("path").GetString()!;
            if (!paths.Contains(path)) paths.Add(path);
            // A page inside a folder move's to is carried: its before is
            // already in the listing at the old place, never written at the new.
            bool carried = false;
            foreach (string to in movedTo)
            {
                if (UndoOp.PartInside(to, path) is not null) carried = true;
            }
            if (!carried) scribe.WritePage("A", path, Bytes(file.GetProperty("before")));
        }
        // Each folder a step makes is judged by its path, hashed by its
        // listing, and absent before the action (#899 W8-13).
        if (recorded.TryGetProperty("trees", out JsonElement trees))
        {
            foreach (JsonElement tree in trees.EnumerateArray()) paths.Add(tree.GetProperty("path").GetString()!);
        }
        // A converted step's action is the REAL Windows action on the mac's
        // fixture (#899 W7b1), so each trace judges what Windows wrote; the
        // rest still make the recorded step's draft through the door.
        if (byTheWindowsAction) WindowsActionsOnTheMacFixture.Lay(scribe.FullPath("A", ""), recorded);
        // A step with externals: its schedules on the stand-in scheduler, in
        // Windows' own form, outside the working folder (#899 Win-29).
        string? schedulerRoot = byTheWindowsAction && recorded.TryGetProperty("externals", out _)
            ? RunOwnedTempFolders.Create("plantoir-trace-scheduler-") : null;
        using FakeScheduler? scheduler = schedulerRoot is null ? null : new FakeScheduler(schedulerRoot);
        // Task Scheduler gives back its own form of a definition (#949 S6c).
        if (scheduler is not null) scheduler.Normalises = UndoDeployLaterStepTests.AsTaskSchedulerGivesItBack;
        // Each schedule the step itself sets, as Task Scheduler gave it back (#949 S6c).
        var setByTheStep = new Dictionary<string, string>(StringComparer.Ordinal);
        Dictionary<string, string> laid = scheduler is not null
            ? WindowsActionsOnTheMacFixture.LayTheSchedules(scheduler, scribe.FullPath("A", ""), recorded)
            : new Dictionary<string, string>();
        // A step whose bytes are Windows' own, measured (#899 W7b2-10, review 1
        // L2), keyed by the dictionaries so that every entry a later piece adds
        // is covered: each state the trace names by the mac's hash is judged on
        // the hash of what Windows itself wrote for that state.
        var measured = new MeasuredStates(stepName, recorded, scribe);
        var calls = trace.GetProperty("calls").EnumerateArray().ToList();
        int closingRedos = 0;
        for (int index = calls.Count - 1; index >= 0 && calls[index].GetProperty("call").GetString() == "redo"; index--) closingRedos++;
        int lastUndoOfTheClosingRun = calls.Count - closingRedos - 1;
        Dictionary<string, string?>? afterUndoingAll = null;
        // A step with schedules is undone and redone on the stand-in
        // scheduler itself, through Windows' own places (review M1).
        IUndoExternalPlaces? externalPlaces = scheduler is null ? null : new UndoAppExternalPlaces();
        UndoDoor Door() => scribe.Door(maintainers: new UndoSectionFrontPage(), places: externalPlaces);

        for (int index = 0; index < calls.Count; index++)
        {
            JsonElement call = calls[index];
            string where = $"{name}, call {index + 1} ({call.GetProperty("call").GetString()})";
            switch (call.GetProperty("call").GetString())
            {
                case "action":
                {
                    (string Word, long? Seq) made;
                    if (byTheWindowsAction)
                    {
                        var workspace = new Plantoir.Core.Assist.AssistWorkspace(scribe.FullPath("A", ""), new FakeLauncher())
                        {
                            Surface = WindowsActionsOnTheMacFixture.SurfaceFor(recorded.GetProperty("madeBy").GetString()!),
                            UndoList = new UndoForThisProcess(scribe.JournalFolder, null, scribe.Clock),
                            UndoDoorOfATest = Door(),
                        };
                        measured.BeforeTheAction();
                        string answered = WindowsActionsOnTheMacFixture.Run(stepName, workspace);
                        made = NewestClosing(scribe);
                        Assert.True(made.Word != "", $"{where}: the Windows action made no step: {answered}");
                        measured.AfterTheAction(where);
                        // Each external op through the one helper the step
                        // replay uses too (#899 Win-29).
                        var recordedExternals = new List<JsonElement>();
                        if (recorded.TryGetProperty("externals", out JsonElement externals))
                        {
                            foreach (JsonElement external in externals.EnumerateArray()) recordedExternals.Add(external);
                        }
                        List<JsonObject> externalOps = LastBeginsExternals(scribe);
                        Assert.True(recordedExternals.Count == externalOps.Count, $"{where}: {externalOps.Count} external ops");
                        for (int external = 0; external < externalOps.Count; external++)
                            WindowsActionsOnTheMacFixture.MatchTheExternal(where, recordedExternals[external], externalOps[external], scribe.FullPath("A", ""), laid, setByTheStep);
                        // The action removed each schedule it records (review
                        // M1) and holds each it sets (#949 S6c).
                        WindowsActionsOnTheMacFixture.TheSchedulesAre(where, laid, heldAsLaid: false, setByTheStep);
                    }
                    else
                    {
                        UndoOutcome outcome = Door().Perform(Draft(scribe, recorded));
                        made = (outcome.Word, outcome.Seq);
                    }
                    Assert.True(call.GetProperty("expect").GetString() == made.Word, $"{where}: came to {made.Word}");
                    if (call.TryGetProperty("seq", out JsonElement seq)) Assert.True(seq.GetInt64() == made.Seq, where);
                    var expected = call.GetProperty("ops").EnumerateArray().Select(op => op.GetString()!).ToList();
                    if (measured.OwnFile is { } ownOp)
                    {
                        // Among the files' ops, as the step makes them: after
                        // the last file op, so before a move that carries no
                        // edit (#949 S7b1, rollOverKeepingTheWebsite); with no
                        // file op, before the first recompute.
                        var fileKinds = new HashSet<string> { UndoOp.EditLine, UndoOp.WriteFile, UndoOp.EditJson, UndoOp.ReplaceText };
                        int lastFileOp = expected.FindLastIndex(kind => fileKinds.Contains(kind));
                        int firstRecompute = expected.IndexOf(UndoOp.Recompute);
                        int at = lastFileOp >= 0 ? lastFileOp + 1 : firstRecompute < 0 ? expected.Count : firstRecompute;
                        expected.Insert(at, ownOp.Op);
                    }
                    Assert.True(expected.SequenceEqual(LastBeginsOpKinds(scribe)),
                                $"{where}: ops {string.Join(",", LastBeginsOpKinds(scribe))}");
                    // The files' ops in the order the step recorded them, as the
                    // mac's door takes them: an Undo checks them newest first,
                    // so this order decides which page a refusal names first.
                    var recordedOrder = new List<string>();
                    foreach (JsonElement file in files)
                    {
                        if (file.GetProperty("before").ToString() == file.GetProperty("after").ToString()
                            && file.GetProperty("before").ValueKind == file.GetProperty("after").ValueKind) continue;
                        recordedOrder.Add(file.GetProperty("path").GetString()!);
                    }
                    if (measured.OwnFile is { } ownPath) recordedOrder.Add(ownPath.Path);
                    if (recorded.TryGetProperty("trees", out JsonElement madeTrees))
                    {
                        foreach (JsonElement tree in madeTrees.EnumerateArray()) recordedOrder.Add(tree.GetProperty("path").GetString()!);
                    }
                    Assert.True(recordedOrder.SequenceEqual(LastBeginsFilePaths(scribe)),
                                $"{where}: files in the order {string.Join(" | ", LastBeginsFilePaths(scribe))}");
                    // Each folder moved whole, by its from, to and listing's
                    // hash, in the recorded order (#899 W8b-16).
                    var recordedFolderMoves = new List<string>();
                    if (recorded.TryGetProperty("folderMoves", out JsonElement madeFolderMoves))
                    {
                        foreach (JsonElement moved in madeFolderMoves.EnumerateArray())
                            recordedFolderMoves.Add(moved.GetProperty("from").GetString() + " -> " + moved.GetProperty("to").GetString()
                                                    + " " + moved.GetProperty("listingSha").GetString());
                    }
                    Assert.True(recordedFolderMoves.SequenceEqual(LastBeginsFolderMoves(scribe)),
                                $"{where}: folders moved {string.Join(" | ", LastBeginsFolderMoves(scribe))}");
                    // Each file moved by its own move (the unit-word rename,
                    // #899 Win-17; review LOW 4): its from, to and the hash of
                    // the bytes it carries, in the recorded order.
                    var recordedFileMoves = new List<string>();
                    if (recorded.TryGetProperty("moves", out JsonElement madeFileMoves))
                    {
                        foreach (JsonElement moved in madeFileMoves.EnumerateArray())
                        {
                            bool apart = moved.TryGetProperty("standsApart", out JsonElement standsApart) && standsApart.ValueKind == JsonValueKind.True;
                            recordedFileMoves.Add((apart ? UndoOp.MoveApart : UndoOp.Move) + " " + moved.GetProperty("from").GetString() + " -> " + moved.GetProperty("to").GetString()
                                                  + " " + UndoCheck.Sha(Bytes(moved.GetProperty("content"))!));
                        }
                    }
                    Assert.True(recordedFileMoves.SequenceEqual(LastBeginsFileMoves(scribe)),
                                $"{where}: files moved {string.Join(" | ", LastBeginsFileMoves(scribe))}");
                    break;
                }
                case "undo":
                case "redo":
                {
                    bool undo = call.GetProperty("call").GetString() == "undo";
                    UndoOutcome outcome = undo ? Door().Undo() : Door().Redo();
                    measured.AfterUndoOrRedo(outcome.Word);
                    // The schedules the step removed: back as laid, byte for
                    // byte, after its Undo; gone again after its Redo (review M1).
                    if (outcome.Kind == UndoOutcomeKind.Undone || outcome.Kind == UndoOutcomeKind.Redone)
                        WindowsActionsOnTheMacFixture.TheSchedulesAre(where, laid, heldAsLaid: outcome.Kind == UndoOutcomeKind.Undone, setByTheStep);
                    Assert.True(call.GetProperty("expect").GetString() == outcome.Word, $"{where}: came to {outcome.Word}");
                    if (call.TryGetProperty("seq", out JsonElement seq)) Assert.True(seq.GetInt64() == outcome.Seq, where);
                    // Each website record left apart, a deploy's new one in
                    // its place (#949 S7b2a, action-124 and 125).
                    if (call.TryGetProperty("leftApart", out JsonElement leftApart))
                    {
                        var namedApart = new List<string>();
                        foreach (JsonElement place in leftApart.EnumerateArray()) namedApart.Add(place.GetString()!);
                        Assert.True(namedApart.Order(StringComparer.Ordinal).SequenceEqual(outcome.LeftApart.Order(StringComparer.Ordinal)),
                                    $"{where}: left apart {string.Join(" | ", outcome.LeftApart)}");
                    }
                    if (outcome.Word == "changedSince")
                    {
                        Assert.True(call.GetProperty("path").GetString() == outcome.Refusal?.Path, $"{where}: named {outcome.Refusal?.Path}");
                        Assert.True(call.GetProperty("others").GetInt32() == (outcome.Refusal?.Others ?? 0), where);
                        Assert.True(call.TryGetProperty(undo ? "clearedTheList" : "droppedTheRedo", out JsonElement flag) && flag.GetBoolean(), where);
                    }
                    break;
                }
                case "handEdit":
                {
                    string path = call.GetProperty("path").GetString()!;
                    string kind = call.GetProperty("kind").GetString()!;
                    if (kind == "deletePage" && Directory.Exists(scribe.FullPath("A", path)))
                    {
                        // A folder the step made, removed by hand (#899 W8-13);
                        // a reference course's pages are unlocked first (#823).
                        Plantoir.Core.Models.ReferenceLock.Unlock(scribe.FullPath("A", path));
                        Directory.Delete(scribe.FullPath("A", path), recursive: true);
                        break;
                    }
                    if (scribe.Page("A", path) is null) break;
                    if (kind == "deletePage")
                    {
                        scribe.WritePage("A", path, null);
                        break;
                    }
                    string? text = scribe.Page("A", path) is { } bytes ? UndoCheck.DecodeStrictly(bytes) : null;
                    string? edited = UndoTraceEdits.HandEdit(kind, text);
                    Assert.True(edited is not null, where + ": the trace's hand edit could not be made");
                    measured.HandEdited(where, kind, scribe.Page("A", path)!, Encoding.UTF8.GetBytes(edited!));
                    scribe.WritePage("A", path, Encoding.UTF8.GetBytes(edited!));
                    break;
                }
                case "deploy":
                    // A deploy after the rollover: a new website record where
                    // the old one stood, written outside any step (#949
                    // S7b2a, action-124 and 125).
                    scribe.WritePage("A", call.GetProperty("path").GetString()!,
                                     new UTF8Encoding(false).GetBytes(call.GetProperty("text").GetString()!));
                    break;
                case "note":
                    scribe.Note();
                    break;
                default:
                    Assert.Fail(where + ": a call this replay does not know");
                    break;
            }

            measured.TheOwnFileIsWhereTheStepLeftIt(where);
            UndoOffered offered = scribe.Offer();
            Assert.True(NullableSeq(call, "head") == offered.Head?.Seq, $"{where}: head {offered.Head?.Seq}");
            Assert.True(NullableSeq(call, "redo") == offered.Redo.Seq, $"{where}: redo {offered.Redo.Seq}");

            if (index == lastUndoOfTheClosingRun) afterUndoingAll = Hashes(scribe, paths);
        }

        Assert.Empty(scribe.StagedLeftovers("A"));
        Assert.NotNull(afterUndoingAll);
        AssertHashes(trace.GetProperty("afterUndoingAll"), afterUndoingAll!, name + " afterUndoingAll", measured);
        AssertHashes(trace.GetProperty("final"), Hashes(scribe, paths), name + " final", measured);
    }

    /// <summary>The recorded step as an action hands it to the door: each file's before and after, then its recompute ops.</summary>
    private static UndoStepDraft Draft(UndoScribe scribe, JsonElement recorded)
    {
        var changes = new List<UndoFileChange>();
        foreach (JsonElement file in recorded.GetProperty("files").EnumerateArray())
        {
            string path = file.GetProperty("path").GetString()!;
            changes.Add(new UndoFileChange(path, scribe.Page("A", path), Bytes(file.GetProperty("after"))));
        }
        var recomputes = new List<JsonObject>();
        foreach (JsonElement recompute in recorded.GetProperty("recomputes").EnumerateArray())
        {
            recomputes.Add(new JsonObject
            {
                ["kind"] = UndoOp.Recompute,
                ["maintainer"] = recompute.GetProperty("maintainer").GetString(),
                ["path"] = recompute.GetProperty("path").GetString(),
                ["section"] = recompute.GetProperty("section").GetInt64(),
            });
        }
        return new UndoStepDraft
        {
            ActionKey = recorded.GetProperty("action").GetString()!,
            ActionArguments = new Dictionary<string, string>(StringComparer.Ordinal) { ["pageCount"] = changes.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) },
            MadeBy = recorded.GetProperty("madeBy").GetString()!,
            WorkingFolder = scribe.FullPath("A", ""),
            Course = "ICS3U",
            Section = 1,
            Class = "A",
            Holds = "section",
            Changes = changes,
            Recomputes = recomputes,
        };
    }

    /// <summary>How the newest step on the list closed (its last line's event, <c>applied</c> when it went in) and its number; empty when the list holds no step.</summary>
    private static (string Word, long? Seq) NewestClosing(UndoScribe scribe)
    {
        JsonObject? last = null;
        foreach (string segment in Directory.EnumerateFiles(scribe.JournalFolder, "journal-*.jsonl").Order(StringComparer.Ordinal))
        {
            foreach (string line in File.ReadAllLines(segment))
            {
                if (JsonNode.Parse(line) is JsonObject read && read["seq"] is not null) last = read;
            }
        }
        return last is null ? ("", null) : ((string?)last["event"] ?? "", (long?)last["seq"]);
    }

    /// <summary>The external ops of the newest begin line on the list, in order (#899 Win-29).</summary>
    private static List<JsonObject> LastBeginsExternals(UndoScribe scribe)
    {
        JsonObject? last = null;
        foreach (string segment in Directory.EnumerateFiles(scribe.JournalFolder, "journal-*.jsonl").Order(StringComparer.Ordinal))
        {
            foreach (string line in File.ReadAllLines(segment))
            {
                if (JsonNode.Parse(line) is JsonObject read && (string?)read["event"] == "begin") last = read;
            }
        }
        var externals = new List<JsonObject>();
        if (last?["step"]?["ops"] is JsonArray ops)
        {
            foreach (JsonNode? op in ops)
            {
                if ((string?)op!["kind"] == UndoOp.External) externals.Add(op.AsObject());
            }
        }
        return externals;
    }

    /// <summary>The op kinds of the newest begin line on the list, in order.</summary>
    private static List<string> LastBeginsOpKinds(UndoScribe scribe)
    {
        JsonObject? last = null;
        foreach (string segment in Directory.EnumerateFiles(scribe.JournalFolder, "journal-*.jsonl").Order(StringComparer.Ordinal))
        {
            foreach (string line in File.ReadAllLines(segment))
            {
                if (JsonNode.Parse(line) is JsonObject read && (string?)read["event"] == "begin") last = read;
            }
        }
        var kinds = new List<string>();
        if (last?["step"]?["ops"] is JsonArray ops)
        {
            foreach (JsonNode? op in ops) kinds.Add((string)op!["kind"]!);
        }
        return kinds;
    }

    /// <summary>Each file the newest begin line's ops change, once, in the order its ops name them (recompute ops left out).</summary>
    private static List<string> LastBeginsFilePaths(UndoScribe scribe)
    {
        JsonObject? last = null;
        foreach (string segment in Directory.EnumerateFiles(scribe.JournalFolder, "journal-*.jsonl").Order(StringComparer.Ordinal))
        {
            foreach (string line in File.ReadAllLines(segment))
            {
                if (JsonNode.Parse(line) is JsonObject read && (string?)read["event"] == "begin") last = read;
            }
        }
        var paths = new List<string>();
        if (last?["step"]?["ops"] is JsonArray ops)
        {
            foreach (JsonNode? op in ops)
            {
                // A recompute names no file; a move, a moveApart among them
                // (#949 S7b2a), names its from and to (LastBeginsFolderMoves,
                // LastBeginsFileMoves).
                if ((string?)op!["kind"] is UndoOp.Recompute or UndoOp.Move or UndoOp.MoveApart or UndoOp.External) continue;
                string path = (string)op["path"]!;
                if (!paths.Contains(path)) paths.Add(path);
            }
        }
        return paths;
    }

    /// <summary>Each move op of the newest begin line, as its from, to and listing's hash, in order.</summary>
    private static List<string> LastBeginsFolderMoves(UndoScribe scribe)
    {
        JsonObject? last = null;
        foreach (string segment in Directory.EnumerateFiles(scribe.JournalFolder, "journal-*.jsonl").Order(StringComparer.Ordinal))
        {
            foreach (string line in File.ReadAllLines(segment))
            {
                if (JsonNode.Parse(line) is JsonObject read && (string?)read["event"] == "begin") last = read;
            }
        }
        var moves = new List<string>();
        if (last?["step"]?["ops"] is JsonArray ops)
        {
            foreach (JsonNode? op in ops)
            {
                // A file's own move (the unit-word rename's, #899 Win-17) is
                // compared by LastBeginsFileMoves.
                if ((string?)op!["kind"] != UndoOp.Move || op["sha"] is not null) continue;
                moves.Add((string)op["from"]! + " -> " + (string)op["to"]! + " " + (string?)op["listingSha"]);
            }
        }
        return moves;
    }

    /// <summary>Each file's own move op of the newest begin line (one with a <c>sha</c>), as its from, to and the hash of the bytes it carries, in order.</summary>
    private static List<string> LastBeginsFileMoves(UndoScribe scribe)
    {
        JsonObject? last = null;
        foreach (string segment in Directory.EnumerateFiles(scribe.JournalFolder, "journal-*.jsonl").Order(StringComparer.Ordinal))
        {
            foreach (string line in File.ReadAllLines(segment))
            {
                if (JsonNode.Parse(line) is JsonObject read && (string?)read["event"] == "begin") last = read;
            }
        }
        var moves = new List<string>();
        if (last?["step"]?["ops"] is JsonArray ops)
        {
            foreach (JsonNode? op in ops)
            {
                string? kind = (string?)op!["kind"];
                if (kind is not (UndoOp.Move or UndoOp.MoveApart) || op["sha"] is null) continue;
                moves.Add(kind + " " + (string)op["from"]! + " -> " + (string)op["to"]! + " " + (string)op["sha"]!);
            }
        }
        return moves;
    }

    private static Dictionary<string, string?> Hashes(UndoScribe scribe, IReadOnlyList<string> paths)
    {
        var hashes = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (string path in paths)
        {
            // A folder is hashed by its listing (undo-traces.json, U4b2-12).
            if (Directory.Exists(scribe.FullPath("A", path)))
            {
                hashes[path] = UndoTreeReading.Read(scribe.FullPath("A", path), UndoListingRule.EveryItem).ListingSha;
                continue;
            }
            byte[]? bytes = scribe.Page("A", path);
            hashes[path] = bytes is null ? null : UndoCheck.Sha(bytes);
        }
        return hashes;
    }

    private static void AssertHashes(JsonElement expected, Dictionary<string, string?> actual, string where, MeasuredStates measured)
    {
        foreach (JsonProperty page in expected.EnumerateObject())
        {
            string? want = page.Value.ValueKind == JsonValueKind.Null ? null : page.Value.GetString();
            want = measured.WindowsHashFor(want, $"{where}: {page.Name}");
            Assert.True(actual.ContainsKey(page.Name), $"{where}: {page.Name} is not a file of the step");
            Assert.True(want == actual[page.Name], $"{where}: {page.Name} is {actual[page.Name] ?? "absent"}, the trace's {want ?? "absent"}");
        }
    }

    private static long? NullableSeq(JsonElement element, string key) =>
        element.GetProperty(key).ValueKind == JsonValueKind.Null ? null : element.GetProperty(key).GetInt64();
}

/// <summary>
/// The states of a converted step whose bytes are Windows' own, measured
/// (<see cref="WindowsActionsOnTheMacFixture.WindowsOwnJson"/>,
/// <see cref="WindowsActionsOnTheMacFixture.WindowsOwnFileInTheStep"/>), so its
/// traces judge what Windows wrote (#899 W7b2-10, review 1 L2). Each state
/// the replay reaches (the before, what the action wrote, each hand edit) is
/// recorded twice: the hash of Windows' bytes, and the hash of the mac's
/// bytes for the same state (the recorded before and after, the trace's hand
/// edit made to them). A trace's expected hash is turned into Windows' hash
/// of that state, and the file is compared with that; never with the mac's
/// bytes. The one file more is judged on Windows' own bytes alone: what the
/// action wrote while the step is done, its before while it is undone. A
/// file that is not Windows' own JSON must be the mac's bytes after the
/// action, so its hashes pass through unchanged.
/// </summary>
internal sealed class MeasuredStates
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _stepName;
    private readonly JsonElement _recorded;
    private readonly UndoScribe _scribe;
    private readonly bool _ownJson;
    private readonly string[] _sameMembers = [];
    private readonly bool _ownJsonInAFolder;
    private readonly Dictionary<string, string> _windowsFolderOfMacFolder = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _windowsHashOfMacHash = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _macTextOfMacHash = new(StringComparer.Ordinal);
    private byte[]? _ownBefore;
    private byte[]? _ownAfter;
    private bool _stepIsDone;

    /// <summary>The one file more Windows' step holds, or null.</summary>
    internal (string Path, string Op, string Why)? OwnFile { get; }

    // ---- Computed properties -------------------------------------------------------

    private bool IsMeasured => _ownJson || _ownJsonInAFolder || OwnFile is not null;

    // ---- Initializer ---------------------------------------------------------------

    internal MeasuredStates(string stepName, JsonElement recorded, UndoScribe scribe)
    {
        _stepName = stepName;
        _recorded = recorded;
        _scribe = scribe;
        if (WindowsActionsOnTheMacFixture.WindowsOwnJson.TryGetValue(stepName, out var json))
        {
            _ownJson = true;
            _sameMembers = json.SameMembers;
        }
        _ownJsonInAFolder = WindowsActionsOnTheMacFixture.WindowsOwnJsonInTheFolderMade.ContainsKey(stepName);
        if (WindowsActionsOnTheMacFixture.WindowsOwnFileInTheStep.TryGetValue(stepName, out var own)) OwnFile = own;
    }

    // ---- Functions -----------------------------------------------------------------

    /// <summary>Records each file's before, as laid (the mac's bytes), and the one file more's before.</summary>
    internal void BeforeTheAction()
    {
        if (!IsMeasured) return;
        foreach (JsonElement file in _recorded.GetProperty("files").EnumerateArray())
        {
            byte[]? laid = _scribe.Page("A", file.GetProperty("path").GetString()!);
            byte[]? mac = WindowsActionsOnTheMacFixture.Bytes(file.GetProperty("before"));
            Assert.True(mac is null ? laid is null : laid is not null && mac.AsSpan().SequenceEqual(laid),
                        $"{_stepName}: the laid before is not the recorded before");
            if (mac is not null) Remember(mac, laid!);
        }
        if (OwnFile is { } own) _ownBefore = _scribe.Page("A", own.Path);
    }

    /// <summary>Records what Windows wrote for each file, checks the members that must be the mac's, and the one file more.</summary>
    internal void AfterTheAction(string where)
    {
        if (!IsMeasured) return;
        _stepIsDone = true;
        foreach (JsonElement file in _recorded.GetProperty("files").EnumerateArray())
        {
            string path = file.GetProperty("path").GetString()!;
            byte[]? written = _scribe.Page("A", path);
            byte[]? mac = WindowsActionsOnTheMacFixture.Bytes(file.GetProperty("after"));
            Assert.True((mac is null) == (written is null), $"{where}: {path} is {(written is null ? "absent" : "present")} where the mac's is not");
            if (mac is null) continue;
            if (_ownJson)
            {
                JsonNode macJson = JsonNode.Parse(mac)!;
                JsonNode windowsJson = JsonNode.Parse(written!)!;
                foreach (string member in _sameMembers)
                    Assert.True(JsonNode.DeepEquals(macJson[member], windowsJson[member]), $"{where}: {path}'s {member} is {windowsJson[member]?.ToJsonString()}, the mac's {macJson[member]?.ToJsonString()}");
            }
            else
            {
                Assert.True(mac.AsSpan().SequenceEqual(written), $"{where}: {path} is not the mac's after");
            }
            Remember(mac, written!);
        }
        if (_ownJsonInAFolder)
        {
            // A folder made that holds JSON of Windows' own (#823): checked
            // file by file, then its hash stands for the mac's of the same folder.
            foreach (JsonElement tree in _recorded.GetProperty("trees").EnumerateArray())
            {
                string path = tree.GetProperty("path").GetString()!;
                UndoTreeReading.Tree made = WindowsActionsOnTheMacFixture.TheFolderMadeIsTheRecordedOne(where, _stepName, _scribe.FullPath("A", path), tree);
                _windowsFolderOfMacFolder[RecordedListing(tree).Sha] = made.Listing.Sha;
            }
        }
        if (OwnFile is { } own)
        {
            _ownAfter = _scribe.Page("A", own.Path);
            Assert.True(_ownAfter is not null, $"{where}: the action wrote no {own.Path}");
            JsonNode writtenDown = JsonNode.Parse(_ownAfter!)!;
            Assert.StartsWith("block ", (string?)writtenDown["source"]);
        }
    }

    /// <summary>The recorded folder's own listing, whose hash is the one a trace names it by.</summary>
    private static UndoTreeListing RecordedListing(JsonElement tree)
    {
        var folders = new List<string>();
        foreach (JsonElement folder in tree.GetProperty("folders").EnumerateArray()) folders.Add(folder.GetString()!);
        var files = new List<(string Path, string Sha)>();
        foreach (JsonProperty file in tree.GetProperty("files").EnumerateObject())
            files.Add((file.Name, UndoCheck.Sha(new UTF8Encoding(false).GetBytes(file.Value.GetString()!))));
        return new UndoTreeListing(folders, files);
    }

    /// <summary>An Undo or a Redo that went in moves the one file more with the step.</summary>
    internal void AfterUndoOrRedo(string word)
    {
        if (word == "undone") _stepIsDone = false;
        else if (word == "redone") _stepIsDone = true;
    }

    /// <summary>The trace's hand edit made to the mac's bytes of the same state, recorded beside Windows' edited bytes.</summary>
    internal void HandEdited(string where, string kind, byte[] windowsBefore, byte[] windowsEdited)
    {
        if (!_ownJson) return;
        string windowsHash = UndoCheck.Sha(windowsBefore);
        string? macHash = null;
        foreach (KeyValuePair<string, string> pair in _windowsHashOfMacHash)
        {
            if (pair.Value == windowsHash) macHash = pair.Key;
        }
        Assert.True(macHash is not null, $"{where}: the page holds a state the mac's step never reached");
        string? macEdited = UndoTraceEdits.HandEdit(kind, _macTextOfMacHash[macHash!]);
        Assert.True(macEdited is not null, $"{where}: the trace's hand edit could not be made to the mac's bytes");
        Remember(Encoding.UTF8.GetBytes(macEdited!), windowsEdited);
    }

    /// <summary>One state: the mac's bytes and Windows' bytes for it.</summary>
    private void Remember(byte[] mac, byte[] windows)
    {
        string macHash = UndoCheck.Sha(mac);
        _windowsHashOfMacHash[macHash] = UndoCheck.Sha(windows);
        _macTextOfMacHash[macHash] = Encoding.UTF8.GetString(mac);
    }

    /// <summary>The one file more holds Windows' own after while the step is done, its own before while it is undone.</summary>
    internal void TheOwnFileIsWhereTheStepLeftIt(string where)
    {
        if (OwnFile is not { } own || _ownAfter is null) return;
        byte[]? want = _stepIsDone ? _ownAfter : _ownBefore;
        byte[]? have = _scribe.Page("A", own.Path);
        Assert.True(want is null ? have is null : have is not null && want.AsSpan().SequenceEqual(have),
                    $"{where}: {own.Path} is not what the step {(_stepIsDone ? "wrote" : "found")}");
    }

    /// <summary>
    /// Windows' hash of the state a trace names by the mac's hash. A file
    /// that is not Windows' own JSON was checked to be the mac's bytes after
    /// the action, so its hashes pass through unchanged: a line edit undone
    /// or redone over a hand edit makes a state no table could hold
    /// (action-062), and the mac's hash of it is Windows' own.
    /// </summary>
    internal string? WindowsHashFor(string? macHash, string where)
    {
        if (macHash is not null && _windowsFolderOfMacFolder.TryGetValue(macHash, out string? windowsFolder)) return windowsFolder;
        if (!_ownJson || macHash is null) return macHash;
        Assert.True(_windowsHashOfMacHash.TryGetValue(macHash, out string? windowsHash), $"{where}: the trace names a state Windows never reached");
        return windowsHash;
    }
}
