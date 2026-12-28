using System.Text.RegularExpressions;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// Delete Backup of a backup OneDrive keeps online only (#899 Win-38 item 6,
/// Round 22 number 4): deleting it sends it to OneDrive's online recycle bin,
/// not this PC's, so Undo could not bring it back. One such backup is asked
/// about first, in the ruled words, and nothing is sent through the door;
/// among several it is named and left where it was, as one on a drive with no
/// Recycle Bin is. A real placeholder cannot be made without OneDrive, so the
/// test hands the deleter its own answer to "is this kept online only?", and
/// the reading of the file's attributes is tested on its own.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class OneDriveOnlineOnlyBackupTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string First = "ICS3U_backup_2026-12-01_090000.zip";
    private const string Second = "ICS3U_backup_2026-12-08_090000.zip";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-899-win-38-onedrive-");
    private readonly UndoProcessMemory _memory = new();

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string Courses => Workspace.CoursesDirectory(Folder);
    private string Backups => CourseArchiver.BackupsDirectory(Courses, "ICS3U");

    // ---- Initializer ---------------------------------------------------------------

    public OneDriveOnlineOnlyBackupTests()
    {
        Directory.CreateDirectory(Backups);
        foreach (string name in new[] { First, Second }) File.WriteAllText(Path.Combine(Backups, name), "PK " + name + "\n");
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    // ---- Functions -----------------------------------------------------------------

    [Fact]
    public void OneBackupKeptOnlineOnlyIsAskedAboutInOneDrivesWordsAndNothingIsSent()
    {
        UndoJournal journal = Journal();
        var bin = new UndoStandInRecycleBin(Path.Combine(_root, "Recycle Bin"));
        string online = Item(First).FilePath;
        BackupDeleter.Outcome outcome = BackupDeleter.Delete(new[] { Item(First) }, new HashSet<string>(), Courses, Folder,
            new UndoDoor(journal), bin, keptOnlineOnly: path => path == online);
        Assert.Equal(online, outcome.AskAboutDeletingForGood?.FilePath);
        Assert.True(outcome.AsksAboutOneDrive, "the question is not OneDrive's");
        Assert.Empty(outcome.Deleted);
        Assert.Empty(outcome.Failed);
        Assert.Equal(0, bin.Calls);
        Assert.True(File.Exists(online), "Cancel leaves the backup: nothing was done before the question");
        Assert.Empty(journal.Read().Folded.Steps);
    }

    /// <summary>Among several, the one kept online only is asked about once before anything goes (Round 28 number 2, 2b): nothing is named and left.</summary>
    [Fact]
    public void AmongSeveralTheOneKeptOnlineOnlyIsAskedAboutBeforeAnythingGoes()
    {
        UndoJournal journal = Journal();
        var bin = new UndoStandInRecycleBin(Path.Combine(_root, "Recycle Bin"));
        string online = Item(First).FilePath;
        BackupDeleter.Outcome outcome = BackupDeleter.Delete(new[] { Item(First), Item(Second) }, new HashSet<string>(), Courses, Folder,
            new UndoDoor(journal), bin, keptOnlineOnly: path => path == online);
        Assert.Null(outcome.AskAboutDeletingForGood);
        Assert.True(outcome.AsksBeforeDeletingSeveral);
        Assert.Equal(BackupDeleteWording.OneDriveSeveralMessage(1, 2), outcome.OnlineOnlyMessage);
        Assert.Empty(outcome.Deleted);
        Assert.Empty(outcome.Failed);
        Assert.True(File.Exists(online));
        Assert.True(File.Exists(Item(Second).FilePath), "the other backup went before the question");
    }

    /// <summary>
    /// #949 E7 rider 6 (sweep of tree 32 item 6): three chosen, one kept
    /// online only, the step refused for another change: every one says ONE
    /// count, "Delete 3 Backups", as the button did, and none is deleted.
    /// MUST FAIL with two counts in one refused delete.
    /// </summary>
    [Fact]
    public void ARefusedDeleteCountsEveryBackupChosenOnce()
    {
        const string Third = "ICS3U_backup_2026-12-15_090000.zip";
        File.WriteAllText(Path.Combine(Backups, Third), "PK third\n");
        UndoJournal journal = Journal();
        var bin = new UndoStandInRecycleBin(Path.Combine(_root, "Recycle Bin"));
        string online = Item(First).FilePath;
        var deletedForGood = new List<BackupItem>();
        Directory.CreateDirectory(Path.GetDirectoryName(journal.LockPath)!);
        BackupDeleter.Outcome outcome;
        using (UndoLock.Take(journal.LockPath, UndoJournal.LiveWait, new UndoProcessMemory()))
        {
            outcome = BackupDeleter.Delete(new[] { Item(First), Item(Second), Item(Third) }, new HashSet<string>(), Courses, Folder,
                new UndoDoor(journal), bin, keptOnlineOnly: path => path == online, onlineOnlyAnswered: true, deleteOne: deletedForGood.Add);
        }

        Assert.Empty(outcome.Deleted);
        Assert.Empty(deletedForGood);
        Assert.Equal(3, outcome.Failed.Count);
        string said = BackupDeleteWording.NotMovedForAMoment("backup", 3, BackupDeleteWording.DeleteBackupsCommand(3));
        foreach (BackupDeleter.Failure failure in outcome.Failed) Assert.Equal(said, failure.Problem);
    }

    /// <summary>
    /// #949 E7 rider 7 (sweep of tree 32 item 7): when every backup chosen was
    /// kept online only, the trail line has no Recycle Bin clause and says how
    /// many were deleted for good. MUST FAIL with the Recycle Bin clause with
    /// nothing in it.
    /// </summary>
    [Fact]
    public void WhenEveryBackupWasOnlineOnlyTheTrailLineSaysHowManyWereDeletedForGood()
    {
        BackupItem first = Item(First), second = Item(Second);
        var outcome = new BackupDeleter.Outcome(new[] { first, second }, Array.Empty<BackupItem>(), Array.Empty<BackupDeleter.Failure>())
        {
            DeletedOnlineOnly = new[] { first, second },
        };

        Assert.Equal($"deleted 2 backups of ICS3U for good, stored online only: {First}, {Second}", BackupDeleter.TrailLine(outcome));

        var mixed = new BackupDeleter.Outcome(new[] { first, second }, Array.Empty<BackupItem>(), Array.Empty<BackupDeleter.Failure>())
        {
            DeletedOnlineOnly = new[] { first },
        };
        Assert.StartsWith("moved 1 backup of ICS3U to the Recycle Bin: " + Second + "; deleted for good, stored online only: " + First,
                          BackupDeleter.TrailLine(mixed));
    }

    [Fact]
    public void AnOrdinaryBackupIsNotAskedAboutOneDrive()
    {
        UndoJournal journal = Journal();
        var bin = new UndoStandInRecycleBin(Path.Combine(_root, "Recycle Bin"));
        BackupDeleter.Outcome outcome = BackupDeleter.Delete(new[] { Item(First) }, new HashSet<string>(), Courses, Folder,
            new UndoDoor(journal), bin, keptOnlineOnly: path => false);
        Assert.False(outcome.AsksAboutOneDrive);
        Assert.Single(outcome.Deleted);
    }

    /// <summary>Online only is what OneDrive marks a placeholder with: recall on data access, recall on open, or offline.</summary>
    [Fact]
    public void TheAttributesOfAFileKeptOnlineOnlyAreRead()
    {
        Assert.True(OneDriveFile.IsOnlineOnly((FileAttributes)0x00400000 | FileAttributes.Archive));
        Assert.True(OneDriveFile.IsOnlineOnly((FileAttributes)0x00040000));
        Assert.True(OneDriveFile.IsOnlineOnly(FileAttributes.Offline));
        Assert.False(OneDriveFile.IsOnlineOnly(FileAttributes.Archive));
        Assert.False(OneDriveFile.IsOnlineOnly(FileAttributes.Normal | FileAttributes.ReadOnly));
        Assert.False(OneDriveFile.IsKeptOnlineOnly(Item(First).FilePath));
        Assert.False(OneDriveFile.IsKeptOnlineOnly(Path.Combine(Backups, "not-there.zip")));
    }

    /// <summary>
    /// Online only is also what Dropbox, iCloud and Box mark their placeholders
    /// with; OneDrive's words are said only for a file under one of OneDrive's
    /// own folders (the OneDrive, OneDriveConsumer and OneDriveCommercial
    /// variables), compared as working folders are: whole folders, case ignored.
    /// </summary>
    [Fact]
    public void AFileKeptOnlineOnlyOutsideEveryOneDriveIsNotAskedAboutInOneDrivesWords()
    {
        FileAttributes onlineOnly = (FileAttributes)0x00400000 | FileAttributes.Archive;
        string oneDrive = Path.Combine(_root, "OneDrive - School");
        string[] roots = { oneDrive };
        string inside = Path.Combine(oneDrive, "Courses", "ICS3U", First);
        Assert.True(OneDriveFile.IsOneDrivesOnlineOnly(inside, onlineOnly, roots));
        Assert.True(OneDriveFile.IsOneDrivesOnlineOnly(inside.ToUpperInvariant(), onlineOnly, roots), "case is ignored, as for working folders");
        Assert.False(OneDriveFile.IsOneDrivesOnlineOnly(Path.Combine(_root, "Dropbox", "Courses", First), onlineOnly, roots), "another provider's file is asked about in OneDrive's words");
        Assert.False(OneDriveFile.IsOneDrivesOnlineOnly(Path.Combine(_root, "OneDrive - School 2", First), onlineOnly, roots), "a folder whose name only starts the same is not OneDrive's");
        Assert.False(OneDriveFile.IsOneDrivesOnlineOnly(inside, FileAttributes.Archive, roots));
        Assert.False(OneDriveFile.IsOneDrivesOnlineOnly(inside, onlineOnly, new string[0]));
    }

    /// <summary>OneDrive's folders are the three variables OneDrive sets; an unset or empty one names none.</summary>
    [Fact]
    public void OneDrivesFoldersAreTheThreeVariablesOneDriveSets()
    {
        var environment = new Dictionary<string, string?>
        {
            ["OneDrive"] = @"C:\Users\Teacher\OneDrive - School",
            ["OneDriveConsumer"] = "",
            ["OneDriveCommercial"] = @"C:\Users\Teacher\OneDrive - School",
            ["Dropbox"] = @"C:\Users\Teacher\Dropbox",
        };
        List<string> roots = OneDriveFile.Roots(name => environment.TryGetValue(name, out string? value) ? value : null, () => new List<string>());
        Assert.Equal(new[] { @"C:\Users\Teacher\OneDrive - School", @"C:\Users\Teacher\OneDrive - School" }, roots);
    }

    /// <summary>
    /// A synced SharePoint or Teams library sits beside the OneDrive folder, under
    /// none of the three variables; OneDrive's own list of synced folders names it,
    /// so it counts as OneDrive's (Win-38b review MEDIUM 1). A blank entry names none.
    /// </summary>
    [Fact]
    public void AFolderNamedOnlyByOneDrivesListOfSyncedFoldersCounts()
    {
        string library = Path.Combine(_root, "School", "Science - Documents");
        string backup = Path.Combine(library, "Courses", First);
        List<string> roots = OneDriveFile.Roots(name => null, () => new List<string> { library, "", "   " });
        Assert.Equal(new[] { library }, roots);
        Assert.True(OneDriveFile.IsOneDrivesOnlineOnly(backup, FileAttributes.Offline, roots), "a synced library's file kept online only is not OneDrive's");
    }

    [Fact]
    public void TheQuestionSaysTheRuledWords()
    {
        Assert.Equal("This backup is stored in OneDrive. Deleting it moves it to OneDrive’s recycle bin, and Undo can’t bring it back.",
            BackupDeleteWording.OneDriveMessage);
        Assert.Equal("Delete", BackupDeleteWording.OneDriveDelete);
        Assert.Equal("Cancel", BackupDeleteWording.OneDriveCancel);
    }

    /// <summary>Both callers that ask about one backup tell the question whether it is OneDrive's.</summary>
    [Fact]
    public void BothDeletesOfOneBackupAskInOneDrivesWordsWhenTheDeleterSaysSo()
    {
        string source = File.ReadAllText(Path.Combine(RepoRoot, "windows-app", "Plantoir", "Views", "SidebarPane.xaml.cs"));
        string code = Regex.Replace(source, @"//[^\n]*", "");
        int asks = Regex.Matches(code, @"if \(outcome\.AskAboutDeletingForGood is \{ \} noRecycleBin\)\s*\{\s*if \(!await TheTeacherChoseDeleteForGood\(askedIn, outcome\.OnlineOnlyMessage, outcome\.Words\)\)").Count;
        Assert.Equal(2, asks);
        Assert.Contains("Text = onlineOnlyMessage", code);
    }

    private BackupItem Item(string name) => BackupItem.From(Path.Combine(Backups, name), "ICS3U")!;

    private UndoJournal Journal() =>
        new(Path.Combine(_root, "undo"), TimeProvider.System, UndoJournalChecks.ProcessIsAlive,
            step => UndoJournalChecks.FolderIsReachable(step, TimeProvider.System), memory: _memory, readRetry: TimeSpan.Zero);

    private static string RepoRoot
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            for (int i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "Dockerfile")))
                    return dir.FullName;
            }
            throw new DirectoryNotFoundException("Could not find repository root containing Dockerfile.");
        }
    }
}
