using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #1002, ruling 269.2 (<c>referenceCourses.groups.archived.delete</c>): a
/// group in Archived is deleted whole as one archive is. Every archive goes to
/// the Recycle Bin as ONE Undo step, one Undo brings the group back with all of
/// them, and the questions already approved are asked once, before anything
/// goes. Every test has a stand-in Recycle Bin folder, never the real one.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class DeleteArchivedGroupTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string First = "ICS3U-2025_2026-12-23_070001.zip";
    private const string Second = "ICS4U-2025_2026-12-23_070000.zip";
    private const string GroupName = "From colleagues";
    private const int FirstSize = 100;
    private const int SecondSize = 40;

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-delete-archived-group-");
    private readonly UndoForThisProcess _list;

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string Courses => Workspace.CoursesDirectory(Folder);
    private string BinFolder => Path.Combine(_root, "Recycle Bin");
    private static JsonObject Words => ContractLoader.LoadJson("course-management.json")["deleteArchive"]!.AsObject();

    // ---- Initializer ---------------------------------------------------------------

    public DeleteArchivedGroupTests()
    {
        CourseActivity.Reset();
        _list = new UndoForThisProcess(Path.Combine(_root, "undo"), null);
        Write(First, FirstSize);
        Write(Second, SecondSize);
        Directory.CreateDirectory(Path.Combine(Courses, ".internal"));
        File.WriteAllText(ReferenceShelfStore.FilePath(Courses),
            "{\"version\": 1, \"groups\": [{\"id\": \"g-2\", \"name\": \"Older\"}], \"placements\": {}, \"archivedGroups\": {"
            + $"\"{First}\": {{\"id\": \"g-1\", \"name\": \"{GroupName}\"}}, \"{Second}\": {{\"id\": \"g-1\", \"name\": \"{GroupName}\"}}}}}}");
    }

    public void Dispose()
    {
        CourseActivity.Reset();
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    // ---- Functions: helpers --------------------------------------------------------

    private string At(string archive) => Path.Combine(Courses, "_backups", archive[..archive.IndexOf('_')], archive);

    private void Write(string archive, int size)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(At(archive))!);
        File.WriteAllText(At(archive), archive.PadRight(size, '.'));
    }

    private bool IsInTheBin(string archive) => File.Exists(Path.Combine(BinFolder, archive));

    private UndoStandInRecycleBin Bin(long? limit = long.MaxValue) => new(BinFolder) { Limit = limit };

    /// <summary>The group as Archived shows it from the disk; null when it shows none.</summary>
    private ArchivedShelf.Group? Shown() =>
        ArchivedShelf.Rows(Workspace.FindArchivedItems(Folder), ReferenceShelfStore.Read(Courses).Arrangement.ArchivedGroups)
            .OfType<ArchivedShelf.Group>().SingleOrDefault();

    private ArchivedShelf.Group TheGroup()
    {
        ArchivedShelf.Group group = Assert.IsType<ArchivedShelf.Group>(Shown());
        Assert.Equal(GroupName, group.Title);
        Assert.Equal([First, Second], NamesOf(group.Items));
        return group;
    }

    private static List<string> NamesOf(IEnumerable<ArchivedItem> items) => items.Select(item => Path.GetFileName(item.FilePath)).ToList();

    private ArchiveDeleter.GroupOutcome Delete(ArchivedShelf.Group group, IUndoRecycleBin bin, ArchiveDeleter.GroupQuestion? answered = null,
                                               string[]? inOneDrive = null, string[]? elsewhere = null) =>
        ArchiveDeleter.DeleteGroup(group, Folder, answered, _list.Door(), bin,
            path => inOneDrive?.Contains(Path.GetFileName(path)) == true, path => elsewhere?.Contains(Path.GetFileName(path)) == true);

    private List<UndoStep> Steps() => _list.Journal.Read().Folded.Steps.Values.Select(step => step.Step).ToList();

    private void AssertNothingWasDone()
    {
        TheGroup();
        Assert.False(Directory.Exists(BinFolder), "something was sent before the question");
        Assert.Empty(Steps());
    }

    private UndoOutcomeKind Move(bool backward) => (backward ? _list.Door().Undo() : _list.Door().Redo()).Kind;

    // ---- Functions: one step -------------------------------------------------------

    /// <summary>Nothing asked, every archive in the Recycle Bin, one step of one trash op each, and the shelf's file not touched.</summary>
    [Fact]
    public void TheWholeGroupGoesInOneStepAndNothingIsAsked()
    {
        byte[] shelf = File.ReadAllBytes(ReferenceShelfStore.FilePath(Courses));
        ArchiveDeleter.GroupOutcome outcome = Delete(TheGroup(), Bin());
        Assert.Null(outcome.Question);
        Assert.Null(outcome.Problem);
        Assert.Equal([First, Second], NamesOf(outcome.Moved));
        Assert.Empty(outcome.DeletedForGood);
        Assert.True(IsInTheBin(First) && IsInTheBin(Second), "an archive was deleted for good");
        Assert.Null(Shown());
        UndoStep step = Assert.Single(Steps());
        Assert.Equal("deleteArchive", step.ActionKey);
        Assert.Equal([UndoOp.Trash, UndoOp.Trash], step.Ops.Select(op => op.Kind));
        Assert.Null(step.Course);   // of two courses
        Assert.Equal(shelf, File.ReadAllBytes(ReferenceShelfStore.FilePath(Courses)));
        Assert.Equal(["moved the archive of ICS3U-2025 to the Recycle Bin: " + First, "moved the archive of ICS4U-2025 to the Recycle Bin: " + Second],
            ArchiveDeleter.TrailLines(outcome));
    }

    /// <summary>One Undo brings back the group and every archive in it; one Redo sends them all again.</summary>
    [Fact]
    public void OneUndoBringsBackTheGroupAndEveryArchiveInIt()
    {
        byte[] first = File.ReadAllBytes(At(First)), second = File.ReadAllBytes(At(Second));
        Delete(TheGroup(), Bin());
        Assert.Equal(UndoOutcomeKind.Undone, Move(backward: true));
        TheGroup();
        Assert.Equal(first, File.ReadAllBytes(At(First)));
        Assert.Equal(second, File.ReadAllBytes(At(Second)));
        Assert.Equal(UndoOutcomeKind.Redone, Move(backward: false));
        Assert.Null(Shown());
    }

    /// <summary>A change to another group, which drops what the shelf's file says of archives that are gone, is undone first, and the group still comes back.</summary>
    [Fact]
    public void TheGroupComesBackAfterAnotherGroupWasRenamedMeanwhile()
    {
        Delete(TheGroup(), Bin());
        Assert.Null(ReferenceShelfStore.RenameGroup(new ReferenceShelf.Place.Made("g-2"), "Older courses", Courses, _list));
        Assert.Empty(ReferenceShelfStore.Read(Courses).Arrangement.ArchivedGroups);
        Assert.Equal(UndoOutcomeKind.Undone, Move(backward: true));
        Assert.Equal(UndoOutcomeKind.Undone, Move(backward: true));
        TheGroup();
    }

    // ---- Functions: what is asked first ----------------------------------------------

    /// <summary>
    /// A drive that does not use the Recycle Bin: one question, saying how many,
    /// which group and that reason, with nothing done; Delete removes them all
    /// with no step.
    /// </summary>
    [Fact]
    public void ADriveWithNoRecycleBinAsksOnceAndNamesTheGroup()
    {
        ArchivedShelf.Group group = TheGroup();
        ArchiveDeleter.GroupQuestion question = Assert.IsType<ArchiveDeleter.GroupQuestion>(Delete(group, Bin(limit: null)).Question);
        Assert.Equal(new BackupDeleteWording.QuestionWords("Are you sure you want to delete the 2 archives in “From colleagues”?",
            "This drive does not use the Recycle Bin, so Undo can’t bring the archives back.\n\nThey will be deleted immediately."), question.Words);
        Assert.Null(question.OnlineOnlyMessage);
        Assert.Equal([First, Second], NamesOf(question.ForGood));
        AssertNothingWasDone();

        ArchiveDeleter.GroupOutcome outcome = Delete(group, Bin(limit: null), question);
        Assert.Null(outcome.Question);
        Assert.Null(outcome.Problem);
        Assert.Equal([First, Second], NamesOf(outcome.DeletedForGood));
        Assert.Null(Shown());
        Assert.Empty(Steps());
        Assert.Equal(["deleted the archive of ICS3U-2025: " + First, "deleted the archive of ICS4U-2025: " + Second], ArchiveDeleter.TrailLines(outcome));
    }

    /// <summary>A drive that uses the Recycle Bin, and archives too big for it: the same question with the other reason.</summary>
    [Fact]
    public void ArchivesTooBigForTheRecycleBinAreAskedAboutWithThatReason()
    {
        ArchiveDeleter.GroupQuestion question = Assert.IsType<ArchiveDeleter.GroupQuestion>(Delete(TheGroup(), Bin(limit: SecondSize - 1)).Question);
        Assert.Equal(new BackupDeleteWording.QuestionWords("Are you sure you want to delete the 2 archives in “From colleagues”?",
            "The archives are too big for the Recycle Bin, so Undo can’t bring them back.\n\nThey will be deleted immediately."), question.Words);
        Assert.Equal([First, Second], NamesOf(question.ForGood));
        AssertNothingWasDone();
    }

    /// <summary>One archive too big for the Recycle Bin: asked about by its own name before the other goes; then that one goes for good and the other is the step.</summary>
    [Fact]
    public void AnArchiveTooBigForTheRecycleBinIsAskedAboutBeforeAnyGoes()
    {
        ArchivedShelf.Group group = TheGroup();
        ArchiveDeleter.GroupQuestion question = Assert.IsType<ArchiveDeleter.GroupQuestion>(Delete(group, Bin(limit: FirstSize - 1)).Question);
        Assert.Equal(First, question.Name);
        Assert.Equal(new BackupDeleteWording.QuestionWords("Are you sure you want to delete “" + First + "”?",
            "The archive is too big for the Recycle Bin, so Undo can’t bring it back.\n\nIt will be deleted immediately."), question.Words);   // one archive's words, not several's
        Assert.Equal([First], NamesOf(question.ForGood));
        AssertNothingWasDone();

        ArchiveDeleter.GroupOutcome outcome = Delete(group, Bin(limit: FirstSize - 1), question);
        Assert.Equal([First], NamesOf(outcome.DeletedForGood));
        Assert.Equal([Second], NamesOf(outcome.Moved));
        Assert.False(IsInTheBin(First));
        Assert.True(IsInTheBin(Second));
        Assert.Single(Assert.Single(Steps()).Ops);
    }

    /// <summary>Two that each fit and do not fit together: the second would push the first out of the Recycle Bin, so it is asked about.</summary>
    [Fact]
    public void ArchivesThatDoNotFitTogetherAreAskedAboutToo()
    {
        ArchiveDeleter.GroupQuestion question =
            Assert.IsType<ArchiveDeleter.GroupQuestion>(Delete(TheGroup(), Bin(limit: FirstSize + SecondSize - 1)).Question);
        Assert.Equal([Second], NamesOf(question.ForGood));
        AssertNothingWasDone();
        Assert.Null(Delete(TheGroup(), Bin(limit: FirstSize + SecondSize)).Question);
    }

    /// <summary>Archives kept online only: one question for the group in the contract's words, by how many and by which service.</summary>
    [Fact]
    public void ArchivesKeptOnlineOnlyAreAskedAboutOnceInTheContractsWords()
    {
        ArchivedShelf.Group group = TheGroup();
        string Said(string key) => Words[key]!.GetValue<string>().Replace("{total}", "2");
        (string[]? InOneDrive, string[]? Elsewhere, string Expected)[] cases =
        [
            ([Second], null, Said("oneDriveOnlineOnlySeveralOne")),
            ([First, Second], null, Said("oneDriveOnlineOnlySeveralAll")),
            (null, [Second], Said("anotherServiceOnlineOnlySeveralOne")),
            (null, [First, Second], Said("anotherServiceOnlineOnlySeveralAll")),
        ];
        foreach ((string[]? inOneDrive, string[]? elsewhere, string expected) in cases)
        {
            ArchiveDeleter.GroupQuestion question =
                Assert.IsType<ArchiveDeleter.GroupQuestion>(Delete(group, Bin(), inOneDrive: inOneDrive, elsewhere: elsewhere).Question);
            Assert.Equal(expected, question.OnlineOnlyMessage);
            Assert.Null(question.Words);
            Assert.Equal(inOneDrive ?? elsewhere!, NamesOf(question.ForGood));
            AssertNothingWasDone();
        }
        Assert.Equal(Words["oneDriveOnlineOnlySeveralSome"]!.GetValue<string>().Replace("{count}", "2").Replace("{total}", "3"),
            BackupDeleteWording.ArchivesOnlineOnlyMessage(2, 3, anotherService: false));
        Assert.Equal(Words["anotherServiceOnlineOnlySeveralSome"]!.GetValue<string>().Replace("{count}", "2").Replace("{total}", "3"),
            BackupDeleteWording.ArchivesOnlineOnlyMessage(2, 3, anotherService: true));
    }

    /// <summary>After Delete in that question, those go for good and the rest are one step, which Undo brings back to the group.</summary>
    [Fact]
    public void AfterTheQuestionTheRestIsStillOneStep()
    {
        ArchivedShelf.Group group = TheGroup();
        ArchiveDeleter.GroupQuestion question = Delete(group, Bin(), inOneDrive: [Second]).Question!;
        ArchiveDeleter.GroupOutcome outcome = Delete(group, Bin(), question, inOneDrive: [Second]);
        Assert.Null(outcome.Question);
        Assert.Equal([First], NamesOf(outcome.Moved));
        Assert.Equal([Second], NamesOf(outcome.DeletedForGood));
        Assert.Equal(UndoOutcomeKind.Undone, Move(backward: true));
        Assert.Equal([First], NamesOf(Shown()!.Items));
    }

    // ---- Functions: what could not go ------------------------------------------------

    /// <summary>One archive another program holds: it stays in the group and is said, and never stops the other.</summary>
    [Fact]
    public void OneThatCannotBeMovedStaysInTheGroupAndIsSaid()
    {
        var bin = new UndoBinForSeveral(Bin());
        bin.FailsFor[First] = new IOException("The file is in use.");
        ArchiveDeleter.GroupOutcome outcome = Delete(TheGroup(), bin);
        Assert.Equal([Second], NamesOf(outcome.Moved));
        Assert.Equal("1 archive could not be deleted: The file is in use.", outcome.Problem);
        Assert.Equal([First], NamesOf(Shown()!.Items));
        Assert.Single(ArchiveDeleter.TrailLines(outcome));
        Assert.Equal(UndoOutcomeKind.Undone, Move(backward: true));
        TheGroup();
    }

    /// <summary>Both left: the count, and the first one's reason alone.</summary>
    [Fact]
    public void SeveralThatCannotBeMovedAreCounted()
    {
        var bin = new UndoStandInRecycleBin(BinFolder) { Fails = new UnauthorizedAccessException("Access to the path is denied.") };
        ArchiveDeleter.GroupOutcome outcome = Delete(TheGroup(), bin);
        Assert.Equal("2 archives could not be deleted: Access to the path is denied.", outcome.Problem);
        Assert.Empty(outcome.Moved);
        Assert.Empty(Steps());
        TheGroup();
    }

    /// <summary>The Undo list busy: nothing goes, not even what the teacher agreed to delete for good, and the command named is for all that are left.</summary>
    [Fact]
    public void WhileAnotherChangeIsBeingSavedEveryArchiveIsLeft()
    {
        ArchivedShelf.Group group = TheGroup();
        ArchiveDeleter.GroupQuestion question = Delete(group, Bin(), inOneDrive: [First]).Question!;
        ArchiveDeleter.GroupOutcome outcome;
        using (new UndoLockHolder(new UndoJournal(Path.Combine(_root, "undo"), TimeProvider.System, UndoJournalChecks.ProcessIsAlive,
                   step => UndoJournalChecks.FolderIsReachable(step, TimeProvider.System), memory: new UndoProcessMemory())))
        {
            outcome = Delete(group, Bin(), question, inOneDrive: [First]);
        }
        Assert.Equal("2 archives could not be deleted: Another change was still being saved, so the archives were left where they were. "
                     + "Try Delete 2 Archives again in a moment.", outcome.Problem);
        Assert.Empty(outcome.DeletedForGood);
        TheGroup();
    }

    /// <summary>One already gone from disk: the other goes, and nothing is said.</summary>
    [Fact]
    public void OneAlreadyGoneIsNotSaid()
    {
        ArchivedShelf.Group group = TheGroup();
        File.Delete(At(Second));
        ArchiveDeleter.GroupOutcome outcome = Delete(group, Bin());
        Assert.Equal([First], NamesOf(outcome.Moved));
        Assert.Null(outcome.Problem);
        Assert.Null(Shown());
    }

    // ---- Functions: the words and the doors ------------------------------------------

    /// <summary>
    /// Every word of <c>deletingForGood</c> that is for Windows, by enumeration:
    /// the title, what will happen, and each reason not marked for the Mac alone.
    /// </summary>
    [Fact]
    public void TheQuestionAboutSeveralIsTheContracts()
    {
        JsonObject contract = ContractLoader.LoadJson("course-management.json")["deletingForGood"]!.AsObject();
        var expected = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string asked in new[] { "severalArchives", "oneArchive", "oneBackup" })
        {
            foreach ((string key, JsonNode? words) in contract[asked]!.AsObject()) expected[asked + "." + key] = words!.GetValue<string>();
        }
        foreach ((string reason, JsonNode? held) in contract["reasons"]!.AsObject())
        {
            if (held!["platform"]!.GetValue<string>() == "mac") continue;
            foreach ((string key, JsonNode? words) in held.AsObject())
            {
                if (key is not ("platform" or "when")) expected[$"reasons.{reason}.{key}"] = words!.GetValue<string>();
            }
        }
        Assert.Equal(10, expected.Count);
        foreach ((string key, string words) in expected) Assert.Equal(words, BackupDeleteWording.ForGoodKey(key));

        BackupDeleteWording.QuestionWords Said(WhyNotInTheRecycleBin why) => BackupDeleteWording.SeveralArchivesForGood(3, "Older", why);
        string title = expected["severalArchives.title"].Replace("{count}", "3").Replace("{group}", "Older"), then = "\n\n" + expected["severalArchives.then"];
        Assert.Equal(new BackupDeleteWording.QuestionWords(title, expected["reasons.driveDoesNotUseTheRecycleBin.severalArchives"] + then),
            Said(WhyNotInTheRecycleBin.DriveDoesNotUseIt));
        Assert.Equal(new BackupDeleteWording.QuestionWords(title, expected["reasons.tooBigForTheRecycleBin.severalArchives"] + then),
            Said(WhyNotInTheRecycleBin.TooBig));
    }

    /// <summary>The question about one archive and the one about one backup (ruling 281.4): the file's name, then the contract's reason, then what will happen.</summary>
    [Fact]
    public void TheQuestionsAboutOneAreTheContracts()
    {
        JsonNode contract = ContractLoader.LoadJson("course-management.json");
        string title = contract["deleteBackup"]!["noTrashQuestion"]!["title"]!.GetValue<string>().Replace("{fileName}", First);
        JsonNode words = contract["deletingForGood"]!;
        (WhyNotInTheRecycleBin Why, string Reason)[] reasons =
        [
            (WhyNotInTheRecycleBin.DriveDoesNotUseIt, "driveDoesNotUseTheRecycleBin"), (WhyNotInTheRecycleBin.TooBig, "tooBigForTheRecycleBin"),
        ];
        foreach ((WhyNotInTheRecycleBin why, string reason) in reasons)
        {
            BackupDeleteWording.QuestionWords Expected(string asked) =>
                new(title, words["reasons"]![reason]![asked]!.GetValue<string>() + "\n\n" + words[asked]!["then"]!.GetValue<string>());
            Assert.Equal(Expected("oneArchive"), BackupDeleteWording.OneArchiveForGood(First, why));
            Assert.Equal(Expected("oneBackup"), BackupDeleteWording.OneBackupForGood(First, why));
        }
    }

    [Fact]
    public void TheCommandNamesTheNumberInTheContractsWords()
    {
        Assert.Equal("Delete Archive", BackupDeleteWording.DeleteArchivesCommand(1));
        Assert.Equal("Delete 2 Archives", BackupDeleteWording.DeleteArchivesCommand(2));
        Assert.Equal(Words["titleSeveral"]!.GetValue<string>().Replace("{count}", "12"), BackupDeleteWording.DeleteArchivesCommand(12));
        Assert.Equal(Words["couldNotDeleteSeveralTitle"]!.GetValue<string>(), BackupProblemTitle.DeletingArchives);
        // The Course menu's letter is in both of its titles.
        MenuAccessKeys.Line line = MenuAccessKeys.Menus.Single(menu => menu.Name == "Course").Lines.Single(one => one.Id == "courseDeleteArchive");
        Assert.Equal(new[] { "Delete Archive", "Delete 2 Archives" }, line.Titles);
    }

    private static string Source(params string[] parts) => Regex.Replace(
        File.ReadAllText(Path.Combine([ContractLoader.RepositoryRoot, "windows-app", "Plantoir", .. parts])), @"\s+", " ");

    /// <summary>The page, the row's menu, the Course menu and so the Delete key: one command, one title, waiting for the folder and for a restore that reads the archive.</summary>
    [Fact]
    public void EveryDoorRunsTheOneDelete()
    {
        string pane = Source("Views", "SidebarPane.ArchivedGroups.cs"), menus = Source("MainWindow.Menus.cs");
        Assert.Contains("MenuItem(BackupDeleteWording.DeleteArchivesCommand(group.Items.Count), Glyphs.Remove, Selecting(row, () => DeleteArchivedGroup(group)));", pane);
        Assert.Contains("menu.Items.Add(new MenuFlyoutSeparator()); menu.Items.Add(delete); ReadsAgainWhileOpen(menu, () => delete.IsEnabled = !DeleteArchivedGroupWaits(group));", pane);
        Assert.Contains("BackupDeleteWording.DeleteArchivesCommand(group.Items.Count), () => Sidebar.DeleteArchivedGroup(group), "
                        + "actionEnabled: groupEnabled, secondEnabled: !_deleteArchiveWaitsAsDrawn,", Source("MainWindow.xaml.cs"));
        Assert.Contains("else if (ArchivedGroupNamed(row) is { } groupToDelete) DeleteArchivedGroup(groupToDelete);", Source("Views", "SidebarPane.Menus.cs"));
        Assert.Contains("((MenuFlyoutItem)_ruled[Item.DeleteArchive]).Text = Sidebar.DeleteArchiveTitleFor(RowToActOn);", menus);
        Assert.Contains("BackupDeleteWording.DeleteArchivesCommand(ArchivedGroupNamed(selection)?.Items.Count ?? 1);", pane);
    }

    /// <summary>
    /// A group of one is that archive's own delete. Otherwise nothing is asked
    /// before the delete, one question after it, and the answer goes back to the
    /// same delete; the window lets go of a group that is gone, one deleted by
    /// its only archive included.
    /// </summary>
    [Fact]
    public void TheWindowAsksOnlyWhatTheDeleteSays()
    {
        string pane = Source("Views", "SidebarPane.ArchivedGroups.cs");
        string body = pane[pane.IndexOf("public async void DeleteArchivedGroup(", StringComparison.Ordinal)..pane.IndexOf("private void LetGoOfAnArchivedGroupThatIsGone()", StringComparison.Ordinal)];
        Assert.Contains("if (group.Items.Count == 1) { DeleteArchive(group.Items[0]); return; }", body);
        string before = body[..body.IndexOf("await Task.Run(() => ArchiveDeleter.DeleteGroup(group, askedIn, answered: null));", StringComparison.Ordinal)];
        foreach (string asking in new[] { "ContentDialog", "ShowDialogSafelyAsync", "ShowError", "TheTeacherChose" }) Assert.DoesNotContain(asking, before);
        Assert.Contains("if (_aDeleteIsUnderWay) return; _aDeleteIsUnderWay = true;", before);
        Assert.Contains("if (!await TheTeacherChoseDeleteForGood(askedIn, question.OnlineOnlyMessage, question.Words)) return; "
                        + "outcome = await Task.Run(() => ArchiveDeleter.DeleteGroup(group, askedIn, answered: question));", body);
        Assert.Contains("if (!TheFolderMovedUnderThisConfirmation(askedIn)) {", body);
        Assert.Contains("Workspace.Reload(); LetGoOfAnArchivedGroupThatIsGone(); _window.ApplyState();", body);
        Assert.Contains("finally { _aDeleteIsUnderWay = false; }", body);
        Assert.Contains("Workspace.Reload(); LetGoOfAnArchivedGroupThatIsGone();", Source("Views", "SidebarPane.xaml.cs"));
    }
}
