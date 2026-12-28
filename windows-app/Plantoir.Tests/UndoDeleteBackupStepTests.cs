using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #899 W9d, the Windows copy of the mac's U5b (<c>UndoDeleteBackupStepTests</c>,
/// by meaning): Delete Backup asks nothing and sends each backup to the
/// Recycle Bin as ONE Undo step (action <c>deleteBackup</c>, one <c>trash</c>
/// op per backup); a backup not sent is named with its ruled reason; only one
/// backup on a drive with no Recycle Bin (off, or the backup over its limit)
/// is asked about, and Delete then removes it for good with no step. Every
/// word is <c>contracts/course-management.json → deleteBackup</c>'s with
/// round 13's substitutions, read by enumeration. Every test goes through a
/// stand-in Recycle Bin folder of its own.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoDeleteBackupStepTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string First = "ICS3U_backup_2026-12-01_090000.zip";
    private const string Second = "ICS3U_backup_2026-12-08_090000.zip";
    private const string Third = "ICS3U_backup_2026-12-15_090000.zip";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-899-w9d-");
    private readonly List<UndoTrailLine> _trail = [];
    private readonly UndoProcessMemory _memory = new();

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string Courses => Workspace.CoursesDirectory(Folder);
    private string BinFolder => Path.Combine(_root, "Recycle Bin");
    private string Backups => CourseArchiver.BackupsDirectory(Courses, "ICS3U");

    // ---- Initializer ---------------------------------------------------------------

    public UndoDeleteBackupStepTests()
    {
        Directory.CreateDirectory(Backups);
        foreach (string name in new[] { First, Second, Third }) File.WriteAllText(Path.Combine(Backups, name), "PK " + name + "\n");
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    // ---- Functions: helpers --------------------------------------------------------

    private BackupItem Item(string name) => BackupItem.From(Path.Combine(Backups, name), "ICS3U")!;

    private UndoJournal Journal() =>
        new(Path.Combine(_root, "undo"), TimeProvider.System, UndoJournalChecks.ProcessIsAlive,
            step => UndoJournalChecks.FolderIsReachable(step, TimeProvider.System), memory: _memory, readRetry: TimeSpan.Zero);

    private UndoDoor Door(UndoJournal journal) => new(journal, trail: line => _trail.Add(line));

    private BackupDeleter.Outcome Delete(UndoJournal journal, IUndoRecycleBin bin, params string[] names)
    {
        var items = new List<BackupItem>();
        foreach (string name in names) items.Add(Item(name));
        return BackupDeleter.Delete(items, new HashSet<string>(), Courses, Folder, Door(journal), bin);
    }

    private bool IsAtItsPlace(string name) => File.Exists(Path.Combine(Backups, name));

    private bool IsInTheBin(string name) => File.Exists(Path.Combine(BinFolder, name));

    private static UndoFoldedStep OnlyStep(UndoJournal journal) => Assert.Single(journal.Read().Folded.Steps).Value;

    // ---- Functions: the tests ------------------------------------------------------

    /// <summary>A backup already gone from disk: its row leaves the list and nothing is said (Round 27 item 6); the others still go.</summary>
    [Fact]
    public void ABackupAlreadyGoneLeavesTheListWithNothingSaid()
    {
        UndoJournal journal = Journal();
        var bin = new UndoStandInRecycleBin(BinFolder);
        BackupItem gone = Item(First);
        BackupItem there = Item(Second);
        File.Delete(gone.FilePath);
        BackupDeleter.Outcome outcome = BackupDeleter.Delete(new[] { gone, there }, new HashSet<string>(), Courses, Folder, Door(journal), bin);
        Assert.Equal(gone.FilePath, Assert.Single(outcome.AlreadyGone).FilePath);
        Assert.Empty(outcome.Failed);
        Assert.Equal(there.FilePath, Assert.Single(outcome.Deleted).FilePath);
        Assert.True(BackupDeleter.ReloadsTheWindow(outcome));

        BackupItem third = Item(Third);
        File.Delete(third.FilePath);
        BackupDeleter.Outcome alone = BackupDeleter.Delete(new[] { third }, new HashSet<string>(), Courses, Folder, Door(journal), bin);
        Assert.Single(alone.AlreadyGone);
        Assert.Empty(alone.Failed);
        Assert.Empty(alone.Deleted);
        // The teacher is told nothing; the trail says it was already gone (#1083, backups deleted.carries).
        Assert.True(BackupDeleter.WritesATrailLine(alone));
        Assert.StartsWith("1 backup of ", BackupDeleter.TrailLine(alone));
        Assert.Contains(" was already gone: " + Path.GetFileName(third.FilePath), BackupDeleter.TrailLine(alone));
        Assert.True(BackupDeleter.ReloadsTheWindow(alone), "the row of a backup already gone stays");
    }

    /// <summary>(1) One backup goes to the Recycle Bin, not deleted for good, as one step with one trash op, asking nothing.</summary>
    [Fact]
    public void OneBackupGoesToTheRecycleBinAsOneStep()
    {
        UndoJournal journal = Journal();
        BackupDeleter.Outcome outcome = Delete(journal, new UndoStandInRecycleBin(BinFolder), First);
        Assert.Equal([Item(First).FilePath], outcome.Deleted.Select(b => b.FilePath));
        Assert.Null(outcome.AskAboutDeletingForGood);
        Assert.False(outcome.DeletedForGood);
        Assert.False(IsAtItsPlace(First));
        Assert.True(IsInTheBin(First), "the backup is in the Recycle Bin, not deleted for good");
        UndoFoldedStep step = OnlyStep(journal);
        Assert.Equal("deleteBackup", step.Step.ActionKey);
        Assert.Equal([UndoOp.Trash], step.Step.Ops.Select(op => op.Kind));
    }

    /// <summary>(2) Three backups are ONE step, one trash op each.</summary>
    [Fact]
    public void ThreeBackupsAreOneStep()
    {
        UndoJournal journal = Journal();
        BackupDeleter.Outcome outcome = Delete(journal, new UndoStandInRecycleBin(BinFolder), First, Second, Third);
        Assert.Equal(3, outcome.Deleted.Count);
        Assert.Empty(outcome.Failed);
        UndoFoldedStep step = OnlyStep(journal);
        Assert.Equal([UndoOp.Trash, UndoOp.Trash, UndoOp.Trash], step.Step.Ops.Select(op => op.Kind));
        Assert.Equal("3", step.Step.ActionArguments["backupCount"]);
    }

    /// <summary>(3) Undo brings every one back.</summary>
    [Fact]
    public void UndoBringsEveryOneBack()
    {
        UndoJournal journal = Journal();
        Delete(journal, new UndoStandInRecycleBin(BinFolder), First, Second, Third);
        Assert.Equal("undone", Door(journal).Undo().Word);
        Assert.True(IsAtItsPlace(First));
        Assert.True(IsAtItsPlace(Second));
        Assert.True(IsAtItsPlace(Third));
    }

    /// <summary>(4) A failed call (a permission error) names that one with the call's own sentence; the rest go as one step, and nothing is asked.</summary>
    [Fact]
    public void AFailedCallNamesThatOneAndTheRestGoAndNothingIsAsked()
    {
        UndoJournal journal = Journal();
        var bin = new UndoBinForSeveral(new UndoStandInRecycleBin(BinFolder));
        bin.FailsFor[Second] = new UnauthorizedAccessException("Access to the path is denied.");
        BackupDeleter.Outcome outcome = Delete(journal, bin, First, Second, Third);
        Assert.Equal(2, outcome.Deleted.Count);
        BackupDeleter.Failure failure = Assert.Single(outcome.Failed);
        Assert.Equal(Item(Second).FilePath, failure.Item.FilePath);
        Assert.Equal("Access to the path is denied.", failure.Problem);
        Assert.Null(outcome.AskAboutDeletingForGood);
        Assert.Equal(2, OnlyStep(journal).Step.Ops.Count);
    }

    /// <summary>(5) A permission error on ONE backup is never the no-Recycle-Bin question.</summary>
    [Fact]
    public void APermissionErrorOnOneBackupIsNeverTheQuestion()
    {
        UndoJournal journal = Journal();
        var bin = new UndoStandInRecycleBin(BinFolder) { Fails = new UnauthorizedAccessException("Access to the path is denied.") };
        BackupDeleter.Outcome outcome = Delete(journal, bin, First);
        Assert.Null(outcome.AskAboutDeletingForGood);
        Assert.Single(outcome.Failed);
        Assert.True(IsAtItsPlace(First));
    }

    /// <summary>(6) One backup on a drive whose Recycle Bin is off: the question, nothing done, no step.</summary>
    [Fact]
    public void OneBackupOnADriveWithNoRecycleBinIsAskedAbout()
    {
        UndoJournal journal = Journal();
        var bin = new UndoStandInRecycleBin(BinFolder) { Limit = null };
        BackupDeleter.Outcome outcome = Delete(journal, bin, First);
        Assert.Equal(Item(First).FilePath, outcome.AskAboutDeletingForGood?.FilePath);
        Assert.Equal(new BackupDeleteWording.QuestionWords("Are you sure you want to delete “" + First + "”?",
            "This drive does not use the Recycle Bin, so Undo can’t bring the backup back.\n\nIt will be deleted immediately."), outcome.Words);
        Assert.Empty(outcome.Deleted);
        Assert.Empty(outcome.Failed);
        Assert.Equal(0, bin.Calls);
        Assert.True(IsAtItsPlace(First), "Cancel leaves the backup: nothing was done before the question");
        Assert.Empty(journal.Read().Folded.Steps);
    }

    /// <summary>(7) One backup over its drive's Recycle Bin limit: the same question with the other reason, never handed to the call.</summary>
    [Fact]
    public void OneBackupOverTheLimitIsAskedAbout()
    {
        UndoJournal journal = Journal();
        var bin = new UndoStandInRecycleBin(BinFolder) { Limit = 4 };
        BackupDeleter.Outcome outcome = Delete(journal, bin, First);
        Assert.Equal(Item(First).FilePath, outcome.AskAboutDeletingForGood?.FilePath);
        Assert.Equal(new BackupDeleteWording.QuestionWords("Are you sure you want to delete “" + First + "”?",
            "The backup is too big for the Recycle Bin, so Undo can’t bring it back.\n\nIt will be deleted immediately."), outcome.Words);
        Assert.Equal(0, bin.Calls);
        Assert.True(IsAtItsPlace(First));
        Assert.Empty(journal.Read().Folded.Steps);
    }

    /// <summary>(8) Delete after the question removes it for good and records no step; the trail says "deleted".</summary>
    [Fact]
    public void DeleteAfterTheQuestionDeletesForGoodWithNoStep()
    {
        UndoJournal journal = Journal();
        BackupDeleter.Outcome outcome = BackupDeleter.DeleteForGood(Item(First), null);
        Assert.True(outcome.DeletedForGood);
        Assert.Single(outcome.Deleted);
        Assert.False(IsAtItsPlace(First));
        Assert.False(IsInTheBin(First));
        Assert.Empty(journal.Read().Folded.Steps);
        Assert.Equal("deleted 1 backup of ICS3U: " + First, BackupDeleter.TrailLine(outcome));
    }

    /// <summary>(9) Several from All Backups on a drive with no Recycle Bin: none asked about, each named with the ruled reason, the others go.</summary>
    [Fact]
    public void SeveralOnADriveWithNoRecycleBinAreNamedNotAsked()
    {
        UndoJournal journal = Journal();
        var bin = new UndoStandInRecycleBin(BinFolder) { Limit = 60 };
        File.WriteAllText(Path.Combine(Backups, Second), "PK " + new string('b', 100) + "\n");
        BackupDeleter.Outcome outcome = Delete(journal, bin, First, Second);
        Assert.Null(outcome.AskAboutDeletingForGood);
        Assert.Single(outcome.Deleted);
        BackupDeleter.Failure failure = Assert.Single(outcome.Failed);
        Assert.Equal(BackupDeleteWording.NotMovedRecycleBinCannotTakeIt("backup", 1), failure.Problem);
    }

    /// <summary>(10) The not-sent reasons: the list busy (another process holds its lock), every one left, the sentence naming the command for how many were LEFT.</summary>
    [Fact]
    public void ABusyListNamesEveryOneWithTheCommandForHowManyWereLeft()
    {
        UndoJournal journal = Journal();
        BackupDeleter.Outcome outcome;
        using (new UndoLockHolder(new UndoJournal(Path.Combine(_root, "undo"), TimeProvider.System, UndoJournalChecks.ProcessIsAlive,
                   step => UndoJournalChecks.FolderIsReachable(step, TimeProvider.System), memory: new UndoProcessMemory())))
        {
            outcome = Delete(journal, new UndoStandInRecycleBin(BinFolder), First, Second, Third);
        }
        Assert.Empty(outcome.Deleted);
        Assert.Equal(3, outcome.Failed.Count);
        foreach (BackupDeleter.Failure failure in outcome.Failed)
        {
            Assert.Equal("Another change was still being saved, so the backups were left where they were. Try Delete 3 Backups again in a moment.", failure.Problem);
        }
        Assert.True(IsAtItsPlace(Second));
    }

    /// <summary>(11) A backup that is not a file Undo can bring back (a folder with a backup's name): the Recycle Bin sentence, File Explorer named.</summary>
    [Fact]
    public void ABackupThatIsNotAFileIsNamedWithTheRecycleBinSentence()
    {
        UndoJournal journal = Journal();
        File.Delete(Path.Combine(Backups, Third));
        Directory.CreateDirectory(Path.Combine(Backups, Third));
        var third = new BackupItem("ICS3U", DateTime.Now, Path.Combine(Backups, Third), Item(First).Maker);
        BackupDeleter.Outcome outcome = BackupDeleter.Delete([Item(First), third], new HashSet<string>(), Courses, Folder, Door(journal),
                                                             new UndoStandInRecycleBin(BinFolder));
        BackupDeleter.Failure failure = Assert.Single(outcome.Failed);
        Assert.Equal("The Recycle Bin on this drive could not take the backup in a way Undo can bring back, so it was left where it was. To remove it, delete it in File Explorer.",
                     failure.Problem);
        Assert.Single(outcome.Deleted);
    }

    /// <summary>
    /// (12) MUST FAIL row 2 (the trash door's send with no record restored):
    /// in the app's one mode, a list that cannot take the step refuses the
    /// delete, and every backup is left where it was (#949 W0).
    /// </summary>
    [Fact]
    public void AListThatCannotTakeTheStepLeavesEveryBackup()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "undo"), "not a folder");
        UndoJournal journal = Journal();
        BackupDeleter.Outcome outcome = Delete(journal, new UndoStandInRecycleBin(BinFolder), First, Second);
        Assert.Empty(outcome.Deleted);
        Assert.Equal(2, outcome.Failed.Count);
        Assert.True(IsAtItsPlace(First));
        Assert.True(IsAtItsPlace(Second));
    }

    /// <summary>(13) The trail lines (activityTrail.mustRecord, with round 13): "moved 1 backup of ICS3U to the Recycle Bin: …", "moved 3 backups of …".</summary>
    [Fact]
    public void TheTrailLinesSayMovedToTheRecycleBin()
    {
        UndoJournal journal = Journal();
        BackupDeleter.Outcome one = Delete(journal, new UndoStandInRecycleBin(BinFolder), First);
        Assert.Equal("moved 1 backup of ICS3U to the Recycle Bin: " + First, BackupDeleter.TrailLine(one));
        var three = new BackupDeleter.Outcome([Item(First), Item(Second), Item(Third)], [], []);
        Assert.Equal($"moved 3 backups of ICS3U to the Recycle Bin: {First}, {Second}, {Third}", BackupDeleter.TrailLine(three));
    }

    /// <summary>(14) The titles: no ellipsis, the count carried, "Delete Backups" for none.</summary>
    [Fact]
    public void TheTitlesCarryNoEllipsis()
    {
        Assert.Equal("Delete Backup", BackupDeleteWording.DeleteBackupsCommand(1));
        Assert.Equal("Delete 3 Backups", BackupDeleteWording.DeleteBackupsCommand(3));
        Assert.Equal("Delete Backups", BackupDeleteWording.AllBackupsButton(0));
        Assert.Equal("Delete 1 Backup", BackupDeleteWording.AllBackupsButton(1));
        Assert.Equal("Delete 3 Backups", BackupDeleteWording.AllBackupsButton(3));
        Assert.Equal("Are you sure you want to delete “" + First + "”?", BackupDeleteWording.NoRecycleBinTitle(First));
    }

    /// <summary>
    /// (15) Every word key of <c>deleteBackup</c>, by enumeration (sweep item
    /// 1): Windows' word is the contract's after round 13's two substitutions,
    /// and none names the Trash or the Finder. A key added to the contract
    /// turns this red.
    /// </summary>
    [Fact]
    public void EveryWordOfDeleteBackupIsTheContractsWithRound13()
    {
        JsonObject deleteBackup = ContractLoader.LoadJson("course-management.json")["deleteBackup"]!.AsObject();
        var keys = new List<string>();
        foreach ((string key, JsonNode? value) in deleteBackup["titles"]!.AsObject())
        {
            if (key != "why") keys.Add("titles." + key);
        }
        foreach ((string key, JsonNode? value) in deleteBackup["noTrashQuestion"]!.AsObject())
        {
            if (value is JsonValue word && word.TryGetValue(out string? _) && key is not ("why" or "cancelKey")) keys.Add("noTrashQuestion." + key);
        }
        // Windows only (Round 22 number 4): a backup OneDrive keeps online only.
        foreach ((string key, JsonNode? value) in deleteBackup["oneDriveOnlineOnlyQuestion"]!.AsObject())
        {
            if (value is JsonValue word && word.TryGetValue(out string? _) && key is not ("why" or "cancelKey" or "platform")) keys.Add("oneDriveOnlineOnlyQuestion." + key);
        }
        // Windows only (Round 28 numbers 2, 2b and 3): several in OneDrive, and another service.
        foreach (string question in new[] { "oneDriveOnlineOnlySeveralQuestion", "anotherServiceOnlineOnlyQuestion", "anotherServiceOnlineOnlySeveralQuestion" })
        {
            foreach ((string key, JsonNode? value) in deleteBackup[question]!.AsObject())
            {
                if (value is JsonValue word && word.TryGetValue(out string? _) && key is not ("why" or "cancelKey" or "platform")) keys.Add(question + "." + key);
            }
        }
        foreach ((string reason, JsonNode? forms) in deleteBackup["notMoved"]!.AsObject())
        {
            if (forms is not JsonObject each) continue;
            foreach ((string form, JsonNode? _) in each) keys.Add($"notMoved.{reason}.{form}");
        }
        Assert.True(keys.Count >= 19, string.Join(", ", keys));
        foreach (string key in keys)
        {
            string contract = KeyIn(deleteBackup, key);
            string expected = contract.Replace("the Finder", "File Explorer").Replace("Trash", "Recycle Bin");
            Assert.True(BackupDeleteWording.ForKey(key) == expected, $"{key}: Windows has \"{BackupDeleteWording.ForKey(key)}\", the contract (round 13) \"{expected}\"");
            Assert.DoesNotContain("Trash", BackupDeleteWording.ForKey(key)!);
            Assert.DoesNotContain("Finder", BackupDeleteWording.ForKey(key)!);
        }
        Assert.False(deleteBackup["noTrashQuestion"]!["deleteIsDestructive"]!.GetValue<bool>());

        // Delete Archive's word keys: each read here since W9e, Windows' word
        // the contract's after round 13 (a key held by name in the ledger
        // fails GapsIn once it is read here).
        JsonObject deleteArchive = ContractLoader.LoadJson("course-management.json")["deleteArchive"]!.AsObject();
        var named = new List<string>();
        foreach (string key in keys) named.Add("deleteBackup." + key);
        var here = new List<string>();
        foreach (string key in keys) here.Add("deleteBackup." + key);
        foreach ((string key, JsonNode? value) in deleteArchive)
        {
            if (key is "rule" or "why" || key.EndsWith("Why", StringComparison.Ordinal)) continue;
            named.Add("deleteArchive." + key);
            string expected = value!.GetValue<string>().Replace("the Finder", "File Explorer").Replace("Trash", "Recycle Bin");
            if (BackupDeleteWording.ForArchiveKey(key) == expected) here.Add("deleteArchive." + key);
        }
        IReadOnlyCollection<string> held = NamedGapLedger.GapsIn(NamedGapLedger.DeleteWordKeys, named, here);
        foreach (string key in named)
        {
            Assert.True(here.Contains(key) || held.Contains(key), $"{key} is neither read by Windows nor held in NamedGapLedger");
        }
    }

    // ---- Functions: the interface, as source text (the app project is not built by this suite)

    private static string WindowsApp => Path.Combine(ContractLoader.RepositoryRoot, "windows-app");

    /// <summary>The text of the member that starts with <paramref name="signature"/>, to its closing brace at four spaces.</summary>
    private static string Member(string code, string signature)
    {
        code = code.Replace("\r\n", "\n");
        int start = code.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, signature + " is not in the file");
        int end = code.IndexOf("\n    }\n", start, StringComparison.Ordinal);
        return code[start..end];
    }

    /// <summary>
    /// (16) Neither delete asks before it acts (HIG, Alerts: "Avoid displaying
    /// alerts for common, undoable actions, even when they're destructive."):
    /// no dialog before <c>BackupDeleter.Delete</c>, in the one or the several.
    /// The only question is the no-Recycle-Bin one, after the door answered,
    /// with a plain Delete (no default, never the accent) and Cancel for Esc.
    /// </summary>
    [Fact]
    public void NeitherDeleteAsksBeforeItActs()
    {
        string sidebar = File.ReadAllText(Path.Combine(WindowsApp, "Plantoir", "Views", "SidebarPane.xaml.cs"));
        foreach (string signature in new[] { "public async void DeleteBackup(BackupItem item)", "private async Task DeleteBackups(IReadOnlyList<BackupItem> chosen, string askedIn)" })
        {
            string body = Member(sidebar, signature);
            string before = body[..body.IndexOf("BackupDeleter.Delete(", StringComparison.Ordinal)];
            foreach (string asking in new[] { "ContentDialog", "ShowDialogSafelyAsync", "ShowError", "AskWithNoDefault" })
                Assert.DoesNotContain(asking, before);
        }
        Assert.DoesNotContain("ConfirmDeleteBackup", sidebar);
        string question = Member(sidebar, "private async Task<bool> TheTeacherChoseDeleteForGood(string askedIn, string? onlineOnlyMessage, BackupDeleteWording.QuestionWords? words = null)");
        Assert.Contains("Title = words.Title,", question);
        Assert.Contains("Text = words.Message,", question);
        Assert.Contains("PrimaryButtonText = BackupDeleteWording.NoRecycleBinDelete,", question);
        Assert.Contains("CloseButtonText = BackupDeleteWording.NoRecycleBinCancel,", question);
        Assert.Contains("DialogButtons.AskWithNoDefault(dialog);", question);
        Assert.DoesNotContain("ContentDialogButton.Primary", question);
    }

    /// <summary>
    /// (19) Win-10 review MEDIUM 1: the question is asked from EVERY caller
    /// that can delete one backup, as the mac's model asks it: the row's
    /// Delete Backup and All Backups with one backup chosen, both through one
    /// helper; Delete then removes that one for good.
    /// </summary>
    [Fact]
    public void BothCallersOfOneBackupAskTheQuestion()
    {
        string sidebar = File.ReadAllText(Path.Combine(WindowsApp, "Plantoir", "Views", "SidebarPane.xaml.cs"));
        foreach (string signature in new[] { "public async void DeleteBackup(BackupItem item)", "private async Task DeleteBackups(IReadOnlyList<BackupItem> chosen, string askedIn)" })
        {
            string body = Member(sidebar, signature);
            string question = body[body.IndexOf("if (outcome.AskAboutDeletingForGood is { } noRecycleBin)", StringComparison.Ordinal)..];
            Assert.Contains("if (!await TheTeacherChoseDeleteForGood(askedIn, outcome.OnlineOnlyMessage, outcome.Words)) return;", question);
            Assert.Contains("BackupDeleter.DeleteForGood(noRecycleBin,", question);
        }
    }

    /// <summary>
    /// (20) Win-10 review LOW 2: the delete waits for the list's lock and the
    /// shell's call off the window's thread (Task.Run, awaited), the question
    /// and the list's refresh back on it; a second click while one runs does
    /// nothing. Delete Archive the same.
    /// </summary>
    [Fact]
    public void TheDeleteRunsOffTheWindowsThread()
    {
        string sidebar = File.ReadAllText(Path.Combine(WindowsApp, "Plantoir", "Views", "SidebarPane.xaml.cs")).Replace("\r\n", "\n");
        (string Signature, string Call)[] callers =
        [
            ("public async void DeleteBackup(BackupItem item)", "await Task.Run(() => BackupDeleter.Delete("),
            ("private async Task DeleteBackups(IReadOnlyList<BackupItem> chosen, string askedIn)", "await Task.Run(() => BackupDeleter.Delete("),
            ("public async void DeleteArchive(ArchivedItem item)", "await Task.Run(() => ArchiveDeleter.Delete("),
        ];
        foreach ((string signature, string call) in callers)
        {
            string body = Member(sidebar, signature);
            Assert.Contains(call, body);
            Assert.Contains("if (_aDeleteIsUnderWay) return;", body);
            Assert.Contains("_aDeleteIsUnderWay = true;", body);
            Assert.Contains("finally { _aDeleteIsUnderWay = false; }", body);
            Assert.True(body.IndexOf("if (_aDeleteIsUnderWay) return;", StringComparison.Ordinal) < body.IndexOf(call, StringComparison.Ordinal), signature);
        }
        Assert.Contains("await Task.Run(() => BackupDeleter.DeleteForGood(", sidebar);
        Assert.Contains("await Task.Run(() => ArchiveDeleter.DeleteForGood(", sidebar);
    }

    /// <summary>
    /// (21) Win-10 review LOW 1: a backup another program holds open is
    /// named with the system's own sharing-violation sentence
    /// (Win32Exception(32)), never an HRESULT, whether the shell's call or
    /// its PostDeleteItem says so.
    /// </summary>
    [Fact]
    public void ABackupHeldOpenIsTheSystemsOwnSharingViolationSentence()
    {
        string sentence = new System.ComponentModel.Win32Exception(32).Message;
        foreach ((int perform, int post) in new[] { (unchecked((int)0x80070020), 0), (0, unchecked((int)0x80070020)), (unchecked((int)0x80004005), unchecked((int)0x80070020)),
                                                         // measured in VM B (899-w9e-held-open-measure.ps1): a file held open, any share mode
                                                         (unchecked((int)0x80270027), unchecked((int)0x80270027)), (unchecked((int)0x80270027), 0) })
        {
            Exception failure = UndoSystemRecycleBin.FailureFor(perform, post)!;
            Assert.Equal(sentence, failure.Message);
            Assert.DoesNotContain("HRESULT", failure.Message);
        }
        Assert.Null(UndoSystemRecycleBin.FailureFor(0, 0));
    }

    /// <summary>(17) The commands carry no ellipsis: the Course menu, the backup row's menu, the pane, All Backups.</summary>
    [Fact]
    public void TheCommandsCarryNoEllipsis()
    {
        string menus = File.ReadAllText(Path.Combine(WindowsApp, "Plantoir", "MainWindow.Menus.cs"));
        string window = File.ReadAllText(Path.Combine(WindowsApp, "Plantoir", "MainWindow.xaml.cs"));
        string sidebar = File.ReadAllText(Path.Combine(WindowsApp, "Plantoir", "Views", "SidebarPane.xaml.cs"));
        Assert.Contains("Add(course, \"Delete Backup\", \"courseDeleteBackup\", Item.DeleteBackup);", menus);
        Assert.Contains("BackupDeleteWording.DeleteBackupsCommand(1), () => Sidebar.DeleteBackup(backup),", window);
        Assert.Contains("MenuItem(BackupDeleteWording.DeleteBackupsCommand(1), Glyphs.Remove, Selecting(row, () => DeleteBackup(item)))", sidebar);
        Assert.Contains("internal static string DeleteBackupsLabel(int count) => BackupDeleteWording.AllBackupsButton(count);", sidebar);
        foreach (string code in new[] { menus, window, sidebar })
        {
            Assert.DoesNotContain("Delete Backup\u2026", code);
            Assert.DoesNotContain("Delete Backups\u2026", code);
            Assert.DoesNotContain("Backup\u2026\" : $\"Delete {count} Backups\u2026", code);
        }
    }

    /// <summary>
    /// (18) The shell's call never asks a question of its own: no
    /// FOF_WANTNUKEWARNING (0x4000) in its flags, and FOF_NOCONFIRMATION
    /// (0x10) and FOF_SILENT (0x4) in them, so Windows' own "delete
    /// permanently?" box can never show; Plantoir's question is the only one.
    /// </summary>
    [Fact]
    public void TheRecycleBinCallAsksNothingOfItsOwn()
    {
        string code = File.ReadAllText(Path.Combine(WindowsApp, "Plantoir.Core", "Undo", "UndoTrashOp.cs"));
        const string Declaration = "private const uint Flags = ";
        int start = code.IndexOf(Declaration, StringComparison.Ordinal) + Declaration.Length;
        string expression = code[start..code.IndexOf(';', start)];
        uint flags = 0;
        foreach (string part in expression.Split('|'))
            flags |= Convert.ToUInt32(part.Trim(), 16);
        Assert.Equal(0u, flags & 0x4000u);
        Assert.Equal(0x10u, flags & 0x10u);
        Assert.Equal(0x4u, flags & 0x4u);
    }

    private static string KeyIn(JsonObject root, string dotted)
    {
        JsonNode node = root;
        foreach (string part in dotted.Split('.')) node = node[part]!;
        return node.GetValue<string>();
    }
}
