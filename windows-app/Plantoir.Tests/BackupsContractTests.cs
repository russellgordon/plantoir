using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// <c>course-management.json → backups</c> (#283 / mac #242): the pruning that
/// follows a new backup, and deleting several at once.
/// Every case is read from the contract, never retyped.
/// </summary>
[Collection(SharedActivityState.Name)]
public class BackupsContractTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"plantoir-backups-{Guid.NewGuid():N}");

    public BackupsContractTests()
    {
        Directory.CreateDirectory(_root);
        HeldBackups.Reset();
    }

    public void Dispose()
    {
        HeldBackups.Reset();
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static JsonObject Backups => ContractLoader.LoadJson("course-management.json")["backups"]!.AsObject();

    private string CoursesDir(string name)
    {
        string dir = Path.Combine(_root, name, "courses");
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void CourseManagement_Backups_PruneCases()
    {
        int n = 0;
        var cases = Backups["pruneCases"]!.AsArray();
        var failures = new List<(string Name, string Why)>();
        foreach (var c in cases)
        {
            string course = c!["course"]!.ToString();
            string courses = CoursesDir($"prune{n++}");
            string dir = CourseArchiver.BackupsDirectory(courses, course);
            Directory.CreateDirectory(dir);
            foreach (var name in c["existing"]!.AsArray()) File.WriteAllText(Path.Combine(dir, name!.ToString()), "z");

            CourseArchiver.PruneBackups(course, courses, new DateTime(2026, 9, 20));

            var expectDeleted = c["expectDeleted"]!.AsArray().Select(x => x!.ToString()).ToHashSet();
            foreach (var name in c["existing"]!.AsArray().Select(x => x!.ToString()))
            {
                if (File.Exists(Path.Combine(dir, name)) == expectDeleted.Contains(name))
                    failures.Add((c["name"]!.ToString(),
                        $"{name} should {(expectDeleted.Contains(name) ? "" : "not ")}have been deleted."));
            }
        }

        // A case this app owes (the Section menu's own backups, #489) is held
        // open by name; the ledger fails the day it starts passing.
        var names = cases.Select(c => c!["name"]!.ToString()).ToList();
        var failing = failures.Select(f => f.Name).ToHashSet();
        var deferred = NamedGapLedger.GapsIn(
            NamedGapLedger.BackupPruneCases, names, names.Where(caseName => !failing.Contains(caseName)));
        var unexplained = failures.Where(f => !deferred.Contains(f.Name)).Select(f => $"{f.Name}: {f.Why}").ToList();
        Assert.True(unexplained.Count == 0, string.Join("\n", unexplained));
    }

    [Fact]
    public void CourseManagement_Backups_DeleteCases()
    {
        int n = 0;
        foreach (var c in Backups["deleteCases"]!.AsArray())
        {
            string courses = CoursesDir($"delete{n++}");
            string dir = CourseArchiver.BackupsDirectory(courses, "ICS3U");
            Directory.CreateDirectory(dir);
            var items = new Dictionary<string, BackupItem>();
            foreach (var name in c!["backups"]!.AsArray().Select(x => x!.ToString()))
            {
                string path = Path.Combine(dir, name);
                File.WriteAllText(path, "z");
                items[name] = BackupItem.From(path, "ICS3U")!;
            }
            var holds = c["heldByAnOpenConversation"]!.AsArray()
                .Select(x => HeldBackups.HoldWhileOpen(items[x!.ToString()].FilePath)).ToList();

            var held = HeldBackups.For(Path.GetDirectoryName(courses)!, items.Values, _ => Array.Empty<int>());
            var outcome = TestBackupDeleter.Delete(c["delete"]!.AsArray().Select(x => items[x!.ToString()]), held, null);
            holds.ForEach(h => h.Dispose());

            Assert.Equal(c["expectDeleted"]!.AsArray().Select(x => x!.ToString()).Order(),
                         outcome.Deleted.Select(b => Path.GetFileName(b.FilePath)).Order());
            Assert.Equal(c["expectKept"]!.AsArray().Select(x => x!.ToString()).Order(),
                         outcome.Kept.Select(b => Path.GetFileName(b.FilePath)).Order());
            foreach (var name in items.Keys)
                Assert.Equal(!outcome.Deleted.Any(b => Path.GetFileName(b.FilePath) == name),
                             File.Exists(Path.Combine(dir, name)));
        }
    }

    /// <summary>
    /// #912 W11a: a whole backup's name as its small twin would be called, for
    /// every name the assistant or a menu made; a teacher's own, an archive and
    /// anything else unchanged.
    /// </summary>
    private static string SmallTwinIfMadeByAProgram(string name, string course)
    {
        if (BackupItem.From(name, course) is not { } item || item.Maker is BackupMaker.Teacher)
        {
            return name;
        }
        return name[..^".zip".Length] + Plantoir.Core.SharedMedia.SharedMediaNames.SmallBackupEnding + ".zip";
    }

    /// <summary>
    /// #912 W11a (the mac's 785b-5a-1): every prune case, run again with each
    /// assistant and menu name given the small ending, deletes the same backups,
    /// the names compared through <see cref="BackupItem.NameAsShown"/>.
    /// </summary>
    [Fact]
    public void ThePruneCasesGiveTheSameOutcomeWhenTheProgramsCopiesAreSmall()
    {
        int n = 0;
        var failures = new List<string>();
        foreach (var c in Backups["pruneCases"]!.AsArray())
        {
            string course = c!["course"]!.ToString();
            string courses = CoursesDir($"small-prune{n++}");
            string dir = CourseArchiver.BackupsDirectory(courses, course);
            Directory.CreateDirectory(dir);
            var smallNames = new List<string>();
            foreach (var name in c["existing"]!.AsArray())
            {
                string smallName = SmallTwinIfMadeByAProgram(name!.ToString(), course);
                File.WriteAllText(Path.Combine(dir, smallName), "z");
                smallNames.Add(smallName);
            }

            CourseArchiver.PruneBackups(course, courses, new DateTime(2026, 9, 20));

            var expectDeleted = c["expectDeleted"]!.AsArray().Select(x => x!.ToString()).ToHashSet();
            foreach (string smallName in smallNames)
            {
                bool shouldBeDeleted = expectDeleted.Contains(BackupItem.NameAsShown(smallName));
                if (File.Exists(Path.Combine(dir, smallName)) == shouldBeDeleted)
                    failures.Add($"{c["name"]}: {smallName} should {(shouldBeDeleted ? "" : "not ")}have been deleted.");
            }
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    /// <summary>#912 W11a: every delete case, with the assistant's and the menus' names small, deletes and keeps the same backups.</summary>
    [Fact]
    public void TheDeleteCasesGiveTheSameOutcomeWhenTheProgramsCopiesAreSmall()
    {
        int n = 0;
        foreach (var c in Backups["deleteCases"]!.AsArray())
        {
            string courses = CoursesDir($"small-delete{n++}");
            string dir = CourseArchiver.BackupsDirectory(courses, "ICS3U");
            Directory.CreateDirectory(dir);
            var items = new Dictionary<string, BackupItem>();
            foreach (var name in c!["backups"]!.AsArray().Select(x => x!.ToString()))
            {
                string path = Path.Combine(dir, SmallTwinIfMadeByAProgram(name, "ICS3U"));
                File.WriteAllText(path, "z");
                BackupItem? listed = BackupItem.From(path, "ICS3U");
                Assert.True(listed is not null, Path.GetFileName(path) + " is not listed");
                items[name] = listed!;
            }
            var holds = c["heldByAnOpenConversation"]!.AsArray()
                .Select(x => HeldBackups.HoldWhileOpen(items[x!.ToString()].FilePath)).ToList();

            var held = HeldBackups.For(Path.GetDirectoryName(courses)!, items.Values, _ => Array.Empty<int>());
            var outcome = TestBackupDeleter.Delete(c["delete"]!.AsArray().Select(x => items[x!.ToString()]), held, null);
            holds.ForEach(h => h.Dispose());

            Assert.Equal(c["expectDeleted"]!.AsArray().Select(x => x!.ToString()).Order(),
                         outcome.Deleted.Select(b => BackupItem.NameAsShown(Path.GetFileName(b.FilePath))).Order());
            Assert.Equal(c["expectKept"]!.AsArray().Select(x => x!.ToString()).Order(),
                         outcome.Kept.Select(b => BackupItem.NameAsShown(Path.GetFileName(b.FilePath))).Order());
        }
    }

    /// <summary>
    /// 785b-7 (Russell, 2026-12-07: "Don't show backup sizes at all."): the
    /// <c>backups deleted</c> line names the backups it deleted and no size.
    /// </summary>
    [Fact]
    public void TheTrailLineNamesNoSize()
    {
        var deleted = BackupItem.From(@"C:\x\_backups\ICS3U\ICS3U_backup_2026-09-01_120000.zip", "ICS3U")!;
        var kept = BackupItem.From(@"C:\x\_backups\ICS3U\ICS3U_backup_2026-09-02_120000_assistant-section2.zip", "ICS3U")!;
        var outcome = new BackupDeleter.Outcome(new[] { deleted }, new[] { kept }, Array.Empty<BackupDeleter.Failure>());
        string line = BackupDeleter.TrailLine(outcome);
        string beforeKept = line.Split("; kept")[0];
        Assert.Equal("moved 1 backup of ICS3U to the Recycle Bin: ICS3U_backup_2026-09-01_120000.zip", beforeKept);
    }
}

[Collection(SharedActivityState.Name)]
public class BackupDeleterTests
{
    private static BackupItem Item(string name) => BackupItem.From($@"C:\x\_backups\ICS3U\{name}", "ICS3U")!;

    [Fact]
    public void OneFileThatWillNotDeleteIsReportedAndTheOthersStillGo()
    {
        string work = Path.Combine(Path.GetTempPath(), $"plantoir-deleteone-{Guid.NewGuid():N}");
        try
        {
            string dir = CourseArchiver.BackupsDirectory(Path.Combine(work, "wf", "courses"), "ICS3U");
            Directory.CreateDirectory(dir);
            var names = new[] { "ICS3U_backup_2026-09-01_120000.zip", "ICS3U_backup_2026-09-02_120000.zip", "ICS3U_backup_2026-09-03_120000.zip" };
            foreach (string name in names) File.WriteAllText(Path.Combine(dir, name), "z");
            var a = BackupItem.From(Path.Combine(dir, names[0]), "ICS3U")!;
            var b = BackupItem.From(Path.Combine(dir, names[1]), "ICS3U")!;
            var c = BackupItem.From(Path.Combine(dir, names[2]), "ICS3U")!;
            var bin = new UndoBinForSeveral(new UndoStandInRecycleBin(Path.Combine(work, "Recycle Bin")));
            bin.FailsFor[names[1]] = new IOException("in use");
            var outcome = TestBackupDeleter.Delete(new[] { a, b, c }, new HashSet<string>(), null, bin);
            Assert.Equal(new[] { a, c }, outcome.Deleted);
            Assert.Single(outcome.Failed);
            Assert.Equal(b, outcome.Failed[0].Item);
            Assert.Equal("in use", outcome.Failed[0].Problem);
        }
        finally { try { Directory.Delete(work, recursive: true); } catch { } }
    }

    /// <summary>
    /// Ruling 9: an outside assistant's hold is the zip ON ITS RECORD, counted
    /// only while that pid holds a live assist lease — not "the newest
    /// assistant backup", which released its zip whenever the app's own
    /// assistant had made a later one. A FAKE pid stands for plantoir-mcp.
    /// </summary>
    [Fact]
    public void TheBackupOnAnotherProgramsRecordIsHeldAndOnlyWhileItLives()
    {
        string work = Path.Combine(Path.GetTempPath(), $"plantoir-heldrecord-{Guid.NewGuid():N}");
        try
        {
            string theirs = Path.Combine(work, "courses", "_backups", "ICS3U", "ICS3U_backup_2026-08-01_120000_assistant-section2.zip");
            string later = Path.Combine(work, "courses", "_backups", "ICS3U", "ICS3U_backup_2026-09-02_120000_assistant-section2.zip");
            string record = HeldBackups.RecordFor(work, "ICS3U", 424242);
            Directory.CreateDirectory(Path.GetDirectoryName(record)!);
            File.WriteAllText(record, theirs);
            var backups = new[] { BackupItem.From(theirs, "ICS3U")!, BackupItem.From(later, "ICS3U")! };

            var held = HeldBackups.For(work, backups, _ => new[] { 424242 });
            Assert.Contains(Path.GetFullPath(theirs), held);
            Assert.DoesNotContain(Path.GetFullPath(later), held);

            Assert.Empty(HeldBackups.For(work, backups, _ => Array.Empty<int>()));   // the session is gone
        }
        finally { try { Directory.Delete(work, true); } catch { } }
    }

    [Fact]
    public void HoldsAreCountedSoOneOfTwoClosingKeepsTheHold()
    {
        HeldBackups.Reset();
        string zip = Path.Combine(Path.GetTempPath(), "ICS3U_backup_2026-09-02_120000_assistant-section2.zip");
        var first = HeldBackups.HoldWhileOpen(zip);
        var second = HeldBackups.HoldWhileOpen(zip);
        first.Dispose();
        Assert.Contains(Path.GetFullPath(zip), HeldBackups.InThisApp());
        second.Dispose();
        Assert.DoesNotContain(Path.GetFullPath(zip), HeldBackups.InThisApp());
    }

    [Fact]
    public void TheTrailLineNamesFilesAndWhatWasKept()
    {
        var a = Item("ICS3U_backup_2026-09-01_120000.zip");
        var k = Item("ICS3U_backup_2026-09-02_120000_assistant-section2.zip");
        var outcome = new BackupDeleter.Outcome(new[] { a }, new[] { k }, Array.Empty<BackupDeleter.Failure>());
        string line = BackupDeleter.TrailLine(outcome);
        Assert.Contains("moved 1 backup of ICS3U to the Recycle Bin: ICS3U_backup_2026-09-01_120000.zip", line);
        Assert.Contains("kept because an open assistant conversation can restore from it: ICS3U_backup_2026-09-02_120000_assistant-section2.zip", line);
    }

    /// <summary>A delete that deleted nothing leaves no "backups deleted" line, on either path.</summary>
    [Fact]
    public void ADeleteThatDeletedNothingWritesNoLineOnlyWhenNothingFailedOrWasGone()
    {
        // Since #1083 (Round 30) a delete that deleted nothing is written too,
        // with each file's kind of error; one that only kept backups for an
        // open conversation is still the teacher's own choice and writes none.
        var a = Item("ICS3U_backup_2026-09-01_120000.zip");
        var kept = new BackupDeleter.Outcome(Array.Empty<BackupItem>(), new[] { a }, Array.Empty<BackupDeleter.Failure>());
        var failed = new BackupDeleter.Outcome(Array.Empty<BackupItem>(), Array.Empty<BackupItem>(),
                                               new[] { new BackupDeleter.Failure(a, "in use", "IOException 0x80070020") });
        var gone = new BackupDeleter.Outcome(Array.Empty<BackupItem>(), Array.Empty<BackupItem>(), Array.Empty<BackupDeleter.Failure>())
            { AlreadyGone = new[] { a } };
        Assert.False(BackupDeleter.WritesATrailLine(kept));
        Assert.True(BackupDeleter.WritesATrailLine(failed));
        Assert.True(BackupDeleter.WritesATrailLine(gone));
        Assert.True(BackupDeleter.WritesATrailLine(
            new BackupDeleter.Outcome(new[] { a }, Array.Empty<BackupItem>(), Array.Empty<BackupDeleter.Failure>())));
        Assert.Equal("could not move 1 backup of ICS3U " + BackupDeleteWording.ForWindows("to the Trash")
                     + ": ICS3U_backup_2026-09-01_120000.zip: IOException 0x80070020", BackupDeleter.TrailLine(failed));
        Assert.Equal("could not delete 1 backup of ICS3U: ICS3U_backup_2026-09-01_120000.zip: IOException 0x80070020",
                     BackupDeleter.TrailLine(failed with { DeletedForGood = true }));
        Assert.Equal("1 backup of ICS3U was already gone: ICS3U_backup_2026-09-01_120000.zip", BackupDeleter.TrailLine(gone));
        Assert.DoesNotContain("in use", BackupDeleter.TrailLine(failed));
    }

    /// <summary>
    /// #468 (mac #458, <c>backups deleted.carries</c>): what an outside
    /// session still open made is named APART from what the window holds —
    /// the window's clause as it always read, the session's beside it.
    /// </summary>
    [Fact]
    public void TheTrailLineTellsASessionsKeptBackupFromTheWindows()
    {
        var a = Item("ICS3U_backup_2026-09-01_120000.zip");
        var window = Item("ICS3U_backup_2026-09-02_120000_assistant-section2.zip");
        var session = Item("ICS3U_backup_2026-09-03_120000_assistant-section1.zip");
        var outcome = new BackupDeleter.Outcome(new[] { a }, new[] { window, session }, Array.Empty<BackupDeleter.Failure>());
        string line = BackupDeleter.TrailLine(outcome,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.GetFullPath(session.FilePath) });
        Assert.Contains("; kept because an open assistant conversation can restore from it: ICS3U_backup_2026-09-02_120000_assistant-section2.zip;", line);
        Assert.Contains("; kept ICS3U_backup_2026-09-03_120000_assistant-section1.zip, which a Claude, Codex or GitHub Copilot session still open made", line);
        Assert.DoesNotContain("restore from it: ICS3U_backup_2026-09-02_120000_assistant-section2.zip, ICS3U_backup_2026-09-03", line);
    }
}
