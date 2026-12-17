using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 S1 (the mac's u7-2, <c>UndoHeldByZipTests.swift</c>): a removeTree or
/// createTree may carry <c>heldBy {zip, identity, inZip}</c>, the folder's
/// files held by a zip Plantoir made inside the working folder and the list
/// keeping only its listing (<c>file-formats.json → undoJournal.opKinds.removeTree</c>).
/// Every row of <c>shared-rules.json → undo.heldByCases</c> is replayed here;
/// the rest pin the reading, the menu's identity-only answer and recovery.
/// Every step is made LIVE, in folders under the temporary folder only.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoHeldByZipTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Code = "TST1O";
    private const string PlacePath = "courses/TST1O";
    private const string ZipName = "TST1O_backup_2026-12-01_120000_assistant-section1.zip";
    private const string BackupsPath = "courses/_backups/TST1O/" + ZipName;
    private const string HeldPath = "courses/_backups/.plantoir-undo-held/" + ZipName;

    private static readonly Dictionary<string, byte[]> Pages = new(StringComparer.Ordinal)
    {
        ["section1/Day 1.md"] = Encoding.UTF8.GetBytes("# Day 1\n\nLoops.\n"),
        ["section1/Day 2.md"] = Encoding.UTF8.GetBytes("# Day 2\n\nLists.\n"),
    };

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-held-by-");
    private readonly UndoTestClock _clock = new(new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero));

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    /// <summary>One working folder, its list and its zip, for one case.</summary>
    private sealed class Fixture
    {
        internal required string Folder { get; init; }
        internal required string ListFolder { get; init; }
        internal required UndoTestClock Clock { get; init; }
        internal string ZipRelative { get; set; } = BackupsPath;

        internal string Place => UndoTreeReading.Under(Folder, PlacePath);
        internal string Zip => UndoDoor.FullPath(Folder, ZipRelative);

        internal UndoJournal Journal(bool everyProcessIsGone = false) =>
            new(ListFolder, Clock, process => !everyProcessIsGone && process is not null && process.Pid == Environment.ProcessId,
                step => UndoJournalChecks.FolderIsReachable(step, Clock), memory: new UndoProcessMemory(), readRetry: TimeSpan.Zero);
    }

    private Fixture NewFixture(string name)
    {
        var fixture = new Fixture
        {
            Folder = Path.Combine(_root, name, "wf"), ListFolder = Path.Combine(_root, name, "undo"), Clock = _clock,
        };
        Directory.CreateDirectory(Path.Combine(fixture.Folder, "courses", ".internal"));
        WritePages(fixture.Place);
        return fixture;
    }

    private static void WritePages(string folder)
    {
        foreach ((string path, byte[] bytes) in Pages)
        {
            string full = UndoTreeReading.Under(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllBytes(full, bytes);
        }
    }

    /// <summary>The course zipped with its folder at the top (inZip "TST1O"), as a backup is.</summary>
    private static void ZipTheCourse(Fixture fixture)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(fixture.Zip)!);
        ZipFile.CreateFromDirectory(fixture.Place, fixture.Zip, CompressionLevel.Fastest, includeBaseDirectory: true);
    }

    private static UndoTreeListing ListingOf(string folder) =>
        Assert.IsType<UndoTreeReading.Tree>(UndoTreeReading.Read(folder, UndoListingRules.ForPlace(PlacePath))).Listing;

    private static JsonObject IdentityOf(string zipFull)
    {
        UndoTrashIdentity identity = UndoFileIdentity.ReadingAt(zipFull).Identity!;
        return new JsonObject { ["size"] = identity.Size, ["fileNumber"] = identity.FileNumber, ["modified"] = identity.Modified };
    }

    private static JsonObject TreeOp(string kind, UndoTreeListing listing, JsonObject? heldBy, bool withFiles)
    {
        var names = new JsonArray(listing.Sha);
        if (withFiles)
        {
            foreach ((_, string sha) in listing.Files) names.Add(sha);
        }
        var op = new JsonObject { ["kind"] = kind, ["path"] = PlacePath, ["listingSha"] = listing.Sha, ["blobs"] = names };
        if (heldBy is not null) op["heldBy"] = heldBy;
        return op;
    }

    private static JsonObject HeldBy(Fixture fixture) =>
        new() { ["zip"] = fixture.ZipRelative, ["identity"] = IdentityOf(fixture.Zip), ["inZip"] = Code };

    /// <summary>Takes the course out as one removeTree held by its zip (or, for "none", by the list).</summary>
    private static UndoOutcome TakeTheCourseOut(Fixture fixture, UndoJournal journal, string zip)
    {
        if (zip == "listsDifferently")
        {
            // The zip holds two pages; the folder taken out holds a third.
            File.WriteAllText(Path.Combine(fixture.Place, "section1", "Day 3.md"), "# Day 3\n");
        }
        UndoTreeListing listing = ListingOf(fixture.Place);
        var blobs = new List<byte[]> { listing.Bytes };
        if (zip == "none")
        {
            foreach (byte[] bytes in Pages.Values) blobs.Add(bytes);
        }
        JsonObject op = TreeOp(UndoOp.RemoveTree, listing, zip == "none" ? null : HeldBy(fixture), withFiles: zip == "none");
        return new UndoDoor(journal).Perform(new UndoOpsDraft
        {
            ActionKey = "deleteBackup", MadeBy = "menu", WorkingFolder = fixture.Folder, Course = Code, Ops = [op], Blobs = blobs,
        });
    }

    /// <summary>Makes the course from its zip as one createTree held by it (a restore): unzipped by the maker, taken in by one rename.</summary>
    private static UndoOutcome MakeTheCourseFromTheZip(Fixture fixture, UndoJournal journal)
    {
        UndoTreeListing listing = ListingOf(fixture.Place);
        Directory.Delete(fixture.Place, recursive: true);
        string unpacked = Path.Combine(fixture.Folder, "courses", ".TST1O.restore-staging");
        ZipFile.ExtractToDirectory(fixture.Zip, unpacked);
        JsonObject op = TreeOp(UndoOp.CreateTree, listing, HeldBy(fixture), withFiles: false);
        return new UndoDoor(journal).Perform(new UndoOpsDraft
        {
            ActionKey = "deleteBackup", MadeBy = "menu", WorkingFolder = fixture.Folder, Course = Code, Ops = [op], Blobs = [listing.Bytes],
            TakenIn = new Dictionary<string, string>(StringComparer.Ordinal) { [PlacePath] = Path.Combine(unpacked, Code) },
        });
    }

    private static void ReplaceByAnIdenticalCopy(string zipFull)
    {
        byte[] bytes = File.ReadAllBytes(zipFull);
        File.Delete(zipFull);
        File.WriteAllBytes(zipFull, bytes);
    }

    private static Dictionary<string, byte[]> BytesUnder(string folder)
    {
        var found = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        if (!Directory.Exists(folder)) return found;
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            found[Path.GetRelativePath(folder, file)] = File.ReadAllBytes(file);
        return found;
    }

    private static bool CourseIsThere(Fixture fixture)
    {
        Dictionary<string, byte[]> found = BytesUnder(fixture.Place);
        if (found.Count != Pages.Count) return false;
        foreach ((string path, byte[] bytes) in Pages)
        {
            if (!found.TryGetValue(path.Replace('/', Path.DirectorySeparatorChar), out byte[]? there) || !there.AsSpan().SequenceEqual(bytes)) return false;
        }
        return true;
    }

    private static List<string> LeftBesideThePlace(Fixture fixture)
    {
        var left = new List<string>();
        foreach (string item in Directory.EnumerateFileSystemEntries(Path.Combine(fixture.Folder, "courses")))
        {
            if (Path.GetFileName(item).StartsWith("." + Code + ".plantoir-undo-", StringComparison.Ordinal)) left.Add(Path.GetFileName(item));
        }
        return left;
    }

    private static void MakeSixNewerAssistantBackups(Fixture fixture)
    {
        for (int day = 2; day <= 7; day++)
        {
            string full = Path.Combine(Path.GetDirectoryName(fixture.Zip)!, $"TST1O_backup_2026-12-0{day}_120000_assistant-section1.zip");
            File.Copy(fixture.Zip, full);
        }
    }

    /// <summary>(1) Every row of undo.heldByCases, replayed. RED before: Windows read heldBy as unreadable.</summary>
    [Fact]
    public void EveryHeldByCaseReplays()
    {
        var cases = ContractLoader.LoadJson("shared-rules.json")["undo"]!["heldByCases"]!.AsArray();
        Assert.True(cases.Count >= 15);
        NamedGapLedger.StillNamed(NamedGapLedger.UndoHeldByCases, cases.Select(c => c!["name"]!.ToString()));
        Assert.Empty(NamedGapLedger.KeysHeldIn(NamedGapLedger.UndoHeldByCases));
        for (int number = 0; number < cases.Count; number++) Replay(cases[number]!, "case" + number);
    }

    private void Replay(JsonNode row, string name)
    {
        string title = row["name"]!.ToString();
        string kind = row["kind"]!.ToString();
        string zip = row["zip"]!.ToString();
        var then = row["then"]!.AsArray().Select(entry => entry!.ToString()).ToList();
        string expect = row["expect"]!.ToString();
        Fixture fixture = NewFixture(name);
        if (zip == "inTheHeldPlace") fixture.ZipRelative = HeldPath;
        if (zip != "none") ZipTheCourse(fixture);
        UndoJournal journal = fixture.Journal();

        UndoOutcome made = kind == UndoOp.RemoveTree ? TakeTheCourseOut(fixture, journal, zip) : MakeTheCourseFromTheZip(fixture, journal);
        Assert.True(made.Kind == UndoOutcomeKind.Applied, $"{title}: the step was not made: {made.Kind} {made.Refusal?.Kind}");
        if (zip == "gone") File.Delete(fixture.Zip);
        if (zip == "anIdenticalCopy") ReplaceByAnIdenticalCopy(fixture.Zip);

        UndoOutcome? last = null;
        bool lastBackward = true;
        for (int index = 0; index < then.Count; index++)
        {
            string entry = then[index];
            if (zip == "goneBeforeTheLast" && index == then.Count - 1) File.Delete(fixture.Zip);
            switch (entry)
            {
                case "undo":
                case "redo":
                    lastBackward = entry == "undo";
                    // The menu reads identity alone (a zip whose folder lists
                    // differently is found out only by the Undo itself, test 3).
                    if (expect == "greyed" && index == then.Count - 1 && zip != "listsDifferently")
                        Assert.False(new UndoDoor(journal).JudgeForTheMenu(lastBackward).IsEnabled, title + ": the menu did not grey it");
                    Dictionary<string, byte[]> listBefore = BytesUnder(fixture.ListFolder);
                    last = lastBackward ? new UndoDoor(journal).Undo() : new UndoDoor(journal).Redo();
                    if (last.Kind == UndoOutcomeKind.NotAvailable)
                    {
                        Dictionary<string, byte[]> listAfter = BytesUnder(fixture.ListFolder);
                        Assert.True(listBefore.Count == listAfter.Count && listBefore.All(pair => listAfter.TryGetValue(pair.Key, out byte[]? same) && same.AsSpan().SequenceEqual(pair.Value)),
                                    title + ": something was written to the list");
                    }
                    break;
                case "undoKilledAfterTheUnzip":
                    var stopping = new UndoSeams { StopsHere = (point, _) => point == "afterTheUnzip" };
                    last = new UndoDoor(journal, seams: stopping).Undo();
                    Assert.True(Directory.Exists(Path.Combine(fixture.Folder, "courses", ".TST1O.plantoir-undo-" + 1 + "-unzip")) || LeftBesideThePlace(fixture).Count > 0,
                                title + ": nothing was unzipped beside the place");
                    break;
                case "recover":
                    UndoJournal afterTheKill = fixture.Journal(everyProcessIsGone: true);
                    afterTheKill.WithLock(writer => { UndoRecovery.Run(writer, afterTheKill, true, false, null, null, null); });
                    break;
                case "pruneBackups":
                    MakeSixNewerAssistantBackups(fixture);
                    CourseArchiver.PruneBackups(Code, Path.Combine(fixture.Folder, "courses"), new DateTime(2026, 12, 20), journal);
                    break;
                default:
                    Assert.StartsWith("stepsAfter:", entry);
                    int steps = int.Parse(entry.Substring("stepsAfter:".Length));
                    for (int step = 1; step <= steps; step++)
                    {
                        UndoOutcome another = new UndoDoor(journal).Perform(new UndoStepDraft
                        {
                            ActionKey = "publishPages", MadeBy = "menu", WorkingFolder = fixture.Folder, Course = "OTHER",
                            Changes = [new UndoFileChange($"courses/OTHER/Page {step}.md", null, Encoding.UTF8.GetBytes("Page.\n"))],
                        });
                        Assert.True(another.Kind == UndoOutcomeKind.Applied, title + ": another step was not made");
                    }
                    break;
            }
        }

        switch (expect)
        {
            case "undone": Assert.True(last?.Kind == UndoOutcomeKind.Undone, $"{title}: {last?.Kind} {last?.Refusal?.Kind}"); break;
            case "redone": Assert.True(last?.Kind == UndoOutcomeKind.Redone, $"{title}: {last?.Kind} {last?.Refusal?.Kind}"); break;
            case "stoppedByATest": Assert.True(last?.Kind == UndoOutcomeKind.StoppedByATest, $"{title}: {last?.Kind}"); break;
            case "greyed":
                Assert.True(last?.Kind == UndoOutcomeKind.NotAvailable, $"{title}: {last?.Kind} {last?.Refusal?.Kind}");
                UndoOffered offered = journal.Offer(journal.Read());
                Assert.True((lastBackward ? offered.Undo : offered.Redo).Kind == UndoAnswerKind.Step, title + ": the step is no longer offered");
                break;
            case "kept": Assert.True(File.Exists(fixture.Zip), title + ": the zip was deleted"); break;
            case "zipDeleted": Assert.False(File.Exists(fixture.Zip), title + ": the zip is still there"); break;
            default: Assert.Fail(title + ": an expectation this replay does not know: " + expect); break;
        }
        bool there = row["folderEndsAt"]!.ToString() == "there";
        Assert.True(there ? CourseIsThere(fixture) : !Directory.Exists(fixture.Place) && !File.Exists(fixture.Place), $"{title}: the folder is not {(there ? "there" : "absent")}");
        Assert.True(LeftBesideThePlace(fixture).Count == 0, $"{title}: left beside the place: {string.Join(", ", LeftBesideThePlace(fixture))}");
    }

    private static UndoOp ReadOp(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        return UndoFormat.ReadOp(document.RootElement);
    }

    private const string Listing = "\"listingSha\":\"" + Sha + "\",\"blobs\":[\"" + Sha + "\"]";
    private const string Sha = "0000000000000000000000000000000000000000000000000000000000000001";
    private const string Identity = "{\"size\":10,\"fileNumber\":12345,\"modified\":638700000000000000}";

    /// <summary>(2) heldBy is read on both tree kinds; on any other kind, or not of its shape, the op is unreadable.</summary>
    [Fact]
    public void HeldByIsReadOnBothTreeKindsAndNowhereElse()
    {
        string held = "\"heldBy\":{\"zip\":\"" + BackupsPath + "\",\"identity\":" + Identity + ",\"inZip\":\"TST1O\"}";
        foreach (string kind in new[] { UndoOp.RemoveTree, UndoOp.CreateTree })
        {
            UndoOp op = ReadOp("{\"kind\":\"" + kind + "\",\"path\":\"" + PlacePath + "\"," + Listing + "," + held + "}");
            Assert.True(op.Readable, kind + " with heldBy is unreadable");
            Assert.Equal(BackupsPath, op.HeldBy!.Zip);
            Assert.Equal(12345UL, op.HeldBy.Identity.FileNumber);
            Assert.Equal("TST1O", op.HeldBy.InZip);
        }
        Assert.False(ReadOp("{\"kind\":\"move\",\"from\":\"a\",\"to\":\"b\"," + Listing.Replace(",\"blobs\":[\"" + Sha + "\"]", "") + "," + held + "}").Readable);
        string[] notOfItsShape =
        [
            "\"heldBy\":{\"zip\":\"C:/elsewhere/x.zip\",\"identity\":" + Identity + ",\"inZip\":\"\"}",
            "\"heldBy\":{\"zip\":\"../x.zip\",\"identity\":" + Identity + ",\"inZip\":\"\"}",
            "\"heldBy\":{\"zip\":\"" + BackupsPath + "\",\"identity\":" + Identity + ",\"inZip\":\"/TST1O\"}",
            "\"heldBy\":{\"zip\":\"" + BackupsPath + "\",\"inZip\":\"\"}",
            "\"heldBy\":{\"zip\":\"" + BackupsPath + "\",\"identity\":" + Identity + ",\"inZip\":\"\",\"leftOut\":{\"zip\":\"courses/x.zip\",\"identity\":" + Identity + "}}",
            "\"heldBy\":{\"zip\":\"" + BackupsPath + "\",\"identity\":" + Identity + ",\"inZip\":\"\",\"addOns\":[\"a/b\"]}",
            "\"heldBy\":{\"zip\":\"" + BackupsPath + "\",\"identity\":" + Identity + ",\"inZip\":\"\",\"other\":1}",
        ];
        foreach (string shape in notOfItsShape)
            Assert.False(ReadOp("{\"kind\":\"removeTree\",\"path\":\"" + PlacePath + "\"," + Listing + "," + shape + "}").Readable, shape);
        string withLeftOut = "\"heldBy\":{\"zip\":\"" + BackupsPath + "\",\"identity\":" + Identity + ",\"inZip\":\"\",\"leftOut\":{\"zip\":\"" + HeldPath + "\",\"identity\":" + Identity + "},\"addOns\":[\"plantoir-figures\"]}";
        Assert.True(ReadOp("{\"kind\":\"removeTree\",\"path\":\"" + PlacePath + "\"," + Listing + "," + withLeftOut + "}").Readable);
    }

    /// <summary>(3) The menu greys by identity alone: a zip whose folder lists differently is not opened by the menu, only by the Undo.</summary>
    [Fact]
    public void TheMenuJudgesByIdentityAloneAndTheUndoOpensTheZip()
    {
        Fixture fixture = NewFixture("menu");
        ZipTheCourse(fixture);
        UndoJournal journal = fixture.Journal();
        Assert.Equal(UndoOutcomeKind.Applied, TakeTheCourseOut(fixture, journal, "listsDifferently").Kind);
        Assert.True(new UndoDoor(journal).JudgeForTheMenu(true).IsEnabled);
        Assert.Equal(UndoOutcomeKind.NotAvailable, new UndoDoor(journal).Undo().Kind);
        ReplaceByAnIdenticalCopy(fixture.Zip);
        Assert.False(new UndoDoor(journal).JudgeForTheMenu(true).IsEnabled);
    }

    /// <summary>(4) Taking a held folder out checks the zip first: with the zip changed, nothing is taken out and nothing recorded.</summary>
    [Fact]
    public void AFolderIsNeverTakenOutUnlessThatVeryZipCanPutItBack()
    {
        Fixture fixture = NewFixture("takeout");
        ZipTheCourse(fixture);
        UndoTreeListing listing = ListingOf(fixture.Place);
        JsonObject op = TreeOp(UndoOp.RemoveTree, listing, HeldBy(fixture), withFiles: false);
        ReplaceByAnIdenticalCopy(fixture.Zip);
        UndoJournal journal = fixture.Journal();
        UndoOutcome made = new UndoDoor(journal).Perform(new UndoOpsDraft
        {
            ActionKey = "deleteBackup", MadeBy = "menu", WorkingFolder = fixture.Folder, Course = Code, Ops = [op], Blobs = [listing.Bytes],
        });
        Assert.Equal(UndoOutcomeKind.NotAvailable, made.Kind);
        Assert.True(CourseIsThere(fixture));
        Assert.Equal(UndoAnswerKind.Nothing, journal.Offer(journal.Read()).Undo.Kind);
    }

    /// <summary>(5) Recovery leaves an unzip folder whose owner is still running, and removes it once the owner is gone; never the place.</summary>
    [Fact]
    public void RecoveryLeavesALiveUnzipAndRemovesAGoneOne()
    {
        Fixture fixture = NewFixture("recovery");
        ZipTheCourse(fixture);
        UndoJournal journal = fixture.Journal();
        Assert.Equal(UndoOutcomeKind.Applied, TakeTheCourseOut(fixture, journal, "asZipped").Kind);
        var stopping = new UndoSeams { StopsHere = (point, _) => point == "afterTheUnzip" };
        Assert.Equal(UndoOutcomeKind.StoppedByATest, new UndoDoor(journal, seams: stopping).Undo().Kind);
        Assert.Equal(2, LeftBesideThePlace(fixture).Count);   // the unzip folder and its owner file
        journal.WithLock(writer => { UndoRecovery.Run(writer, journal, true, false, null, null, null); });
        Assert.Equal(2, LeftBesideThePlace(fixture).Count);
        UndoJournal afterTheKill = fixture.Journal(everyProcessIsGone: true);
        afterTheKill.WithLock(writer => { UndoRecovery.Run(writer, afterTheKill, true, false, null, null, null); });
        Assert.Empty(LeftBesideThePlace(fixture));
        Assert.False(Directory.Exists(fixture.Place));
    }

    /// <summary>(6) The backups prune keeps a zip a step names only for that working folder's own list.</summary>
    [Fact]
    public void ThePruneKeepsOnlyWhatThisFoldersListNames()
    {
        Fixture fixture = NewFixture("prune");
        ZipTheCourse(fixture);
        UndoJournal journal = fixture.Journal();
        Assert.Equal(UndoOutcomeKind.Applied, TakeTheCourseOut(fixture, journal, "asZipped").Kind);
        MakeSixNewerAssistantBackups(fixture);
        File.WriteAllText(Path.Combine(fixture.Folder, "courses", ".internal", "folder-id"), "9f8e7d6c-5b4a-4392-8170-6f5e4d3c2b1a\n");
        CourseArchiver.PruneBackups(Code, Path.Combine(fixture.Folder, "courses"), new DateTime(2026, 12, 20), journal);
        Assert.False(File.Exists(fixture.Zip));
    }

    /// <summary>(7) S1's review, M1: a list not read fresh just now makes the backups prune delete nothing, the held zip kept. MUST FAIL with the freshness guard dropped.</summary>
    [Fact]
    public void AListNotReadFreshMakesThePruneDeleteNothing()
    {
        Fixture fixture = NewFixture("stale");
        ZipTheCourse(fixture);
        Assert.Equal(UndoOutcomeKind.Applied, TakeTheCourseOut(fixture, fixture.Journal(), "asZipped").Kind);
        MakeSixNewerAssistantBackups(fixture);
        UndoJournal stale = fixture.Journal();
        string newest = stale.Segments()[^1].Path;
        string away = Path.Combine(_root, "stale", "segment-away");
        bool taken = false;
        stale.AfterTheSegmentsAreListed = listed =>
        {
            if (taken) return;
            taken = true;
            File.Move(newest, away);
        };
        CourseArchiver.PruneBackups(Code, Path.Combine(fixture.Folder, "courses"), new DateTime(2026, 12, 20), stale);
        Assert.True(taken, "the list was never read");
        Assert.True(File.Exists(fixture.Zip), "the prune deleted the zip a step names while the list could not be read");
    }
}
