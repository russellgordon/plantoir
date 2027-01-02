using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 S4a (the mac's u7-5a, <c>UndoReplaceContentsTests.swift</c>): the op
/// kind <c>replaceContents {kind, path, before, after, leftOut?, addOns?, blobs}</c>
/// (<c>file-formats.json → undoJournal.opKinds.replaceContents</c>), a course's
/// contents replaced in place. Read by its own shape, judged by
/// <c>shared-rules.json → undo.replaceContentsCases</c> (every whole-course
/// row replayed here), listed as a restore moves a course, and its zips held
/// from the prunes. Folders under the temporary folder only.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoReplaceContentsTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Code = "TST1O";
    private const string BeforeZip = "courses/_backups/TST1O/TST1O_backup_2026-12-01_120000_safety.zip";
    private const string AfterZip = "courses/_backups/TST1O/TST1O_backup_2026-11-20_090000.zip";
    private const string LeftOutZip = "courses/_backups/.plantoir-undo-held/TST1O_left-out_2026-12-01_120000.zip";

    private static readonly string ShaA = new('a', 64);
    private static readonly string ShaB = new('b', 64);

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-replace-contents-");

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static JsonObject Identity() => new() { ["size"] = 10, ["fileNumber"] = 7, ["modified"] = 100 };

    private static JsonObject Side(string zip, string listingSha) => new()
    {
        ["zip"] = zip, ["identity"] = Identity(), ["inZip"] = Code, ["listingSha"] = listingSha,
    };

    /// <summary>A well-made op, for the shape tests to spoil one part at a time.</summary>
    private static JsonObject AnOp() => new()
    {
        ["kind"] = "replaceContents",
        ["path"] = "courses/" + Code,
        ["before"] = Side(BeforeZip, ShaA),
        ["after"] = Side(AfterZip, ShaB),
        ["blobs"] = new JsonArray(ShaA, ShaB),
    };

    private static UndoOp Read(JsonObject op) => UndoFormat.ReadOp(JsonDocument.Parse(op.ToJsonString()).RootElement);

    /// <summary>(1) The op as the mac writes it is read, its sides, leftOut and addOns kept. RED before: the kind was unknown.</summary>
    [Fact]
    public void AnOpOfItsShapeIsRead()
    {
        JsonObject written = AnOp();
        written["leftOut"] = new JsonObject { ["zip"] = LeftOutZip, ["identity"] = Identity() };
        written["addOns"] = new JsonArray("figures");
        UndoOp op = Read(written);
        Assert.True(op.Readable);
        Assert.Equal(UndoOp.ReplaceContents, op.Kind);
        Assert.Equal(BeforeZip, op.ContentsBefore!.Zip);
        Assert.Equal(ShaA, op.ContentsBefore.ListingSha);
        Assert.Equal(AfterZip, op.ContentsAfter!.Zip);
        Assert.Equal(Code, op.ContentsAfter.InZip);
        Assert.Equal(LeftOutZip, op.ContentsLeftOut!.Zip);
        Assert.Equal(new[] { "figures" }, op.ContentsAddOns);
        Assert.True(op.IsWhole);
    }

    /// <summary>(2) Anything off the shape makes the op unreadable (a barrier), never read loosely.</summary>
    [Theory]
    [InlineData("a side with a fifth key")]
    [InlineData("a side missing its listing")]
    [InlineData("a section's folder")]
    [InlineData("a path of three parts")]
    [InlineData("a path outside courses")]
    [InlineData("a listing missing from blobs")]
    [InlineData("a third blob")]
    [InlineData("a leftOut outside the held place")]
    [InlineData("an add-on with a slash")]
    [InlineData("before as a string")]
    public void AnythingOffTheShapeIsUnreadable(string spoiled)
    {
        JsonObject op = AnOp();
        switch (spoiled)
        {
            case "a side with a fifth key": ((JsonObject)op["before"]!)["extra"] = 1; break;
            case "a side missing its listing": ((JsonObject)op["after"]!).Remove("listingSha"); break;
            case "a section's folder": op["path"] = "courses/" + Code + "/section1"; break;
            case "a path of three parts": op["path"] = "courses/" + Code + "/pages"; break;
            case "a path outside courses": op["path"] = "planning/" + Code; break;
            case "a listing missing from blobs": op["blobs"] = new JsonArray(ShaA); break;
            case "a third blob": op["blobs"] = new JsonArray(ShaA, ShaB, new string('c', 64)); break;
            case "a leftOut outside the held place": op["leftOut"] = new JsonObject { ["zip"] = AfterZip, ["identity"] = Identity() }; break;
            case "an add-on with a slash": op["addOns"] = new JsonArray("figures/more"); break;
            case "before as a string": op["before"] = "text"; break;
        }
        Assert.False(Read(op).Readable, spoiled);
    }

    /// <summary>(3) leftOut and addOns on any other kind make that op unreadable.</summary>
    [Fact]
    public void LeftOutOrAddOnsOnAnotherKindIsUnreadable()
    {
        var withLeftOut = new JsonObject
        {
            ["kind"] = "writeFile", ["path"] = "courses/" + Code + "/page.md", ["beforeSha"] = ShaA, ["afterSha"] = ShaB,
            ["blobs"] = new JsonArray(ShaA, ShaB),
            ["leftOut"] = new JsonObject { ["zip"] = LeftOutZip, ["identity"] = Identity() },
        };
        Assert.False(Read(withLeftOut).Readable);
        withLeftOut.Remove("leftOut");
        Assert.True(Read(withLeftOut).Readable);
        withLeftOut["addOns"] = new JsonArray("figures");
        Assert.False(Read(withLeftOut).Readable);
    }

    /// <summary>(4) Every whole-course row of undo.replaceContentsCases, replayed by the judgement; the two section rows stay held for S5b.</summary>
    [Fact]
    public void EveryWholeCourseCaseJudgesAsTheContractSays()
    {
        JsonArray cases = ContractLoader.LoadJson("shared-rules.json")["undo"]!["replaceContentsCases"]!.AsArray();
        Assert.True(cases.Count >= 17);
        var names = new List<string>();
        foreach (JsonNode? row in cases) names.Add(row!["name"]!.ToString());
        NamedGapLedger.StillNamed(NamedGapLedger.UndoReplaceContentsCases, names);
        IReadOnlyCollection<string> held = NamedGapLedger.KeysHeldIn(NamedGapLedger.UndoReplaceContentsCases);
        Assert.Empty(held);   // #949 S5b: the two cannotTell rows are replayed too
        int replayed = 0;
        foreach (JsonNode? node in cases)
        {
            JsonNode row = node!;
            string name = row["name"]!.ToString();
            if (held.Contains(name))
            {
                Assert.Equal("cannotTell", row["listing"]!.ToString());
                continue;
            }
            bool backward = row["direction"]!.ToString() == "undo";
            UndoReplaceContents.ListingNow listing = row["listing"]!.ToString() switch
            {
                "after" => UndoReplaceContents.ListingNow.After,
                "before" => UndoReplaceContents.ListingNow.Before,
                "other" => UndoReplaceContents.ListingNow.Other,
                _ => UndoReplaceContents.ListingNow.CannotTell,
            };
            UndoHeldByAnswer? leftOut = row["leftOutZip"]!.ToString() == "none" ? null : ZipNow(row["leftOutZip"]!.ToString());
            bool offered = UndoReplaceContents.Decide(backward, listing, ZipNow(row["beforeZip"]!.ToString()),
                ZipNow(row["afterZip"]!.ToString()), leftOut, row["unsettled"]!.GetValue<bool>());
            string expect = row["expect"]!.ToString();
            Assert.True(offered == (expect != "greyed"), name);
            if (offered) Assert.Equal(backward ? "undo" : "redo", expect);
            replayed++;
        }
        Assert.Equal(cases.Count, replayed);
    }

    private static UndoHeldByAnswer ZipNow(string written) => written switch
    {
        "same" => UndoHeldByAnswer.Available,
        "gone" => UndoHeldByAnswer.ZipGone,
        _ => UndoHeldByAnswer.ZipChanged,
    };

    /// <summary>(5) Whatever a restore keeps in place at the top or makes again at any depth is not listed; anything else is.</summary>
    [Fact]
    public void TheListingLeavesOutWhatARestoreNeverMoves()
    {
        string course = Path.Combine(_root, "courses", Code);
        Directory.CreateDirectory(Path.Combine(course, "section1"));
        File.WriteAllText(Path.Combine(course, "section1", "Day 1.md"), "# Day 1\n");
        string? plain = UndoReplaceContents.ListingSha(course);
        Assert.NotNull(plain);

        foreach (string kept in RestoreSwap.KeptInPlace)
        {
            Directory.CreateDirectory(Path.Combine(course, kept));
            File.WriteAllText(Path.Combine(course, kept, "inside.txt"), "kept");
        }
        foreach (string madeAgain in RestoreSwap.LeftOutNamesMadeAgain)
        {
            if (madeAgain == ".DS_Store") File.WriteAllText(Path.Combine(course, "section1", madeAgain), "x");
            else
            {
                Directory.CreateDirectory(Path.Combine(course, "section1", madeAgain));
                File.WriteAllText(Path.Combine(course, "section1", madeAgain, "inside.txt"), "made again");
            }
        }
        Assert.Equal(plain, UndoReplaceContents.ListingSha(course));

        File.WriteAllText(Path.Combine(course, "section1", "Day 2.md"), "# Day 2\n");
        Assert.NotEqual(plain, UndoReplaceContents.ListingSha(course));
    }

    /// <summary>(6) From the disk: offered while the course lists as after and before's zip is that very zip; greyed when that zip goes.</summary>
    [Fact]
    public void TheDiskJudgementReadsTheCourseAndTheZipsIdentity()
    {
        string course = Path.Combine(_root, "courses", Code);
        Directory.CreateDirectory(course);
        File.WriteAllText(Path.Combine(course, "page.md"), "after\n");
        string afterListing = UndoReplaceContents.ListingSha(course)!;
        string before = UndoDoor.FullPath(_root, BeforeZip);
        string after = UndoDoor.FullPath(_root, AfterZip);
        Directory.CreateDirectory(Path.GetDirectoryName(before)!);
        File.WriteAllText(before, "zip before");
        File.WriteAllText(after, "zip after");
        UndoOp op = OpFor(before, after, ShaA, afterListing);

        Assert.True(UndoReplaceContents.IsAvailable(op, _root, backward: true));
        Assert.False(UndoReplaceContents.IsAvailable(op, _root, backward: false));
        File.Delete(before);
        Assert.False(UndoReplaceContents.IsAvailable(op, _root, backward: true));
    }

    /// <summary>A course restored to just what it was lists as both sides: Undo and Redo each start from it (#1257: its materials may have come back in the step).</summary>
    [Fact]
    public void ACourseRestoredToJustWhatItWasGoesBothWays()
    {
        string course = Path.Combine(_root, "courses", Code);
        Directory.CreateDirectory(course);
        File.WriteAllText(Path.Combine(course, "page.md"), "the same\n");
        string listing = UndoReplaceContents.ListingSha(course)!;
        string before = UndoDoor.FullPath(_root, BeforeZip);
        string after = UndoDoor.FullPath(_root, AfterZip);
        Directory.CreateDirectory(Path.GetDirectoryName(before)!);
        File.WriteAllText(before, "zip before");
        File.WriteAllText(after, "zip after");
        UndoOp op = OpFor(before, after, listing, listing);

        Assert.True(UndoReplaceContents.IsAvailable(op, _root, backward: true));
        Assert.True(UndoReplaceContents.IsAvailable(op, _root, backward: false));
        File.WriteAllText(Path.Combine(course, "page.md"), "edited since\n");
        Assert.False(UndoReplaceContents.IsAvailable(op, _root, backward: true));
        Assert.False(UndoReplaceContents.IsAvailable(op, _root, backward: false));
    }

    private static UndoOp OpFor(string before, string after, string beforeListing, string afterListing)
    {
        JsonObject op = AnOp();
        op["before"] = SideOf(before, BeforeZip, beforeListing);
        op["after"] = SideOf(after, AfterZip, afterListing);
        op["blobs"] = new JsonArray(beforeListing, afterListing);
        return Read(op);
    }

    private static JsonObject SideOf(string full, string zip, string listing)
    {
        UndoTrashIdentity identity = UndoFileIdentity.ReadingAt(full).Identity!;
        return new JsonObject
        {
            ["zip"] = zip,
            ["identity"] = new JsonObject { ["size"] = identity.Size, ["fileNumber"] = identity.FileNumber, ["modified"] = identity.Modified },
            ["inZip"] = Code,
            ["listingSha"] = listing,
        };
    }

    /// <summary>(7) The prune keeps before's, after's and leftOut's zips while the step names them.</summary>
    [Fact]
    public void TheZipsTheOpNamesAreHeld()
    {
        JsonObject written = AnOp();
        written["leftOut"] = new JsonObject { ["zip"] = LeftOutZip, ["identity"] = Identity() };
        UndoOp op = Read(written);
        var named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        UndoReplaceContents.AddZipsNamed(op, _root, named);
        Assert.Contains(Path.GetFullPath(UndoDoor.FullPath(_root, BeforeZip)), named);
        Assert.Contains(Path.GetFullPath(UndoDoor.FullPath(_root, AfterZip)), named);
        Assert.Contains(Path.GetFullPath(UndoDoor.FullPath(_root, LeftOutZip)), named);
    }

    /// <summary>(8) When the step leaves the list, leftOut's zip in the held place is deleted, if still that very zip; a backup outside it never is.</summary>
    [Fact]
    public void LeftOutsZipGoesWhenItsStepLeaves()
    {
        string leftOut = UndoDoor.FullPath(_root, LeftOutZip);
        string after = UndoDoor.FullPath(_root, AfterZip);
        Directory.CreateDirectory(Path.GetDirectoryName(leftOut)!);
        Directory.CreateDirectory(Path.GetDirectoryName(after)!);
        File.WriteAllText(leftOut, "left out");
        File.WriteAllText(after, "backup");
        File.WriteAllText(UndoDoor.FullPath(_root, BeforeZip), "safety");
        JsonObject written = AnOp();
        written["before"] = SideOf(UndoDoor.FullPath(_root, BeforeZip), BeforeZip, ShaA);
        written["after"] = SideOf(after, AfterZip, ShaB);
        written["leftOut"] = new JsonObject
        {
            ["zip"] = LeftOutZip,
            ["identity"] = ((JsonObject)SideOf(leftOut, LeftOutZip, ShaA)["identity"]!).DeepClone(),
        };
        UndoOp op = Read(written);
        Assert.True(op.Readable);

        UndoReplaceContents.ReleaseZipsInTheHeldPlace(op, _root, null);
        Assert.False(File.Exists(leftOut));
        Assert.True(File.Exists(after));
        Assert.True(File.Exists(UndoDoor.FullPath(_root, BeforeZip)));
    }

    // ---- The move through the door (the brief's done-items 2 and 3) ----------------

    private const string GoneOwner = "2147483000\nPlantoir\n2026-12-01T10:00:00.0000000Z\n2026-12-01T09:59:00.000Z\n";
    private const string LeftOutPage = "section1/node_modules/kept.js";

    private static readonly Dictionary<string, string> ContentsBefore = new(StringComparer.Ordinal)
    {
        ["course_config.json"] = "{}", ["section1/Day 1.md"] = "# Day 1\n\nBefore.\n",
    };

    private static readonly Dictionary<string, string> ContentsAfter = new(StringComparer.Ordinal)
    {
        ["course_config.json"] = "{}", ["section1/Day 1.md"] = "# Day 1\n\nFrom the backup.\n", ["section1/Day 2.md"] = "# Day 2\n",
    };

    private readonly UndoTestClock _clock = new(new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero));

    private string Folder => Path.Combine(_root, "wf");
    private string Courses => Path.Combine(Folder, "courses");
    private string Course => Path.Combine(Courses, Code);

    private UndoJournal Journal(bool everyProcessIsGone = false) =>
        new(Path.Combine(_root, "undo"), _clock, process => !everyProcessIsGone && process is not null && process.Pid == Environment.ProcessId,
            step => UndoJournalChecks.FolderIsReachable(step, _clock), memory: new UndoProcessMemory(), readRetry: TimeSpan.Zero);

    private static void WriteAll(string folder, Dictionary<string, string> files)
    {
        foreach ((string path, string text) in files)
        {
            string full = UndoTreeReading.Under(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, text);
        }
    }

    private Dictionary<string, string> ContentsOfTheCourse()
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(Course, "*", SearchOption.AllDirectories))
            found[Path.GetRelativePath(Course, file).Replace('\\', '/')] = File.ReadAllText(file);
        return found;
    }

    /// <summary>Zips <paramref name="files"/> with the course's folder at the top, as a backup is; returns the zip's full path.</summary>
    private string ZipOf(Dictionary<string, string> files, string relative, string name)
    {
        string source = Path.Combine(_root, "src-" + name, Code);
        WriteAll(source, files);
        string zip = UndoDoor.FullPath(Folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(zip)!);
        ZipFile.CreateFromDirectory(source, zip, CompressionLevel.Fastest, includeBaseDirectory: true);
        return zip;
    }

    /// <summary>
    /// A step holding one replaceContents, made by hand (no door records it
    /// yet, S4b): the course holds the backup's contents, as the restore left
    /// it; before's zip holds the contents before (less what it left out,
    /// which the leftOut zip holds), after's the backup's.
    /// </summary>
    private UndoOp MakeTheStep(UndoJournal journal, bool withLeftOut = false, bool archiveListsDifferently = false, bool withAnotherPage = false)
    {
        Directory.CreateDirectory(Path.Combine(Courses, ".internal"));
        var before = new Dictionary<string, string>(ContentsBefore);
        var archived = new Dictionary<string, string>(ContentsBefore);
        if (archiveListsDifferently) archived.Remove("section1/Day 1.md");
        string beforeZip = ZipOf(archived, BeforeZip, "before");
        string afterZip = ZipOf(ContentsAfter, AfterZip, "after");
        string? leftOutZip = null;
        if (withLeftOut)
        {
            before[LeftOutPage] = "left out\n";
            leftOutZip = ZipOf(new Dictionary<string, string> { [LeftOutPage] = "left out\n" }, LeftOutZip, "leftout");
        }
        string beforeFolder = Path.Combine(_root, "listing-before", Code);
        WriteAll(beforeFolder, before);
        UndoTreeListing listingBefore = UndoReplaceContents.Listing(beforeFolder)!;
        // The course as the restore left it: the backup's contents, its times as the zip holds them.
        ZipFile.ExtractToDirectory(afterZip, Courses);
        UndoTreeListing listingAfter = UndoReplaceContents.Listing(Course)!;
        JsonObject op = AnOp();
        op["before"] = SideOf(beforeZip, BeforeZip, listingBefore.Sha);
        op["after"] = SideOf(afterZip, AfterZip, listingAfter.Sha);
        op["blobs"] = new JsonArray(listingBefore.Sha, listingAfter.Sha);
        if (leftOutZip is not null)
            op["leftOut"] = new JsonObject { ["zip"] = LeftOutZip, ["identity"] = ((JsonObject)SideOf(leftOutZip, LeftOutZip, ShaA)["identity"]!).DeepClone() };
        var ops = new JsonArray(op);
        var blobs = new List<byte[]> { listingBefore.Bytes, listingAfter.Bytes };
        if (withAnotherPage)
        {
            // A page elsewhere, written by the same step (the door writes its after).
            byte[] pageBefore = System.Text.Encoding.UTF8.GetBytes(OtherPageBefore);
            byte[] pageAfter = System.Text.Encoding.UTF8.GetBytes(OtherPageAfter);
            WriteAll(Folder, new Dictionary<string, string> { [OtherPagePath] = OtherPageBefore });
            ops.Add(new JsonObject
            {
                ["kind"] = UndoOp.WriteFile, ["path"] = OtherPagePath, ["beforeSha"] = UndoCheck.Sha(pageBefore),
                ["afterSha"] = UndoCheck.Sha(pageAfter), ["blobs"] = new JsonArray(UndoCheck.Sha(pageBefore), UndoCheck.Sha(pageAfter)),
            });
            blobs.Add(pageBefore);
            blobs.Add(pageAfter);
        }
        UndoOutcome made = new UndoDoor(journal).Perform(new UndoOpsDraft
        {
            ActionKey = "restoreFromBackup", MadeBy = "menu", WorkingFolder = Folder, Course = Code, Ops = ops,
            Blobs = blobs,
        });
        Assert.Equal(UndoOutcomeKind.Applied, made.Kind);
        return Read(op);
    }

    /// <summary>(9, done-item 2) Undo puts the contents before back in the same folder, what the archive left out included; Redo puts the backup's in again; both zips stay.</summary>
    [Fact]
    public void UndoAndRedoReplaceTheContentsInPlace()
    {
        UndoJournal journal = Journal();
        MakeTheStep(journal, withLeftOut: true);
        DateTime folderMade = Directory.GetCreationTimeUtc(Course);   // the folder itself never moves
        Assert.True(new UndoDoor(journal).JudgeForTheMenu(true).IsEnabled);
        Assert.Equal(UndoOutcomeKind.Undone, new UndoDoor(journal).Undo().Kind);
        var expectedBefore = new Dictionary<string, string>(ContentsBefore) { [LeftOutPage] = "left out\n" };
        Assert.Equal(expectedBefore, ContentsOfTheCourse());
        Assert.Equal(folderMade, Directory.GetCreationTimeUtc(Course));
        Assert.Equal(UndoOutcomeKind.Redone, new UndoDoor(journal).Redo().Kind);
        Assert.Equal(ContentsAfter, ContentsOfTheCourse());
        Assert.Equal(folderMade, Directory.GetCreationTimeUtc(Course));
        Assert.True(File.Exists(UndoDoor.FullPath(Folder, BeforeZip)));
        Assert.True(File.Exists(UndoDoor.FullPath(Folder, AfterZip)));
    }

    /// <summary>(10) A page edited since greys Undo, nothing written, the list kept; the backup gone greys Redo in the menu and at the door.</summary>
    [Fact]
    public void AChangeSinceOrAZipGoneGreysItsDirection()
    {
        UndoJournal journal = Journal();
        MakeTheStep(journal);
        string page = Path.Combine(Course, "section1", "Day 1.md");
        File.WriteAllText(page, "edited since\n");
        Assert.False(new UndoDoor(journal).JudgeForTheMenu(true).IsEnabled);
        Assert.Equal(UndoOutcomeKind.NotAvailable, new UndoDoor(journal).Undo().Kind);
        Assert.Equal("edited since\n", File.ReadAllText(page));
        File.WriteAllText(page, ContentsAfter["section1/Day 1.md"]);
        File.SetLastWriteTimeUtc(page, File.GetLastWriteTimeUtc(Path.Combine(Course, "section1", "Day 2.md")));
        Assert.Equal(UndoOutcomeKind.Undone, new UndoDoor(journal).Undo().Kind);
        File.Delete(UndoDoor.FullPath(Folder, AfterZip));
        Assert.False(new UndoDoor(journal).JudgeForTheMenu(false).IsEnabled);
        Assert.Equal(UndoOutcomeKind.NotAvailable, new UndoDoor(journal).Redo().Kind);
        Assert.Equal(ContentsBefore, ContentsOfTheCourse());
    }

    /// <summary>(11) The staged contents are checked before the first move: a safety archive that does not hold the course as listed moves nothing and leaves no staging.</summary>
    [Fact]
    public void ContentsThatListDifferentlyMoveNothing()
    {
        UndoJournal journal = Journal();
        MakeTheStep(journal, archiveListsDifferently: true);
        Assert.Equal(UndoOutcomeKind.NotAvailable, new UndoDoor(journal).Undo().Kind);
        Assert.Equal(ContentsAfter, ContentsOfTheCourse());
        string restoring = Path.Combine(Courses, ".internal", RestoreSwap.RestoringName);
        Assert.True(!Directory.Exists(restoring) || Directory.GetDirectories(restoring).Length == 0);
    }

    /// <summary>
    /// (12, done-item 3) An Undo killed part way through its restore (its
    /// record at swapping after k moves, or at done, its process gone):
    /// recovery settles the course by RestoreSettle first, so the folder is
    /// whole after or whole before, and then the listing judges the step.
    /// </summary>
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(-1, true)]
    public void AKilledUndoIsSettledFirstThenJudged(int movesMade, bool done)
    {
        UndoJournal journal = Journal();
        UndoOp op = MakeTheStep(journal);
        var stopping = new UndoSeams { StopsHere = (point, _) => point == "afterUndoing" };
        Assert.Equal(UndoOutcomeKind.StoppedByATest, new UndoDoor(journal, seams: stopping).Undo().Kind);
        long seq = journal.Read().Folded.Steps.Keys.Max();
        // The restore the Undo ran, left as a kill leaves it.
        string staging = Path.Combine(Courses, ".internal", RestoreSwap.RestoringName, Guid.NewGuid().ToString("D").ToUpperInvariant());
        string unpacked = Path.Combine(staging, RestoreSwap.UnpackName);
        ZipFile.ExtractToDirectory(UndoDoor.FullPath(Folder, BeforeZip), unpacked);
        string aside = Path.Combine(staging, RestoreSwap.AsideName);
        Directory.CreateDirectory(aside);
        List<RestoreSwap.Move> moves = RestoreSwap.PlanCourseSwap(Course, Path.Combine(unpacked, Code), aside, Courses, RestoreSwap.KeptInPlace);
        int made = done ? moves.Count : movesMade;
        for (int index = 0; index < made; index++)
            CourseRestorer.MoveEntry(Path.Combine(Courses, moves[index].From), Path.Combine(Courses, moves[index].To));
        RestoreRecord.Write(new RestoreRecord
        {
            Course = Code, Backup = Path.GetFileName(BeforeZip), From = "backups", Phase = done ? RestoreRecord.Done : RestoreRecord.Swapping,
            Moves = moves, Computer = ThisComputer.Id, Owner = GoneOwner, WrittenAt = RestoreRecord.MomentText(DateTime.UtcNow),
            JournalStep = $"{journal.ComputerId()}-{seq}", KeepsWhatWasReplaced = true,
        }, staging);

        UndoJournal afterTheKill = Journal(everyProcessIsGone: true);
        afterTheKill.WithLock(writer => { UndoRecovery.Run(writer, afterTheKill, true, false, null, null, null); });

        Assert.True(!Directory.Exists(staging));
        if (done)
        {
            Assert.Equal(ContentsBefore, ContentsOfTheCourse());
            Assert.Equal(UndoOutcomeKind.Redone, new UndoDoor(Journal()).Redo().Kind);
        }
        else
        {
            Assert.Equal(ContentsAfter, ContentsOfTheCourse());
            Assert.Equal(UndoOutcomeKind.Undone, new UndoDoor(Journal()).Undo().Kind);
        }
        Assert.True(op.Readable);
    }

    /// <summary>An unfinished restore of the course, as a kill leaves it: its first <paramref name="movesMade"/> moves made (-1: every move out, none in).</summary>
    private string AKilledRestore(int movesMade, string? journalStep)
    {
        string staging = Path.Combine(Courses, ".internal", RestoreSwap.RestoringName, Guid.NewGuid().ToString("D").ToUpperInvariant());
        string unpacked = Path.Combine(staging, RestoreSwap.UnpackName);
        ZipFile.ExtractToDirectory(UndoDoor.FullPath(Folder, BeforeZip), unpacked);
        string aside = Path.Combine(staging, RestoreSwap.AsideName);
        Directory.CreateDirectory(aside);
        List<RestoreSwap.Move> moves = RestoreSwap.PlanCourseSwap(Course, Path.Combine(unpacked, Code), aside, Courses, RestoreSwap.KeptInPlace);
        int made = movesMade >= 0 ? movesMade : moves.Count(move => move.Out);
        for (int index = 0; index < made; index++)
            CourseRestorer.MoveEntry(Path.Combine(Courses, moves[index].From), Path.Combine(Courses, moves[index].To));
        RestoreRecord.Write(new RestoreRecord
        {
            Course = Code, Backup = Path.GetFileName(BeforeZip), From = "backups", Phase = RestoreRecord.Swapping,
            Moves = moves, Computer = ThisComputer.Id, Owner = GoneOwner, WrittenAt = RestoreRecord.MomentText(DateTime.UtcNow),
            JournalStep = journalStep, KeepsWhatWasReplaced = true,
        }, staging);
        return staging;
    }

    /// <summary>
    /// Runs <paramref name="meanwhile"/> while a settle of this program, on
    /// another thread, holds the course half moved (it waits inside its claim,
    /// on an event); then lets that settle finish.
    /// </summary>
    private void WhileASettleHereHoldsTheCourse(Action meanwhile)
    {
        using var inside = new ManualResetEventSlim(false);
        using var goOn = new ManualResetEventSlim(false);
        List<RestoreSettle.Settled>? settled = null;
        var seams = new RestoreSettle.Seams { JustAfterTheClaim = _ => { inside.Set(); goOn.Wait(TimeSpan.FromSeconds(60)); } };
        var settling = new Thread(() => settled = RestoreSettle.Settle(Courses, DateTime.UtcNow, seams));
        settling.Start();
        try
        {
            Assert.True(inside.Wait(TimeSpan.FromSeconds(60)));
            meanwhile();
        }
        finally
        {
            goOn.Set();
            settling.Join();
        }
        Assert.Single(settled!);
    }

    /// <summary>
    /// #1082: recovery judges no step whose course another settle of this
    /// program is putting right at that moment: the step stays in flight, the
    /// list is not cleared, and the next recovery, finding the course whole,
    /// settles it.
    /// </summary>
    [Fact]
    public void AStepWhoseCourseIsBeingSettledHereIsLeftForTheNextRecovery()
    {
        UndoJournal journal = Journal();
        MakeTheStep(journal);
        var stopping = new UndoSeams { StopsHere = (point, _) => point == "afterUndoing" };
        Assert.Equal(UndoOutcomeKind.StoppedByATest, new UndoDoor(journal, seams: stopping).Undo().Kind);
        long seq = journal.Read().Folded.Steps.Keys.Max();
        AKilledRestore(movesMade: 1, $"{journal.ComputerId()}-{seq}");

        UndoJournal afterTheKill = Journal(everyProcessIsGone: true);
        UndoRecoveryRun? run = null;
        WhileASettleHereHoldsTheCourse(() =>
            afterTheKill.WithLock(writer => { run = UndoRecovery.Run(writer, afterTheKill, true, false, null, null, null); }));

        Assert.Empty(run!.Settled);
        Assert.Equal(new UndoRefusal(UndoRefusalKind.CannotTellNow, "courses/" + Code), run.Left![seq]);
        Assert.True(journal.Read().Folded.Steps[seq].IsInFlight);

        afterTheKill.WithLock(writer => { UndoRecovery.Run(writer, afterTheKill, false, false, null, null, null); });
        Assert.False(journal.Read().Folded.Steps[seq].IsInFlight);
        Assert.Equal(ContentsAfter, ContentsOfTheCourse());
        Assert.Equal(UndoOutcomeKind.Undone, new UndoDoor(Journal()).Undo().Kind);
    }

    /// <summary>
    /// #1082, the review's L1: any unfinished step with a file in that course
    /// is left too, not only the one that restores it. Judged by the
    /// half-moved course, a step that made a page there read as never having
    /// taken effect, and the page stayed with no Undo.
    /// </summary>
    [Fact]
    public void AnotherStepInACourseBeingSettledHereIsLeftToo()
    {
        UndoJournal journal = Journal();
        ZipOf(ContentsBefore, BeforeZip, "before");
        WriteAll(Course, ContentsAfter);
        const string page = "courses/" + Code + "/made.md";
        byte[] text = Encoding.UTF8.GetBytes("a page the step made\n");
        var ops = new JsonArray(new JsonObject
        {
            ["kind"] = UndoOp.WriteFile, ["path"] = page, ["afterSha"] = UndoCheck.Sha(text), ["blobs"] = new JsonArray(UndoCheck.Sha(text)),
        });
        var stopping = new UndoSeams { StopsHere = (point, _) => point == "beforeApplied" };
        Assert.Equal(UndoOutcomeKind.StoppedByATest, new UndoDoor(journal, seams: stopping).Perform(new UndoOpsDraft
        {
            ActionKey = "newPage", MadeBy = "menu", WorkingFolder = Folder, Course = Code, Ops = ops, Blobs = new List<byte[]> { text },
        }).Kind);
        long seq = journal.Read().Folded.Steps.Keys.Max();
        Assert.True(File.Exists(UndoDoor.FullPath(Folder, page)));
        AKilledRestore(movesMade: -1, journalStep: null);
        Assert.False(File.Exists(UndoDoor.FullPath(Folder, page)));

        UndoJournal afterTheKill = Journal(everyProcessIsGone: true);
        UndoRecoveryRun? run = null;
        WhileASettleHereHoldsTheCourse(() =>
            afterTheKill.WithLock(writer => { run = UndoRecovery.Run(writer, afterTheKill, true, false, null, null, null); }));

        Assert.Empty(run!.Settled);
        Assert.True(journal.Read().Folded.Steps[seq].IsInFlight);

        afterTheKill.WithLock(writer => { UndoRecovery.Run(writer, afterTheKill, false, false, null, null, null); });
        Assert.True(File.Exists(UndoDoor.FullPath(Folder, page)));
        Assert.Equal(UndoStepState.Done, journal.Read().Folded.Steps[seq].State);
    }

    private const string OtherPagePath = "courses/MDM4U/notes.md";
    private const string OtherPageBefore = "notes before\n";
    private const string OtherPageAfter = "notes as the step left them\n";

    private string OtherPageText() => File.ReadAllText(UndoDoor.FullPath(Folder, OtherPagePath));

    /// <summary>
    /// (13, S4a's leftover: the mac's two-op test) An Undo of a step that holds
    /// the replaceContents and one page elsewhere, killed before anything
    /// moved, between the course and the page, and after both: recovery
    /// leaves the course and the page both as they were or both as the step
    /// left them, putting a course's contents back only by the restore the
    /// other way, and the list says which.
    /// </summary>
    [Theory]
    [InlineData("before the course")]
    [InlineData("between the course and the page")]
    [InlineData("after the page")]
    public void ATwoOpStepKilledAtEachPointIsAllOrNone(string point)
    {
        UndoJournal journal = Journal();
        UndoOp op = MakeTheStep(journal, withAnotherPage: true);
        var stopping = new UndoSeams { StopsHere = (stop, _) => stop == "afterUndoing" };
        Assert.Equal(UndoOutcomeKind.StoppedByATest, new UndoDoor(journal, seams: stopping).Undo().Kind);
        long seq = journal.Read().Folded.Steps.Keys.Max();
        if (point != "before the course")
            UndoReplaceContents.Perform(op, backward: true, Folder, $"{journal.ComputerId()}-{seq}");
        if (point == "after the page")
            File.WriteAllText(UndoDoor.FullPath(Folder, OtherPagePath), OtherPageBefore);

        UndoJournal afterTheKill = Journal(everyProcessIsGone: true);
        afterTheKill.WithLock(writer => { UndoRecovery.Run(writer, afterTheKill, true, false, null, null, null); });

        if (point == "after the page")
        {
            Assert.Equal(ContentsBefore, ContentsOfTheCourse());
            Assert.Equal(OtherPageBefore, OtherPageText());
            Assert.Equal(UndoOutcomeKind.Redone, new UndoDoor(Journal()).Redo().Kind);
            Assert.Equal(ContentsAfter, ContentsOfTheCourse());
            Assert.Equal(OtherPageAfter, OtherPageText());
        }
        else
        {
            Assert.Equal(ContentsAfter, ContentsOfTheCourse());
            Assert.Equal(OtherPageAfter, OtherPageText());
            Assert.Equal(UndoOutcomeKind.Undone, new UndoDoor(Journal()).Undo().Kind);
            Assert.Equal(ContentsBefore, ContentsOfTheCourse());
            Assert.Equal(OtherPageBefore, OtherPageText());
        }
    }
}
