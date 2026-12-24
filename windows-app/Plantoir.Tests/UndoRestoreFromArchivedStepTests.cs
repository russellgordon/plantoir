using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 S3 (the mac's u7-4, <c>UndoRestoreFromArchivedStepTests.swift</c>):
/// Restore for an archived course or section unpacks the archive once into
/// <c>courses/.internal/restoring/&lt;id&gt;/backup/</c> with a record at
/// <c>unpacking</c> (<c>from: archived</c>), then makes ONE step
/// <c>restoreFromArchive</c>: a <c>createTree</c> held by the archive and the
/// archive MOVED into the held place, all or none. Undo takes the folder out
/// and puts the archive back in Archived; Redo restores it again, reading the
/// archive at the move's <c>from</c>. The shelf's part of the
/// step is pinned by <c>ReferenceShelfTests</c>.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoRestoreFromArchivedStepTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-s3-");
    private readonly List<UndoTrailLine> _undoTrail = [];

    private const string Settings = "{\n  \"course_code\" : \"ICS3U\",\n  \"section_numbers\" : [1, 2]\n}\n";

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string Courses => Path.Combine(Folder, "courses");
    private string Place => Path.Combine(Courses, "ICS3U");
    private string Archived => Path.Combine(Courses, "_backups", "ICS3U");
    private string HeldPlace => Path.Combine(Courses, "_backups", ".plantoir-undo-held");
    private string ListFolder => Path.Combine(_root, "state", "undo");
    private string RemovalListFolder => Path.Combine(_root, "state", "undo-removal");

    // ---- Initializer ---------------------------------------------------------------

    public UndoRestoreFromArchivedStepTests()
    {
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_root, "activity.txt"));
        ObsidianFigureAddOns.CarriedPathForTesting.Value = ObsidianFigureAddOnsTests.VendorCarried;
        Directory.CreateDirectory(Path.Combine(Place, "section1"));
        Directory.CreateDirectory(Path.Combine(Place, "section2"));
        Directory.CreateDirectory(Path.Combine(Courses, ".internal"));
        File.WriteAllText(Path.Combine(Place, "course_config.json"), Settings);
        File.WriteAllText(Path.Combine(Place, "section1", "index.md"), "# Section 1\n");
        File.WriteAllText(Path.Combine(Place, "section2", "index.md"), "# Section 2\n");
        File.WriteAllText(Path.Combine(Folder, Workspace.MarkerLauncher), "");
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        CourseRestorer.WhileStaged = null;
        ObsidianFigureAddOns.CarriedPathForTesting.Value = null;
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private UndoForThisProcess List() => new(ListFolder, _undoTrail.Add);

    private Course TheCourse() => ScheduledRun.ReadCourse(Folder, "ICS3U")!;

    /// <summary>The course archived by Remove Course on a list of its own, so the restore's list holds only the restore.</summary>
    private ArchivedItem ArchiveTheCourse()
    {
        string archive = CourseArchiver.ArchiveAndRemoveCourse(TheCourse(), Courses, new UndoForThisProcess(RemovalListFolder, _ => { }));
        return TheArchivedItem(archive);
    }

    private ArchivedItem ArchiveSectionTwo()
    {
        string archive = CourseArchiver.ArchiveAndRemoveSection(TheCourse(), 2, Courses, new UndoForThisProcess(RemovalListFolder, _ => { }));
        return TheArchivedItem(archive);
    }

    private ArchivedItem TheArchivedItem(string archive)
    {
        foreach (ArchivedItem item in Workspace.FindArchivedItems(Folder))
        {
            if (string.Equals(Path.GetFullPath(item.FilePath), Path.GetFullPath(archive), StringComparison.OrdinalIgnoreCase)) return item;
        }
        throw new Xunit.Sdk.XunitException("the archive is not in the Archived list: " + archive);
    }

    private void Restore(ArchivedItem item, UndoForThisProcess list, UndoDoor? door = null)
    {
        var courses = new List<Course>();
        if (ScheduledRun.ReadCourse(Folder, "ICS3U") is { } course) courses.Add(course);
        CourseRestorer.Restore(item, Courses, courses, list, door);
    }

    private static UndoDoor Door(UndoForThisProcess list, string stopAt) =>
        new(list.Journal, list.Maintainers, seams: new UndoSeams { StopsHere = (at, _) => at == stopAt }, trail: list.Trail);

    private JsonObject TheStep()
    {
        JsonObject begin = Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
        return begin["step"]!.AsObject();
    }

    private static JsonObject OpOfKind(JsonObject step, string kind)
    {
        foreach (JsonNode? op in step["ops"]!.AsArray())
        {
            if ((string?)op!["kind"] == kind) return op.AsObject();
        }
        throw new Xunit.Sdk.XunitException("no " + kind + " op in the step");
    }

    private List<string> HeldZips() =>
        Directory.Exists(HeldPlace) ? new List<string>(Directory.EnumerateFiles(HeldPlace, "*.zip")) : [];

    private bool ListedInArchived(string archive)
    {
        foreach (ArchivedItem item in Workspace.FindArchivedItems(Folder))
        {
            if (string.Equals(Path.GetFullPath(item.FilePath), Path.GetFullPath(archive), StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private bool ArchivedListHoldsAHeldZip()
    {
        foreach (ArchivedItem item in Workspace.FindArchivedItems(Folder))
        {
            if (item.FilePath.Contains(".plantoir-undo-held", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private bool StagingIsGone()
    {
        string restoring = Path.Combine(Courses, ".internal", RestoreSwap.RestoringName);
        return !Directory.Exists(restoring) || !Directory.EnumerateFileSystemEntries(restoring).Any();
    }

    /// <summary>1. One step held by its archive; the archive moved into the held place, not deleted, and not listed in Archived.</summary>
    [Fact]
    public void RestoreIsOneStepHeldByItsArchive()
    {
        ArchivedItem item = ArchiveTheCourse();
        string archiveName = Path.GetFileName(item.FilePath);

        Restore(item, List());

        Assert.Equal("# Section 1\n", File.ReadAllText(Path.Combine(Place, "section1", "index.md")));
        JsonObject step = TheStep();
        Assert.Equal("restoreFromArchive", (string?)step["action"]!["key"]);
        Assert.Equal("menu", (string?)step["madeBy"]);
        Assert.Equal("course", (string?)step["holds"]);
        Assert.Null(step["section"]);
        JsonObject made = OpOfKind(step, "createTree");
        Assert.Equal("courses/ICS3U", (string?)made["path"]);
        Assert.Single(made["blobs"]!.AsArray());
        JsonObject heldBy = made["heldBy"]!.AsObject();
        Assert.Equal("courses/_backups/.plantoir-undo-held/" + archiveName, (string?)heldBy["zip"]);
        Assert.Equal("ICS3U", (string?)heldBy["inZip"]);
        JsonObject move = OpOfKind(step, "move");
        Assert.Equal("courses/_backups/ICS3U/" + archiveName, (string?)move["from"]);
        Assert.Equal("courses/_backups/.plantoir-undo-held/" + archiveName, (string?)move["to"]);
        Assert.Equal(new[] { archiveName }, HeldZips().ConvertAll(Path.GetFileName));
        Assert.False(File.Exists(item.FilePath), "the archive is moved, not left in Archived");
        Assert.False(ArchivedListHoldsAHeldZip(), "the held archive is listed in Archived");
        Assert.True(StagingIsGone(), "the staging folder is left behind");
    }

    /// <summary>2. Undo takes the course out and puts the archive back in Archived, byte for byte and listed.</summary>
    [Fact]
    public void UndoTakesTheCourseOutAndPutsTheArchiveBack()
    {
        ArchivedItem item = ArchiveTheCourse();
        byte[] archiveBytes = File.ReadAllBytes(item.FilePath);
        UndoForThisProcess list = List();
        Restore(item, list);

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);

        Assert.False(Directory.Exists(Place), "Undo left the course folder");
        Assert.True(File.ReadAllBytes(item.FilePath).AsSpan().SequenceEqual(archiveBytes), "the archive is not back byte for byte");
        Assert.True(ListedInArchived(item.FilePath));
        Assert.Empty(HeldZips());
    }

    /// <summary>3. Redo restores it again, reading the archive where it is now (the move's from), and holds it again.</summary>
    [Fact]
    public void RedoRestoresItAgain()
    {
        ArchivedItem item = ArchiveTheCourse();
        UndoForThisProcess list = List();
        Restore(item, list);
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);

        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);

        Assert.Equal("# Section 1\n", File.ReadAllText(Path.Combine(Place, "section1", "index.md")));
        Assert.False(File.Exists(item.FilePath));
        Assert.Single(HeldZips());
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.True(File.Exists(item.FilePath));
    }

    /// <summary>4. A section: one step with its section and the settings' section list; Undo and Redo.</summary>
    [Fact]
    public void ASectionIsOneStepAndUndoesAndRedoes()
    {
        ArchivedItem item = ArchiveSectionTwo();
        string afterRemoval = File.ReadAllText(Path.Combine(Place, "course_config.json"));
        UndoForThisProcess list = List();

        Restore(item, list);

        JsonObject step = TheStep();
        Assert.Equal("restoreFromArchive", (string?)step["action"]!["key"]);
        Assert.Equal(2, (int?)step["section"]);
        JsonObject made = OpOfKind(step, "createTree");
        Assert.Equal("courses/ICS3U/section2", (string?)made["path"]);
        Assert.Equal("section2", (string?)made["heldBy"]!["inZip"]);
        OpOfKind(step, "editJSON");
        Assert.Equal(new List<int> { 1, 2 }, TheCourse().Configuration.SectionNumbers);
        Assert.False(File.Exists(item.FilePath));

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.False(Directory.Exists(Path.Combine(Place, "section2")));
        Assert.Equal(afterRemoval, File.ReadAllText(Path.Combine(Place, "course_config.json")));
        Assert.True(ListedInArchived(item.FilePath));

        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        Assert.Equal("# Section 2\n", File.ReadAllText(Path.Combine(Place, "section2", "index.md")));
        Assert.False(File.Exists(item.FilePath));
    }

    /// <summary>5. Killed part way through the step: settled all or none; whole, or not there with the archive in Archived.</summary>
    [Theory]
    [InlineData("afterBegin", false)]
    [InlineData("beforeApplied", true)]
    public void KilledMidStepIsAllOrNone(string point, bool restored)
    {
        ArchivedItem item = ArchiveTheCourse();
        UndoForThisProcess list = List();

        Assert.ThrowsAny<UndoStepStoppedByATestException>(() => Restore(item, list, Door(list, point)));
        long seq = list.Journal.Read().Folded.Highest;
        new UndoDoor(list.Journal, list.Maintainers, trail: list.Trail).JudgeAtOnce(seq);

        Assert.Equal(restored, File.Exists(Path.Combine(Place, "section1", "index.md")));
        Assert.Equal(!restored, Directory.Exists(Place) is false);
        Assert.Equal(!restored, File.Exists(item.FilePath));
        Assert.Equal(restored, HeldZips().Count == 1);
    }

    /// <summary>
    /// 6. The held archive is deleted for good only when no step on the list
    /// names it: restored, undone, restored again from the same archive, the
    /// first step leaves the list but the second holds the very same zip.
    /// </summary>
    [Fact]
    public void TheHeldArchiveGoesOnlyWhenTheStepLeavesTheList()
    {
        ArchivedItem item = ArchiveTheCourse();
        UndoForThisProcess list = List();
        Restore(item, list);
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);

        Restore(TheArchivedItem(item.FilePath), list);

        string held = Assert.Single(HeldZips());
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.False(Directory.Exists(Place));
        Assert.True(File.Exists(item.FilePath), "the held archive went while a step on the list names it");
        Assert.False(File.Exists(held));
    }

    /// <summary>7. A page edited since the restore greys Undo (content made since); the archive stays held.</summary>
    [Fact]
    public void APageEditedSinceGreysUndo()
    {
        ArchivedItem item = ArchiveTheCourse();
        UndoForThisProcess list = List();
        Restore(item, list);
        Assert.Contains(UndoMadeFolderCheck.Answers(list.Journal), answer => answer.Answer == UndoMadeFolderCheck.Answer.NothingMadeSince);

        File.WriteAllText(Path.Combine(Place, "section1", "index.md"), "# Section 1, edited\n");

        Assert.Contains(UndoMadeFolderCheck.Answers(list.Journal), answer => answer.Answer == UndoMadeFolderCheck.Answer.ContentMadeSince);
        Assert.Single(HeldZips());
    }

    /// <summary>8. Redo is not available once the archive back in Archived is gone; nothing is made.</summary>
    [Fact]
    public void RedoIsNotAvailableOnceTheArchiveIsGone()
    {
        ArchivedItem item = ArchiveTheCourse();
        UndoForThisProcess list = List();
        Restore(item, list);
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        File.Delete(item.FilePath);

        Assert.Equal(UndoOutcomeKind.NotAvailable, list.Door().Redo().Kind);

        Assert.False(Directory.Exists(Place));
    }

    /// <summary>9. The staging record is written, at unpacking and from archived, before the unpack; the staging goes after.</summary>
    [Fact]
    public void TheStagingRecordIsWrittenBeforeTheUnpack()
    {
        ArchivedItem item = ArchiveTheCourse();
        RestoreRecord? seen = null;
        bool unpackedYet = true;
        CourseRestorer.WhileStaged = staging =>
        {
            seen = RestoreRecord.Read(Path.Combine(staging, RestoreRecord.FileName));
            unpackedYet = Directory.Exists(Path.Combine(staging, RestoreSwap.UnpackName, "ICS3U"));
        };

        Restore(item, List());

        Assert.NotNull(seen);
        Assert.Equal("archived", seen!.From);
        Assert.Equal(RestoreRecord.Unpacking, seen.Phase);
        Assert.Equal("ICS3U", seen.Course);
        Assert.False(unpackedYet, "the record was written after the unpack");
        Assert.True(StagingIsGone());
    }

    /// <summary>
    /// 10. A folder with the course's name that is no course in the sidebar refuses (a course that is
    /// there moves to Archived first, #1162), in the contract's words (ruling 217 number 3): nothing
    /// moves, the archive stays in Archived, no step.
    /// </summary>
    [Fact]
    public void ACourseAlreadyThereRefusesAndMovesNothing()
    {
        ArchivedItem item = ArchiveTheCourse();
        Directory.CreateDirectory(Place);

        var refused = Assert.Throws<CourseRestorer.FolderInTheWayException>(() => Restore(item, List()));

        JsonNode wording = ContractLoader.LoadJson("course-management.json")["backups"]!["restoreWholeCourse"]!["wording"]!;
        Assert.Equal(wording["folderInTheWay"]!.ToString().Replace("{CODE}", "ICS3U"), refused.Message);
        Assert.True(File.Exists(item.FilePath));
        Assert.Empty(HeldZips());
        Assert.Empty(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
    }

    /// <summary>11. Another change holding the list refuses with the restore's Round 27 sentence; nothing moves, the archive stays in Archived.</summary>
    [Fact]
    public void ARestoreRefusedForAnotherChangeSaysItsSentence()
    {
        ArchivedItem item = ArchiveTheCourse();
        UndoForThisProcess list = List();
        Exception refused;
        Directory.CreateDirectory(ListFolder);
        using (UndoLock.Take(list.Journal.LockPath, UndoJournal.LiveWait, new UndoProcessMemory()))
            refused = Assert.ThrowsAny<Exception>(() => Restore(item, list));

        Assert.Equal(RefusedForAnotherChange.Said(RefusedForAnotherChange.RestoreCourse("ICS3U", listIsBusy: true)), refused.Message);
        Assert.False(Directory.Exists(Place));
        Assert.True(ListedInArchived(item.FilePath));
        Assert.Empty(HeldZips());
        Assert.True(StagingIsGone());
    }

    // ---- #949 S3 review (M1, L1): the line a restore that does not go ahead leaves, and the rename record ----

    private string TrailText() => File.Exists(Path.Combine(_root, "activity.txt")) ? File.ReadAllText(Path.Combine(_root, "activity.txt")) : "";

    /// <summary>The archive's course settings replaced by text that is not JSON.</summary>
    private static void SpoilTheSettingsIn(string archive)
    {
        using var zip = System.IO.Compression.ZipFile.Open(archive, System.IO.Compression.ZipArchiveMode.Update);
        System.IO.Compression.ZipArchiveEntry? settings = null;
        foreach (System.IO.Compression.ZipArchiveEntry entry in zip.Entries)
        {
            if (entry.FullName.Replace('\\', '/').EndsWith("/course_config.json", StringComparison.Ordinal)
                && entry.FullName.Replace('\\', '/').Split('/').Length == 2) settings = entry;
        }
        Assert.NotNull(settings);
        string name = settings!.FullName;
        settings.Delete();
        using var writer = new StreamWriter(zip.CreateEntry(name).Open());
        writer.Write("{ not settings");
    }

    /// <summary>12. Settings that cannot be read: the archive's sentence, its "left as it was" line, nothing moved. RED before: no line.</summary>
    [Fact]
    public void UnreadableSettingsLeaveTheLineAndEverythingAsItWas()
    {
        ArchivedItem item = ArchiveTheCourse();
        SpoilTheSettingsIn(item.FilePath);

        Assert.Throws<CourseRestorer.BackupSettingsUnreadable>(() => Restore(item, List()));

        string trail = TrailText();
        Assert.Contains(Path.GetFileName(item.FilePath), trail);
        Assert.Contains(WholeCourseRestoreTrail.Phrase(WholeCourseRestoreTrail.DidNotGoAhead.Unreadable), trail);
        Assert.False(Directory.Exists(Place));
        Assert.True(ListedInArchived(item.FilePath));
        Assert.Empty(HeldZips());
        Assert.True(StagingIsGone());
    }

    /// <summary>13. Another restore of the course holding it: refused, its line written once, nothing moved. RED before: no line.</summary>
    [Fact]
    public void AnotherRestoreOfTheCourseRefusesThisOne()
    {
        ArchivedItem item = ArchiveTheCourse();
        // The other restore holds the course on a thread of its own, as a second
        // restore does: the hold is a mutex, which the thread that holds it may
        // take again, so a hold on the test's own thread is not another restore.
        using var held = new ManualResetEventSlim();
        using var letGo = new ManualResetEventSlim();
        bool otherHeldIt = false;
        var otherRestore = new Thread(() =>
        {
            RestoreSwap.CourseHold? other = RestoreSwap.HoldTheCourse("ICS3U", Path.GetFullPath(Courses));
            otherHeldIt = other is not null;
            held.Set();
            letGo.Wait();
            if (other is not null) RestoreSwap.LetGo(other);
        });
        otherRestore.Start();
        held.Wait();
        try
        {
            Assert.True(otherHeldIt);
            Assert.Throws<CourseRestorer.RestoreException>(() => Restore(item, List()));
        }
        finally
        {
            letGo.Set();
            otherRestore.Join();
        }

        string trail = TrailText();
        string phrase = WholeCourseRestoreTrail.Phrase(WholeCourseRestoreTrail.DidNotGoAhead.AnotherRestore);
        Assert.Contains(phrase, trail);
        Assert.Equal(trail.IndexOf(phrase, StringComparison.Ordinal), trail.LastIndexOf(phrase, StringComparison.Ordinal));
        Assert.False(Directory.Exists(Place));
        Assert.True(ListedInArchived(item.FilePath));
    }

    /// <summary>14. A unit-word rename record left from before the removal is cleared by the restore (the mac's test 11). RED before: it stayed.</summary>
    [Fact]
    public void TheRenameRecordIsCleared()
    {
        ArchivedItem item = ArchiveTheCourse();
        string record = Path.Combine(Courses, ".internal", "renames", "ICS3U.unit-word.json");
        Directory.CreateDirectory(Path.GetDirectoryName(record)!);
        File.WriteAllText(record, "{\"from\":\"Unit\",\"to\":\"Module\"}");

        Restore(item, List());

        Assert.True(Directory.Exists(Place));
        Assert.False(File.Exists(record));
    }
}
