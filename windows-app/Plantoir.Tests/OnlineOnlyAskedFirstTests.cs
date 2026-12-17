using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #899 Win-39, Round 28: before Delete Backup, Delete Backups or Delete
/// Archive removes a file kept online only, the teacher is asked once, in the
/// ruled words for that thing, number and service; Delete removes everything
/// chosen, Cancel nothing; what Undo can bring back is still a step. Also
/// Round 28 number 4's words for an Undo or Redo of Rename Course when
/// Obsidian did not close.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class OnlineOnlyAskedFirstTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string First = "ICS3U_backup_2026-12-01_090000.zip";
    private const string Second = "ICS3U_backup_2026-12-08_090000.zip";
    private const string Third = "ICS3U_backup_2026-12-15_090000.zip";
    private const string ArchiveName = "ICS3U-section2_2026-12-01_090000.zip";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-899-win-39-");
    private readonly UndoProcessMemory _memory = new();

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string Courses => Workspace.CoursesDirectory(Folder);
    private string Backups => CourseArchiver.BackupsDirectory(Courses, "ICS3U");
    private string ArchivePath => Path.Combine(Courses, "_backups", "ICS3U", ArchiveName);

    // ---- Initializer ---------------------------------------------------------------

    public OnlineOnlyAskedFirstTests()
    {
        Directory.CreateDirectory(Backups);
        foreach (string name in new[] { First, Second, Third }) File.WriteAllText(Path.Combine(Backups, name), "PK " + name + "\n");
        Directory.CreateDirectory(Path.GetDirectoryName(ArchivePath)!);
        File.WriteAllText(ArchivePath, "PK " + ArchiveName + "\n");
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    // ---- Functions: several backups, OneDrive ---------------------------------------

    [Fact]
    public void SeveralWithSomeInOneDriveAreAskedOnceBeforeAnythingIsDeleted()
    {
        UndoJournal journal = Journal();
        var bin = new UndoStandInRecycleBin(Path.Combine(_root, "Recycle Bin"));
        string[] online = { BackupPath(First), BackupPath(Second) };
        BackupDeleter.Outcome outcome = BackupDeleter.Delete(Items(First, Second, Third), new HashSet<string>(), Courses, Folder,
            new UndoDoor(journal), bin, keptOnlineOnly: path => online.Contains(path));
        Assert.True(outcome.AsksBeforeDeletingSeveral, "several with some in OneDrive were not asked about");
        Assert.Equal("2 of these 3 backups are stored in OneDrive. Deleting them moves them to OneDrive’s recycle bin, and Undo can’t bring those 2 back.",
            outcome.OnlineOnlyMessage);
        Assert.Null(outcome.AskAboutDeletingForGood);
        Assert.Empty(outcome.Deleted);
        Assert.Empty(outcome.Failed);
        Assert.Equal(0, bin.Calls);
        Assert.Empty(journal.Read().Folded.Steps);
        foreach (string name in new[] { First, Second, Third }) Assert.True(File.Exists(BackupPath(name)), name + " went before the question: Cancel must leave every one");
    }

    [Fact]
    public void OneOfSeveralAndAllOfSeveralHaveTheirOwnRuledSentences()
    {
        Assert.Equal("1 of these 3 backups is stored in OneDrive. Deleting it moves it to OneDrive’s recycle bin, and Undo can’t bring that one back.",
            BackupDeleteWording.OneDriveSeveralMessage(1, 3));
        Assert.Equal("These 3 backups are stored in OneDrive. Deleting them moves them to OneDrive’s recycle bin, and Undo can’t bring them back.",
            BackupDeleteWording.OneDriveSeveralMessage(3, 3));
        Assert.Equal("2 of these 3 backups are stored in OneDrive. Deleting them moves them to OneDrive’s recycle bin, and Undo can’t bring those 2 back.",
            BackupDeleteWording.OneDriveSeveralMessage(2, 3));
    }

    [Fact]
    public void AfterDeleteTheOnesInOneDriveGoForGoodAndTheRestAreOneStep()
    {
        UndoJournal journal = Journal();
        var bin = new UndoStandInRecycleBin(Path.Combine(_root, "Recycle Bin"));
        string[] online = { BackupPath(First), BackupPath(Second) };
        BackupDeleter.Outcome outcome = BackupDeleter.Delete(Items(First, Second, Third), new HashSet<string>(), Courses, Folder,
            new UndoDoor(journal), bin, keptOnlineOnly: path => online.Contains(path), onlineOnlyAnswered: true);
        Assert.False(outcome.AsksBeforeDeletingSeveral);
        Assert.Equal(3, outcome.Deleted.Count);
        Assert.Empty(outcome.Failed);
        Assert.Equal(2, outcome.DeletedOnlineOnly.Count);
        foreach (string name in new[] { First, Second, Third }) Assert.False(File.Exists(BackupPath(name)), name + " is still there after Delete");
        Assert.Equal(1, bin.Calls);
        UndoStep step = Assert.Single(journal.Read().Folded.Steps).Value.Step;
        Assert.Equal("deleteBackup", step.ActionKey);
        Assert.Equal("1", step.ActionArguments!["backupCount"]);
        string line = BackupDeleter.TrailLine(outcome);
        Assert.Contains("deleted for good, stored online only: " + First + ", " + Second, line);
    }

    // ---- Functions: another service -------------------------------------------------

    [Fact]
    public void OneBackupAnotherServiceKeepsOnlineOnlyIsAskedAboutInItsWords()
    {
        UndoJournal journal = Journal();
        var bin = new UndoStandInRecycleBin(Path.Combine(_root, "Recycle Bin"));
        string online = BackupPath(First);
        BackupDeleter.Outcome outcome = BackupDeleter.Delete(Items(First), new HashSet<string>(), Courses, Folder,
            new UndoDoor(journal), bin, keptOnlineOnly: path => false, keptOnlineOnlyElsewhere: path => path == online);
        Assert.Equal(online, outcome.AskAboutDeletingForGood?.FilePath);
        Assert.False(outcome.AsksAboutOneDrive);
        Assert.Equal("This backup is stored online only. Deleting it may not put it in the Recycle Bin, and Undo can’t bring it back.", outcome.OnlineOnlyMessage);
        Assert.Equal(0, bin.Calls);
        Assert.True(File.Exists(online));
        Assert.Empty(journal.Read().Folded.Steps);
    }

    [Fact]
    public void OneBackupInOneDriveCarriesOneDrivesSentence()
    {
        UndoJournal journal = Journal();
        var bin = new UndoStandInRecycleBin(Path.Combine(_root, "Recycle Bin"));
        string online = BackupPath(First);
        BackupDeleter.Outcome outcome = BackupDeleter.Delete(Items(First), new HashSet<string>(), Courses, Folder,
            new UndoDoor(journal), bin, keptOnlineOnly: path => path == online);
        Assert.Equal(BackupDeleteWording.OneDriveMessage, outcome.OnlineOnlyMessage);
    }

    [Fact]
    public void AnOrdinaryBackupCarriesNoOnlineOnlySentence()
    {
        UndoJournal journal = Journal();
        var bin = new UndoStandInRecycleBin(Path.Combine(_root, "Recycle Bin"));
        BackupDeleter.Outcome outcome = BackupDeleter.Delete(Items(First, Second), new HashSet<string>(), Courses, Folder,
            new UndoDoor(journal), bin, keptOnlineOnly: path => false, keptOnlineOnlyElsewhere: path => false);
        Assert.Null(outcome.OnlineOnlyMessage);
        Assert.False(outcome.AsksBeforeDeletingSeveral);
        Assert.Equal(2, outcome.Deleted.Count);
    }

    [Fact]
    public void SeveralWithSomeAnotherServiceKeepsOnlineOnlyAreAskedOnceBeforeAnythingIsDeleted()
    {
        UndoJournal journal = Journal();
        var bin = new UndoStandInRecycleBin(Path.Combine(_root, "Recycle Bin"));
        string[] online = { BackupPath(First), BackupPath(Second) };
        BackupDeleter.Outcome outcome = BackupDeleter.Delete(Items(First, Second, Third), new HashSet<string>(), Courses, Folder,
            new UndoDoor(journal), bin, keptOnlineOnly: path => false, keptOnlineOnlyElsewhere: path => online.Contains(path));
        Assert.True(outcome.AsksBeforeDeletingSeveral, "several kept online only by another service were not asked about");
        Assert.Equal("2 of these 3 backups are stored online only. Deleting them may not put them in the Recycle Bin, and Undo can’t bring those 2 back.",
            outcome.OnlineOnlyMessage);
        Assert.Empty(outcome.Deleted);
        Assert.Equal(0, bin.Calls);
        foreach (string name in new[] { First, Second, Third }) Assert.True(File.Exists(BackupPath(name)), name + " went before the question");

        BackupDeleter.Outcome after = BackupDeleter.Delete(Items(First, Second, Third), new HashSet<string>(), Courses, Folder,
            new UndoDoor(journal), bin, keptOnlineOnly: path => false, keptOnlineOnlyElsewhere: path => online.Contains(path), onlineOnlyAnswered: true);
        Assert.Equal(3, after.Deleted.Count);
        Assert.Equal(2, after.DeletedOnlineOnly.Count);
        Assert.Equal(1, bin.Calls);
    }

    [Fact]
    public void AnotherServicesOneOfSeveralAndAllOfSeveralHaveTheirOwnSentences()
    {
        Assert.Equal("1 of these 3 backups is stored online only. Deleting it may not put it in the Recycle Bin, and Undo can’t bring that one back.",
            BackupDeleteWording.AnotherServiceSeveralMessage(1, 3));
        Assert.Equal("These 3 backups are stored online only. Deleting them may not put them in the Recycle Bin, and Undo can’t bring them back.",
            BackupDeleteWording.AnotherServiceSeveralMessage(3, 3));
    }

    /// <summary>The trail line's Recycle Bin clause names only what went there (review LOW 1).</summary>
    [Fact]
    public void TheTrailLinesRecycleBinClauseNamesOnlyWhatWentThere()
    {
        UndoJournal journal = Journal();
        var bin = new UndoStandInRecycleBin(Path.Combine(_root, "Recycle Bin"));
        string[] online = { BackupPath(First), BackupPath(Second) };
        BackupDeleter.Outcome outcome = BackupDeleter.Delete(Items(First, Second, Third), new HashSet<string>(), Courses, Folder,
            new UndoDoor(journal), bin, keptOnlineOnly: path => online.Contains(path), onlineOnlyAnswered: true);
        string line = BackupDeleter.TrailLine(outcome);
        Assert.StartsWith("moved 1 backup of ICS3U to the Recycle Bin: " + Third + "; deleted for good", line);
    }

    /// <summary>When the step is refused for a moment, the ones kept online only are left too (review LOW 2).</summary>
    [Fact]
    public void WhenTheStepIsRefusedTheOnesKeptOnlineOnlyAreLeftToo()
    {
        UndoJournal journal = Journal();
        var bin = new UndoStandInRecycleBin(Path.Combine(_root, "Recycle Bin"));
        string[] online = { BackupPath(First) };
        BackupDeleter.Outcome outcome;
        using (new UndoLockHolder(new UndoJournal(Path.Combine(_root, "undo"), TimeProvider.System, UndoJournalChecks.ProcessIsAlive,
                   step => UndoJournalChecks.FolderIsReachable(step, TimeProvider.System), memory: new UndoProcessMemory(), readRetry: TimeSpan.Zero)))
        {
            outcome = BackupDeleter.Delete(Items(First, Second, Third), new HashSet<string>(), Courses, Folder,
                new UndoDoor(journal), bin, keptOnlineOnly: path => online.Contains(path), onlineOnlyAnswered: true);
        }
        Assert.Empty(outcome.DeletedOnlineOnly);
        Assert.True(File.Exists(BackupPath(First)), "the one kept online only went although the rest were refused");
        Assert.Contains(outcome.Failed, failure => failure.Item.FilePath == BackupPath(First));
    }

    // ---- Functions: Delete Archive --------------------------------------------------

    [Fact]
    public void AnArchiveInOneDriveIsAskedAboutFirstAndNothingIsSent()
    {
        UndoJournal journal = Journal();
        var bin = new UndoStandInRecycleBin(Path.Combine(_root, "Recycle Bin"));
        ArchiveDeleter.Outcome outcome = ArchiveDeleter.Delete(Archive(), Folder, new UndoDoor(journal), bin,
            keptOnlineOnly: path => path == ArchivePath, keptOnlineOnlyElsewhere: path => false);
        Assert.True(outcome.AskAboutDeletingForGood);
        Assert.Equal("This archive is stored in OneDrive. Deleting it moves it to OneDrive’s recycle bin, and Undo can’t bring it back.", outcome.OnlineOnlyMessage);
        Assert.False(outcome.Deleted);
        Assert.Equal(0, bin.Calls);
        Assert.True(File.Exists(ArchivePath));
        Assert.Empty(journal.Read().Folded.Steps);
    }

    [Fact]
    public void AnArchiveAnotherServiceKeepsOnlineOnlyIsAskedAboutInItsWords()
    {
        UndoJournal journal = Journal();
        var bin = new UndoStandInRecycleBin(Path.Combine(_root, "Recycle Bin"));
        ArchiveDeleter.Outcome outcome = ArchiveDeleter.Delete(Archive(), Folder, new UndoDoor(journal), bin,
            keptOnlineOnly: path => false, keptOnlineOnlyElsewhere: path => path == ArchivePath);
        Assert.True(outcome.AskAboutDeletingForGood);
        Assert.Equal("This archive is stored online only. Deleting it may not put it in the Recycle Bin, and Undo can’t bring it back.", outcome.OnlineOnlyMessage);
        Assert.Equal(0, bin.Calls);
    }

    [Fact]
    public void AnOrdinaryArchiveIsStillOneStep()
    {
        UndoJournal journal = Journal();
        var bin = new UndoStandInRecycleBin(Path.Combine(_root, "Recycle Bin"));
        ArchiveDeleter.Outcome outcome = ArchiveDeleter.Delete(Archive(), Folder, new UndoDoor(journal), bin,
            keptOnlineOnly: path => false, keptOnlineOnlyElsewhere: path => false);
        Assert.True(outcome.Deleted);
        Assert.Null(outcome.OnlineOnlyMessage);
        Assert.Single(journal.Read().Folded.Steps);
    }

    // ---- Functions: the file's own attributes ----------------------------------------

    /// <summary>Online only outside every OneDrive folder is another service's; under one it is OneDrive's and never both.</summary>
    [Fact]
    public void AFileOnlineOnlyOutsideEveryOneDriveIsAnotherServices()
    {
        FileAttributes onlineOnly = (FileAttributes)0x00400000 | FileAttributes.Archive;
        string oneDrive = Path.Combine(_root, "OneDrive - School");
        string[] roots = { oneDrive };
        Assert.True(OneDriveFile.IsAnotherServicesOnlineOnly(Path.Combine(_root, "Dropbox", First), onlineOnly, roots));
        Assert.False(OneDriveFile.IsAnotherServicesOnlineOnly(Path.Combine(oneDrive, First), onlineOnly, roots));
        Assert.False(OneDriveFile.IsAnotherServicesOnlineOnly(Path.Combine(_root, "Dropbox", First), FileAttributes.Archive, roots));
        Assert.False(OneDriveFile.IsKeptOnlineOnlyByAnotherService(BackupPath(First)));
    }

    // ---- Functions: the contract's words ---------------------------------------------

    [Fact]
    public void TheWordsAreTheContracts()
    {
        JsonObject management = ContractLoader.LoadJson("course-management.json").AsObject();
        JsonNode several = management["deleteBackup"]!["oneDriveOnlineOnlySeveralQuestion"]!;
        Assert.Equal(several["some"]!.GetValue<string>().Replace("{count}", "2").Replace("{total}", "3"), BackupDeleteWording.OneDriveSeveralMessage(2, 3));
        Assert.Equal(several["one"]!.GetValue<string>().Replace("{total}", "3"), BackupDeleteWording.OneDriveSeveralMessage(1, 3));
        Assert.Equal(several["all"]!.GetValue<string>().Replace("{total}", "3"), BackupDeleteWording.OneDriveSeveralMessage(3, 3));
        JsonNode severalElsewhere = management["deleteBackup"]!["anotherServiceOnlineOnlySeveralQuestion"]!;
        Assert.Equal(severalElsewhere["some"]!.GetValue<string>().Replace("{count}", "2").Replace("{total}", "3"), BackupDeleteWording.AnotherServiceSeveralMessage(2, 3));
        Assert.Equal(severalElsewhere["one"]!.GetValue<string>().Replace("{total}", "3"), BackupDeleteWording.AnotherServiceSeveralMessage(1, 3));
        Assert.Equal(severalElsewhere["all"]!.GetValue<string>().Replace("{total}", "3"), BackupDeleteWording.AnotherServiceSeveralMessage(3, 3));
        JsonNode another = management["deleteBackup"]!["anotherServiceOnlineOnlyQuestion"]!;
        Assert.Equal(another["message"]!.GetValue<string>(), BackupDeleteWording.AnotherServiceMessage);
        JsonNode archive = management["deleteArchive"]!;
        Assert.Equal(archive["oneDriveOnlineOnlyQuestion"]!.GetValue<string>(), BackupDeleteWording.ArchiveOneDriveMessage);
        Assert.Equal(archive["anotherServiceOnlineOnlyQuestion"]!.GetValue<string>(), BackupDeleteWording.ArchiveAnotherServiceMessage);

        JsonNode wording = ContractLoader.LoadJson("shared-rules.json")["undo"]!["wording"]!;
        Assert.Equal(wording["renameCourseObsidianDidNotCloseTitle"]!.GetValue<string>(), UndoObsidianHold.DidNotCloseTitle);
        Assert.Equal(wording["undoRenameCourseObsidianDidNotClose"]!.GetValue<string>(),
            UndoObsidianHold.DidNotCloseText(UndoObsidianHold.Question.UndoRenameCourse));
        Assert.Equal(wording["redoRenameCourseObsidianDidNotClose"]!.GetValue<string>(),
            UndoObsidianHold.DidNotCloseText(UndoObsidianHold.Question.RedoRenameCourse));
    }

    // ---- Functions: Round 28 number 4 ------------------------------------------------

    [Fact]
    public void RenameCourseSaysObsidianDidNotCloseInTheRuledWords()
    {
        Assert.Equal("Obsidian didn’t close", UndoObsidianHold.DidNotCloseTitle);
        Assert.Equal("Plantoir did not undo Rename Course, because Obsidian is still open. Close Obsidian, then choose Edit > Undo again.",
            UndoObsidianHold.DidNotCloseText(UndoObsidianHold.Question.UndoRenameCourse));
        Assert.Equal("Plantoir did not redo Rename Course, because Obsidian is still open. Close Obsidian, then choose Edit > Redo again.",
            UndoObsidianHold.DidNotCloseText(UndoObsidianHold.Question.RedoRenameCourse));
        // The kin of Rename Course: the mac's parked pattern with the action's own name (#949 E3).
        Assert.Equal("Plantoir did not undo New Course, because Obsidian is still open. Close Obsidian, then choose Edit > Undo again.",
            UndoObsidianHold.DidNotCloseText(UndoObsidianHold.Question.UndoNewCourse));
    }

    // ---- Functions: the interface, as source text --------------------------------------

    /// <summary>
    /// Every caller asks in the sentence the deleter carries: the row's Delete
    /// Backup and All Backups with one chosen, Delete Archive, and All Backups
    /// with several, which asks once and then deletes again with the answer.
    /// </summary>
    [Fact]
    public void EveryDeleteAsksInTheSentenceTheDeleterCarries()
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SidebarPane.xaml.cs"));
        string code = Regex.Replace(source, @"//[^\n]*", "");
        Assert.Equal(2, Regex.Matches(code, @"TheTeacherChoseDeleteForGood\(Path\.GetFileName\(noRecycleBin\.FilePath\), askedIn, outcome\.OnlineOnlyMessage\)").Count);
        Assert.Contains("TheTeacherChoseDeleteForGood(Path.GetFileName(item.FilePath), askedIn, outcome.OnlineOnlyMessage)", code);
        Assert.Contains("if (outcome.AsksBeforeDeletingSeveral)", code);
        Assert.Contains("BackupDeleter.Delete(chosen, held, courses, askedIn, onlineOnlyAnswered: true)", code);
        Assert.DoesNotContain("keptOnlineByOneDrive", code);
    }

    // ---- Functions: helpers -------------------------------------------------------

    private string BackupPath(string name) => Path.Combine(Backups, name);

    private BackupItem[] Items(params string[] names)
    {
        var items = new List<BackupItem>();
        foreach (string name in names) items.Add(BackupItem.From(BackupPath(name), "ICS3U")!);
        return items.ToArray();
    }

    private ArchivedItem Archive() => ArchivedItem.From(ArchivePath, "ICS3U")!;

    private UndoJournal Journal() =>
        new(Path.Combine(_root, "undo"), TimeProvider.System, UndoJournalChecks.ProcessIsAlive,
            step => UndoJournalChecks.FolderIsReachable(step, TimeProvider.System), memory: _memory, readRetry: TimeSpan.Zero);
}
