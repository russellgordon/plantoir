using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// Every finish of work that ran off the window's thread asks which folder the
/// window shows before it touches this window's list, selection or state
/// (#899 Win-38). Back Up Now, Restore Section N and the whole-course restore
/// zip for seconds, and File > Open Recent is live meanwhile
/// (<c>SubjectMenuRules</c>: Open Working Folder and Open Recent are always
/// enabled), so the window may show another folder when the work comes back.
///
/// <para>These read <c>SidebarPane.xaml.cs</c> as text. The block a guard
/// opens is found by matching braces, so a write written after the guard's
/// block, or in an empty block before the writes, fails. A brace inside a
/// string that is not balanced would mislead it; none is.</para>
/// </summary>
public class BackgroundFinishFolderTests
{
    // MARK: - Stored properties

    private const string Guard = "TheFolderMovedUnderThisConfirmation(askedIn)";

    // MARK: - Functions

    [Fact]
    public void BackUpNowAsksWhichFolderTheWindowShowsBeforeItShowsTheNewBackup()
    {
        string body = MethodBody("private async Task BackUpCourse(");
        AssertEveryWriteIsGuarded(body, "BackUpCourse",
            new[] { "Workspace.IsShowingBackups = true;", "Workspace.Reload();", "_window.ApplyState();" });
    }

    /// <summary>
    /// A whole course's zip holds its materials, so it is made off the window's
    /// thread, marked as Back Up Now marks it (#1257). A second press while it
    /// is made does nothing, and the window then asks which folder it shows.
    /// </summary>
    [Fact]
    public void RemoveCourseZipsOffTheWindowsThreadAndAsksWhichFolderTheWindowShows()
    {
        string run = MethodBody("private async Task<IReadOnlyList<int>> RunTheRemoval(");
        int marked = run.IndexOf("_zipping.Add(zipKey);", StringComparison.Ordinal);
        int zipped = run.IndexOf("return await Task.Run(() => removal.Run(course, coursesDirectory));", StringComparison.Ordinal);
        int cleared = run.IndexOf("_zipping.Remove(zipKey);", StringComparison.Ordinal);
        Assert.True(marked > 0 && zipped > marked && cleared > zipped, "the course is not marked while it is zipped off the window's thread");
        string body = MethodBody("private async Task Remove(Course course, int? sectionNumber)");
        Assert.Contains("if (IsZipping(askedIn, course.Code)) return;", body);
        Assert.DoesNotContain("removal.Run(", body);
        int start = 0;
        for (int shows = 0; shows < 2; shows++)
        {
            int ran = body.IndexOf("await RunTheRemoval(", start, StringComparison.Ordinal);
            int shown = body.IndexOf("ShowRemoved(", Math.Max(ran, 0), StringComparison.Ordinal);
            Assert.True(ran > 0 && shown > ran, "a removal does not show its result");
            Assert.Contains(Guard, body[ran..shown]);
            start = shown;
        }
    }

    /// <summary>
    /// #1257: a restore counts, unpacks and compares the course's materials, so
    /// the whole of it runs off the window's thread, and nothing of the window
    /// is read there: what it needs is read first.
    /// </summary>
    [Theory]
    [InlineData("private async Task RestoreWholeCourse(", "restored = await Task.Run(() => CourseRestorer.RestoreWholeCourse(item, current, coursesDirectory));",
                "Course? current = Workspace.Courses.FirstOrDefault(c => c.Code == item.CourseCode);")]
    [InlineData("private async Task RestoreFromTheArchive(", "back = item.SectionNumber is null ? await Task.Run(() => BringItBack())",
                "IReadOnlyList<Course> courses = [.. Workspace.Courses];")]
    public void ARestoreRunsOffTheWindowsThreadWithWhatItNeedsReadFirst(string signature, string restores, string readFirst)
    {
        string body = MethodBody(signature);
        int read = body.IndexOf(readFirst, StringComparison.Ordinal);
        int folder = body.IndexOf("string coursesDirectory = Workspace.CoursesDirectory();", StringComparison.Ordinal);
        int marked = body.IndexOf("_zipping.Add(zipKey);", StringComparison.Ordinal);
        int restored = body.IndexOf(restores, StringComparison.Ordinal);
        int cleared = body.IndexOf("_zipping.Remove(zipKey);", StringComparison.Ordinal);
        Assert.True(read > 0 && folder > read && marked > folder, "what the restore needs is not read before it starts");
        Assert.True(restored > marked && cleared > restored, "the restore is not run off the window's thread while the course is marked");
    }

    /// <summary>A section's restore from Archived changes the settings of the course on show, which only the window's thread may (#1257).</summary>
    [Fact]
    public void ASectionsRestoreFromArchivedStaysOnTheWindowsThread()
    {
        string body = MethodBody("private async Task RestoreFromTheArchive(");
        Assert.Contains("Task<CourseRestorer.FromArchived> BringItBack() => CourseRestorer.RestoreFromArchived(item, coursesDirectory, courses);", body);
        Assert.Contains("await Task.Run(() => BringItBack()) : await BringItBack();", body);
        Assert.Equal(2, body.Split("Task.Run(").Length);
    }

    [Fact]
    public void RestoreSectionNAsksWhichFolderTheWindowShowsBeforeItReloadsAndSelects()
    {
        string body = MethodBody("private async Task RestoreOneSection(");
        AssertEveryWriteIsGuarded(body, "RestoreOneSection",
            new[] { "ReadAgainAfterARestoreOf(", "Workspace.Selection = new", "_window.ApplyState();" });
    }

    [Fact]
    public void TheWholeCourseRestoreAsksWhichFolderTheWindowShowsBeforeItReloadsAndSelects()
    {
        string body = MethodBody("private async Task RestoreWholeCourse(");
        AssertEveryWriteIsGuarded(body, "RestoreWholeCourse",
            new[] { "ReadAgainAfterARestoreOf(", "Workspace.Selection = new", "_window.ApplyState();" });
    }

    [Fact]
    public void RestoreFromArchiveAsksWhichFolderTheWindowShowsBeforeItReloadsAndSelects()
    {
        string body = MethodBody("private async Task RestoreFromTheArchive(");
        AssertEveryWriteIsGuarded(body, "RestoreFromTheArchive",
            new[] { "Workspace.Selection = null;", "ReadAgainAfterARestoreOf(", "Workspace.Selection = item", "_window.ApplyState();" });
    }

    [Fact]
    public void TheBackupDeletesFinishHoldsItsThreeWritesInsideTheGuardsBlock()
    {
        string body = MethodBody("private async Task FinishBackupDeletion(");
        AssertEveryWriteIsGuarded(body, "FinishBackupDeletion",
            new[] { "Workspace.Selection = null;", "Workspace.Reload();", "_window.ApplyState();" });
    }

    [Fact]
    public void DeleteArchiveHoldsItsThreeWritesInsideTheGuardsBlock()
    {
        string body = MethodBody("public async void DeleteArchive(");
        AssertEveryWriteIsGuarded(body, "DeleteArchive",
            new[] { "Workspace.Selection = null;", "Workspace.Reload();", "_window.ApplyState();" });
    }

    /// <summary>
    /// A backup or archive already gone from disk is not deleted, it FAILS;
    /// the window still re-reads its list so the row goes (sweep int-29
    /// MEDIUM). Both finishes reload on what the deleter says, not on whether
    /// a trail line was written.
    /// </summary>
    [Fact]
    public void BothDeletesReloadWhenSomethingFailedToo()
    {
        string backups = MethodBody("private async Task FinishBackupDeletion(");
        string archive = MethodBody("public async void DeleteArchive(");
        Assert.True(backups.Contains("BackupDeleter.ReloadsTheWindow(outcome)", StringComparison.Ordinal),
            "the backup deletes' finish reloads only on what the trail line asks");
        Assert.True(archive.Contains("ArchiveDeleter.ReloadsTheWindow(outcome)", StringComparison.Ordinal),
            "Delete Archive reloads only on what the trail line asks");
    }

    [Fact]
    public void BothDeletesBringTheOtherWindowsOnTheSameFolderUpToDate()
    {
        string backups = MethodBody("private async Task FinishBackupDeletion(");
        string archive = MethodBody("public async void DeleteArchive(");
        string helper = MethodBody("private void RefreshTheOtherWindowsOn(");
        Assert.Contains("RefreshTheOtherWindowsOn(askedIn)", backups);
        Assert.Contains("RefreshTheOtherWindowsOn(askedIn)", archive);
        Assert.True(helper.Contains("WorkingFolder.IsTheSame(", StringComparison.Ordinal),
            "the other windows are matched by their full path strings, not as the same working folder");
        Assert.DoesNotContain("GetFullPath", helper);
    }

    /// <summary>All Backups' row menu names the command as the Mac's does (<c>deleteBackup.titles</c>).</summary>
    [Fact]
    public void AllBackupsRowMenuSaysDeleteBackupOrDeleteSeveralBackups()
    {
        string code = Code();
        Assert.True(code.Contains("deleteItem.Text = BackupDeleteWording.DeleteBackupsCommand(", StringComparison.Ordinal),
            "All Backups' row menu does not take its Delete command's words from deleteBackup.titles");
        Assert.DoesNotContain("new MenuFlyoutItem { Text = \"Delete\",", code);
    }

    /// <summary>Delete Archive's catch-all: anything that escapes the door is an alert, not a closed app.</summary>
    [Fact]
    public void DeleteArchiveTurnsAnyOtherFailureIntoItsAlert()
    {
        string archive = MethodBody("public async void DeleteArchive(");
        int caught = archive.IndexOf("catch (Exception", StringComparison.Ordinal);
        Assert.True(caught >= 0, "Delete Archive has no catch-all: an exception would leave an async void");
        Assert.True(archive.IndexOf("BackupProblemTitle.DeletingArchive", caught, StringComparison.Ordinal) > caught,
            "Delete Archive's catch-all does not say \"Could not delete the archive\"");
    }

    [Fact]
    public void ABackupThatFailedReloadsTheWindowAndOneThatWasKeptDoesNot()
    {
        var item = new BackupItem("ICS3U", new DateTime(2026, 9, 1, 12, 0, 0), @"C:\b\ICS3U_backup_2026-09-01_120000.zip");
        var none = Array.Empty<BackupItem>();
        var failed = new BackupDeleter.Outcome(none, none, new[] { new BackupDeleter.Failure(item, "gone") });
        var kept = new BackupDeleter.Outcome(none, new[] { item }, Array.Empty<BackupDeleter.Failure>());
        var deleted = new BackupDeleter.Outcome(new[] { item }, none, Array.Empty<BackupDeleter.Failure>());
        Assert.True(BackupDeleter.ReloadsTheWindow(failed), "a backup already gone from disk keeps its row");
        Assert.True(BackupDeleter.ReloadsTheWindow(deleted));
        Assert.False(BackupDeleter.ReloadsTheWindow(kept));
        Assert.True(BackupDeleter.WritesATrailLine(failed), "a delete that deleted nothing is written since #1083");
    }

    /// <summary>A delete whose only backup was already gone from disk still re-reads the list, so its row goes, with nothing said (Round 27 item 6).</summary>
    [Fact]
    public void ABackupOnlyAlreadyGoneReloadsTheWindow()
    {
        var item = new BackupItem("ICS3U", new DateTime(2026, 9, 1, 12, 0, 0), @"C:\b\ICS3U_backup_2026-09-01_120000.zip");
        var none = Array.Empty<BackupItem>();
        var alreadyGone = new BackupDeleter.Outcome(none, none, Array.Empty<BackupDeleter.Failure>()) { AlreadyGone = new[] { item } };
        Assert.True(BackupDeleter.ReloadsTheWindow(alreadyGone), "a backup already gone from disk keeps its row");
    }

    [Fact]
    public void AnArchiveThatCouldNotGoReloadsTheWindow()
    {
        Assert.True(ArchiveDeleter.ReloadsTheWindow(new ArchiveDeleter.Outcome(false, "gone")),
            "an archive already gone from disk keeps its row");
        Assert.True(ArchiveDeleter.ReloadsTheWindow(new ArchiveDeleter.Outcome(true, null)));
        Assert.False(ArchiveDeleter.WritesATrailLine(new ArchiveDeleter.Outcome(false, "gone")));
    }

    /// <summary>The system's no-such-file sentence ends with a full stop in both deletes' alerts.</summary>
    [Fact]
    public void TheNoSuchFileSentenceEndsWithAFullStop()
    {
        Assert.EndsWith(".", PrivateSentence(typeof(BackupDeleter), "NoSuchFileSentence"));
        Assert.EndsWith(".", PrivateSentence(typeof(ArchiveDeleter), "NoSuchFileSentence"));
    }

    private static string PrivateSentence(Type type, string name)
    {
        PropertyInfo? property = type.GetProperty(name, BindingFlags.NonPublic | BindingFlags.Static);
        Assert.True(property is not null, $"{type.Name}.{name} was not found: this test is no longer reading what it thinks.");
        return (string)property!.GetValue(null)!;
    }

    /// <summary>
    /// Each write must sit inside the block of an <c>if (!Guard)</c>, or after
    /// an <c>if (Guard) return;</c>.
    /// </summary>
    private static void AssertEveryWriteIsGuarded(string body, string method, string[] writes)
    {
        var blocks = new List<(int Start, int End)>();
        int earlyReturn = -1;
        int at = 0;
        while ((at = body.IndexOf(Guard, at, StringComparison.Ordinal)) >= 0)
        {
            bool negated = at > 0 && body[at - 1] == '!';
            int closeParen = at + Guard.Length;   // just past "(askedIn)"
            int next = closeParen;
            while (next < body.Length && body[next] != ';' && body[next] != '{') next++;
            string after = body.Substring(closeParen, next - closeParen).TrimStart(')', ' ', '\t', '\r', '\n');
            if (!negated && after.StartsWith("return", StringComparison.Ordinal))
            {
                if (earlyReturn < 0) earlyReturn = at;
            }
            else if (negated && next < body.Length && body[next] == '{')
            {
                blocks.Add((next, MatchingBrace(body, next)));
            }
            at = closeParen;
        }

        int found = 0;
        foreach (string write in writes)
        {
            int index = 0;
            while ((index = body.IndexOf(write, index, StringComparison.Ordinal)) >= 0)
            {
                found++;
                bool guarded = earlyReturn >= 0 && earlyReturn < index;
                foreach (var block in blocks)
                {
                    if (block.Start < index && index < block.End) guarded = true;
                }
                Assert.True(guarded,
                    $"{method}: \"{write}\" runs after the off-thread work without asking whether the window " +
                    "still shows the folder it was started in");
                index += write.Length;
            }
        }
        Assert.True(found >= writes.Length, $"{method} no longer makes the writes this test names: it is not reading what it thinks.");
    }

    private static int MatchingBrace(string code, int open)
    {
        int depth = 0;
        for (int i = open; i < code.Length; i++)
        {
            if (code[i] == '{') depth++;
            if (code[i] == '}')
            {
                depth--;
                if (depth == 0) return i;
            }
        }
        return code.Length;
    }

    private static string MethodBody(string signature)
    {
        string code = Code();
        int start = code.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{signature} was not found: this test is no longer reading what it thinks.");
        int open = code.IndexOf('{', start);
        return code.Substring(start, MatchingBrace(code, open) - start + 1);
    }

    private static string Code()
    {
        string source = File.ReadAllText(Path.Combine(RepoRoot, "windows-app", "Plantoir", "Views", "SidebarPane.xaml.cs"));
        return Regex.Replace(source, @"//[^\n]*", "");
    }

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
