using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #899 W9e, the Windows copy of the mac's U5c (<c>UndoDeleteArchiveStepTests</c>,
/// by meaning): Delete Archive asks nothing and sends the archive to the
/// Recycle Bin as ONE Undo step (action <c>deleteArchive</c>, one <c>trash</c>
/// op, no hold: no archive is written small); only on a drive with no Recycle
/// Bin (off, or the archive over its limit) is the teacher asked, and Delete
/// then removes it for good with no step; any other failure is the alert
/// "Could not delete the archive" with the ruled reason. Every test goes
/// through a stand-in Recycle Bin folder of its own, never the real one.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoDeleteArchiveStepTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string ArchiveName = "ICS3U-section2_2026-12-01_090000.zip";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-899-w9e-");
    private readonly UndoProcessMemory _memory = new();

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string Courses => Workspace.CoursesDirectory(Folder);
    private string BinFolder => Path.Combine(_root, "Recycle Bin");
    private string ArchivePath => Path.Combine(Courses, "_backups", "ICS3U", ArchiveName);
    private static string WindowsApp => Path.Combine(ContractLoader.RepositoryRoot, "windows-app");

    // ---- Initializer ---------------------------------------------------------------

    public UndoDeleteArchiveStepTests()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ArchivePath)!);
        File.WriteAllText(ArchivePath, "PK " + ArchiveName + "\n");
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    // ---- Functions: helpers --------------------------------------------------------

    private ArchivedItem Item() => ArchivedItem.From(ArchivePath, "ICS3U")!;

    private UndoJournal Journal() =>
        new(Path.Combine(_root, "undo"), TimeProvider.System, UndoJournalChecks.ProcessIsAlive,
            step => UndoJournalChecks.FolderIsReachable(step, TimeProvider.System), memory: _memory, readRetry: TimeSpan.Zero);

    private static UndoDoor Door(UndoJournal journal) => new(journal);

    private ArchiveDeleter.Outcome Delete(UndoJournal journal, IUndoRecycleBin bin) =>
        ArchiveDeleter.Delete(Item(), Folder, Door(journal), bin);

    private bool IsAtItsPlace() => File.Exists(ArchivePath);

    private bool IsInTheBin() => File.Exists(Path.Combine(BinFolder, ArchiveName));

    private bool IsListed()
    {
        foreach (ArchivedItem item in Workspace.FindArchivedItems(Folder))
        {
            if (Path.GetFileName(item.FilePath) == ArchiveName) return true;
        }
        return false;
    }

    private static string ViewSource(params string[] parts) => File.ReadAllText(Path.Combine(WindowsApp, Path.Combine(parts))).Replace("\r\n", "\n");

    /// <summary>The text of the member that starts with <paramref name="signature"/>, to its closing brace at four spaces.</summary>
    private static string Member(string code, string signature)
    {
        int start = code.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, signature + " is not in the file");
        int end = code.IndexOf("\n    }\n", start, StringComparison.Ordinal);
        return code[start..end];
    }

    // ---- Functions: the tests ------------------------------------------------------

    /// <summary>An archive already gone from disk: its row leaves the list and nothing is said (Round 27 item 6).</summary>
    [Fact]
    public void AnArchiveAlreadyGoneLeavesTheListWithNothingSaid()
    {
        UndoJournal journal = Journal();
        ArchivedItem item = Item();
        File.Delete(ArchivePath);
        ArchiveDeleter.Outcome outcome = ArchiveDeleter.Delete(item, Folder, Door(journal), new UndoStandInRecycleBin(BinFolder));
        Assert.True(outcome.WasAlreadyGone);
        Assert.Null(outcome.Problem);
        Assert.False(ArchiveDeleter.WritesATrailLine(outcome));
        Assert.True(ArchiveDeleter.ReloadsTheWindow(outcome), "the row of an archive already gone stays");
    }

    /// <summary>(1) The archive goes to the Recycle Bin, not deleted for good, as ONE step with one trash op, asking nothing.</summary>
    [Fact]
    public void DeleteArchiveIsOneStepAndGoesToTheRecycleBin()
    {
        UndoJournal journal = Journal();
        ArchiveDeleter.Outcome outcome = Delete(journal, new UndoStandInRecycleBin(BinFolder));
        Assert.True(outcome.Deleted);
        Assert.Null(outcome.Problem);
        Assert.False(outcome.AskAboutDeletingForGood);
        Assert.False(outcome.DeletedForGood);
        Assert.False(IsAtItsPlace());
        Assert.True(IsInTheBin(), "the archive is in the Recycle Bin, not deleted for good");
        UndoFoldedStep step = Assert.Single(journal.Read().Folded.Steps).Value;
        Assert.Equal("deleteArchive", step.Step.ActionKey);
        Assert.Equal([UndoOp.Trash], step.Step.Ops.Select(op => op.Kind));
        // No archive is ever written small, so the step holds no pictures.
        Assert.DoesNotContain("PicturesToHold", ViewSource("Plantoir.Core", "Models", "ArchiveDeleter.cs"));
    }

    /// <summary>(2) Undo puts the archive back byte for byte, and its row is listed again.</summary>
    [Fact]
    public void UndoPutsTheArchiveBackAndTheRowReturns()
    {
        UndoJournal journal = Journal();
        byte[] before = File.ReadAllBytes(ArchivePath);
        Delete(journal, new UndoStandInRecycleBin(BinFolder));
        Assert.False(IsListed());
        Assert.Equal("undone", Door(journal).Undo().Word);
        Assert.Equal(before, File.ReadAllBytes(ArchivePath));
        Assert.True(IsListed(), "the archive's row is back in the Archived list");
    }

    /// <summary>(3) A drive whose Recycle Bin is off: the question, nothing done, no step; Delete then removes it for good with no step.</summary>
    [Fact]
    public void ADriveWithNoRecycleBinAsksAndDeleteRemovesItWithNoStep()
    {
        UndoJournal journal = Journal();
        var bin = new UndoStandInRecycleBin(BinFolder) { Limit = null };
        ArchiveDeleter.Outcome outcome = Delete(journal, bin);
        Assert.True(outcome.AskAboutDeletingForGood);
        Assert.False(outcome.Deleted);
        Assert.Null(outcome.Problem);
        Assert.Equal(0, bin.Calls);
        Assert.True(IsAtItsPlace(), "Cancel leaves the archive: nothing was done before the question");
        Assert.Empty(journal.Read().Folded.Steps);
        Assert.Equal(new BackupDeleteWording.QuestionWords("Are you sure you want to delete “" + ArchiveName + "”?",
            "This drive does not use the Recycle Bin, so Undo can’t bring the archive back.\n\nIt will be deleted immediately."), outcome.Words);

        ArchiveDeleter.Outcome forGood = ArchiveDeleter.DeleteForGood(Item());
        Assert.True(forGood.Deleted);
        Assert.True(forGood.DeletedForGood);
        Assert.False(IsAtItsPlace());
        Assert.False(IsInTheBin());
        Assert.Empty(journal.Read().Folded.Steps);
    }

    /// <summary>(3b) An archive over its drive's Recycle Bin limit: the same question with the other reason, never handed to the call (Round 15 ruling 1).</summary>
    [Fact]
    public void AnArchiveOverTheLimitIsAskedAboutAndNeverHandedToTheCall()
    {
        UndoJournal journal = Journal();
        var bin = new UndoStandInRecycleBin(BinFolder) { Limit = 4 };
        ArchiveDeleter.Outcome outcome = Delete(journal, bin);
        Assert.True(outcome.AskAboutDeletingForGood);
        Assert.Equal(new BackupDeleteWording.QuestionWords("Are you sure you want to delete “" + ArchiveName + "”?",
            "The archive is too big for the Recycle Bin, so Undo can’t bring it back.\n\nIt will be deleted immediately."), outcome.Words);
        Assert.Equal(0, bin.Calls);
        Assert.True(IsAtItsPlace());
        Assert.Empty(journal.Read().Folded.Steps);
    }

    /// <summary>(4) A permission error is the call's own sentence, never the question; the archive stays.</summary>
    [Fact]
    public void APermissionErrorIsTheCallsOwnSentenceAndAsksNothing()
    {
        UndoJournal journal = Journal();
        var bin = new UndoStandInRecycleBin(BinFolder) { Fails = new UnauthorizedAccessException("Access to the path is denied.") };
        ArchiveDeleter.Outcome outcome = Delete(journal, bin);
        Assert.False(outcome.AskAboutDeletingForGood);
        Assert.False(outcome.Deleted);
        Assert.Equal("Access to the path is denied.", outcome.Problem);
        Assert.True(IsAtItsPlace());
        Assert.Equal("Could not delete the archive", BackupProblemTitle.DeletingArchive);
    }

    /// <summary>(5) The trail lines (activityTrail.mustRecord "archive deleted", with round 13): moved to the Recycle Bin, or deleted after the question.</summary>
    [Fact]
    public void TheTrailLinesSayMovedToTheRecycleBinOrDeleted()
    {
        UndoJournal journal = Journal();
        ArchiveDeleter.Outcome moved = Delete(journal, new UndoStandInRecycleBin(BinFolder));
        Assert.True(ArchiveDeleter.WritesATrailLine(moved));
        Assert.Equal("moved the archive of ICS3U Section 2 to the Recycle Bin: " + ArchiveName, ArchiveDeleter.TrailLine(Item(), moved));
        var forGood = new ArchiveDeleter.Outcome(true, null) { DeletedForGood = true };
        Assert.Equal("deleted the archive of ICS3U Section 2: " + ArchiveName, ArchiveDeleter.TrailLine(Item(), forGood));
        var whole = new ArchivedItem("ICS3U", null, DateTime.Now, Path.Combine(Courses, "_backups", "ICS3U", "ICS3U_2026-12-01_090000.zip"));
        Assert.Equal("moved the archive of ICS3U to the Recycle Bin: ICS3U_2026-12-01_090000.zip", ArchiveDeleter.TrailLine(whole, moved));
        Assert.False(ArchiveDeleter.WritesATrailLine(new ArchiveDeleter.Outcome(false, "Access to the path is denied.")));
        Assert.False(ArchiveDeleter.WritesATrailLine(new ArchiveDeleter.Outcome(false, null) { AskAboutDeletingForGood = true }));
    }

    /// <summary>(6) The ruled reasons with "archive" and "Delete Archive": the list busy, and not a file Undo can bring back.</summary>
    [Fact]
    public void TheReasonsNameTheArchiveAndDeleteArchive()
    {
        UndoJournal journal = Journal();
        ArchiveDeleter.Outcome busy;
        using (new UndoLockHolder(new UndoJournal(Path.Combine(_root, "undo"), TimeProvider.System, UndoJournalChecks.ProcessIsAlive,
                   step => UndoJournalChecks.FolderIsReachable(step, TimeProvider.System), memory: new UndoProcessMemory())))
        {
            busy = Delete(journal, new UndoStandInRecycleBin(BinFolder));
        }
        Assert.False(busy.Deleted);
        Assert.Equal("Another change was still being saved, so the archive was left where it was. Try Delete Archive again in a moment.", busy.Problem);
        Assert.True(IsAtItsPlace());

        File.Delete(ArchivePath);
        Directory.CreateDirectory(ArchivePath);
        ArchiveDeleter.Outcome folder = Delete(Journal(), new UndoStandInRecycleBin(BinFolder));
        Assert.False(folder.Deleted);
        Assert.False(folder.AskAboutDeletingForGood);
        Assert.Equal("The Recycle Bin on this drive could not take the archive in a way Undo can bring back, so it was left where it was. To remove it, delete it in File Explorer.",
                     folder.Problem);
    }

    /// <summary>(7) The title is the contract's, with no ellipsis, in the Course menu, the row's menu and the pane.</summary>
    [Fact]
    public void TheTitleCarriesNoEllipsis()
    {
        Assert.Equal("Delete Archive", BackupDeleteWording.DeleteArchiveTitle);
        string menus = ViewSource("Plantoir", "MainWindow.Menus.cs");
        string window = ViewSource("Plantoir", "MainWindow.xaml.cs");
        string sidebar = ViewSource("Plantoir", "Views", "SidebarPane.xaml.cs");
        Assert.Contains("Add(course, \"Delete Archive\", \"courseDeleteArchive\", Item.DeleteArchive);", menus);
        Assert.Contains("BackupDeleteWording.DeleteArchiveTitle, () => Sidebar.DeleteArchive(item),", window);
        Assert.Contains("MenuItem(BackupDeleteWording.DeleteArchiveTitle, Glyphs.Remove, Selecting(row, () => DeleteArchive(item)))", sidebar);
        foreach (string code in new[] { menus, window, sidebar })
        {
            Assert.DoesNotContain("Delete Archive…", code);
        }
    }

    /// <summary>
    /// (8) No confirmation (HIG, Alerts: "Avoid displaying alerts for common,
    /// undoable actions, even when they're destructive."): nothing is asked
    /// before <c>ArchiveDeleter.Delete</c>; the only question is the
    /// no-Recycle-Bin one, after the door answered, Delete plain (no
    /// default, never the accent), Cancel for Esc; the for-good sentences
    /// are gone.
    /// </summary>
    [Fact]
    public void NoConfirmationAndOnlyTheNoRecycleBinQuestion()
    {
        string sidebar = ViewSource("Plantoir", "Views", "SidebarPane.xaml.cs");
        string body = Member(sidebar, "public async void DeleteArchive(ArchivedItem item)");
        string before = body[..body.IndexOf("ArchiveDeleter.Delete(", StringComparison.Ordinal)];
        foreach (string asking in new[] { "ContentDialog", "ShowDialogSafelyAsync", "ShowError", "AskWithNoDefault" })
            Assert.DoesNotContain(asking, before);
        string question = body[body.IndexOf("if (outcome.AskAboutDeletingForGood)", StringComparison.Ordinal)..];
        // Win-10's question, the one helper every delete of one file asks through (Win-10 review MEDIUM 1).
        Assert.Contains("if (!await TheTeacherChoseDeleteForGood(askedIn, outcome.OnlineOnlyMessage, outcome.Words)) return;", question);
        Assert.Contains("ArchiveDeleter.DeleteForGood(item)", question);
        Assert.Contains("ShowError(BackupProblemTitle.DeletingArchive, problem)", body);
        Assert.Contains("ActivityTrail.Note(ActivityTrail.Event.ArchiveDeleted, ArchiveDeleter.TrailLine(item, outcome));", body);
        Assert.DoesNotContain("ConfirmDeleteArchive", sidebar);
        Assert.DoesNotContain("is deleted for good", sidebar);
        Assert.DoesNotContain("Deleting it removes", sidebar);
        Assert.DoesNotContain("only remaining copy", sidebar);
        Assert.DoesNotContain("CourseRestorer.DeleteArchive", sidebar);
    }
}
