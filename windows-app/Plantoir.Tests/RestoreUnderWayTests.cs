using System.Text.RegularExpressions;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #1257: a course's restore runs off the window's thread, so the teacher can
/// do something else meanwhile (the mac's <c>RestoreUnderWayTests</c>): close
/// Plantoir, open another folder in the window, press Delete Archive, or type
/// in another course's settings. The views are read from their source.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class RestoreUnderWayTests : IDisposable
{
    // MARK: - Stored properties

    private const string Folder = @"C:\Courses 2026";
    private const string Guard = "if (TheFolderMovedUnderThisConfirmation(askedIn)) return;";

    /// <summary>A deadline for a step that never came, never a wait for behaviour.</summary>
    private static readonly TimeSpan Deadline = TimeSpan.FromMinutes(2);

    // MARK: - Initializer

    public RestoreUnderWayTests() => CourseActivity.Reset();

    public void Dispose() => CourseActivity.Reset();

    // MARK: - Functions: closing Plantoir

    [Fact]
    public async Task AQuitWaitsForEveryRestoreUnderWay()
    {
        Assert.True(CourseActivity.WhenNoRestoreHoldsAQuit().IsCompletedSuccessfully, "a quit waits with no restore under way");
        IDisposable first = CourseActivity.BeginRestore(Folder, "ICS3U");
        IDisposable second = CourseActivity.BeginRestore(Folder, "ICS4U");
        Task wait = CourseActivity.WhenNoRestoreHoldsAQuit();
        first.Dispose();
        Assert.True(CourseActivity.AnyRestoreHoldsAQuit());
        Assert.False(CourseActivity.ARestoreHoldsAQuit(Folder, "ICS3U"));
        Assert.True(CourseActivity.ARestoreHoldsAQuit(Folder, "ICS4U"));
        // The wait asks again on another thread, so a fault has a second to show itself; what is right never ends here.
        Assert.NotSame(wait, await Task.WhenAny(wait, Task.Delay(TimeSpan.FromSeconds(1))));
        second.Dispose();
        await wait.WaitAsync(Deadline);
    }

    /// <summary>The copy is the quit question's to ask about, whichever record of the restore is looked at.</summary>
    [Fact]
    public void ARestoreWhoseCourseIsBeingCopiedHoldsNoQuit()
    {
        using IDisposable atThePress = CourseActivity.BeginRestore(Folder, "ICS3U");
        using IDisposable inside = CourseActivity.BeginRestore(Folder, "ICS3U");
        using (CourseActivity.BeginCopy(Folder, "ICS3U")) Assert.False(CourseActivity.AnyRestoreHoldsAQuit());
        Assert.True(CourseActivity.AnyRestoreHoldsAQuit());
        using (CourseActivity.BeginCopy(Folder, "ICS4U")) Assert.True(CourseActivity.AnyRestoreHoldsAQuit(), "another course's copy lets the quit go");
    }

    [Fact]
    public void TheLastWindowsCloseWaitsForARestoreAskingNothing()
    {
        string handler = Method(Source("MainWindow.xaml.cs"), "private async void AskBeforeQuittingThroughWork(");
        int second = At(handler, "if (_waitingForRestores) { args.Cancel = true; pass.NotAQuit(); return; }", 0);
        Assert.True(second < At(handler, "QuitConfirmation.ShouldAsk(", 0), "a second close asks while the first waits");
        int goAhead = At(handler, "pass.GoAhead();", 0);
        int decided = At(handler, "bool waitsForRestores = !Services.SessionEnding.IsEnding && CourseActivity.AnyRestoreHoldsAQuit();", goAhead);
        int goesThrough = At(handler, "pass.TheCloseGoesThrough();", decided);
        Assert.Contains("!waitsForRestores", handler[decided..goesThrough]);
        int begins = At(handler, "_waitingForRestores = true;", goesThrough);
        int waits = At(handler, "await CourseActivity.WhenNoRestoreHoldsAQuit();", begins);
        int ends = At(handler, "_waitingForRestores = false;", waits);
        At(handler, "Close();", ends);
        Assert.Contains("_waitingForRestores = false;", handler[handler.LastIndexOf("catch (Exception ex)", StringComparison.Ordinal)..]);
    }

    /// <summary>The course keeps its copy mark for the whole restore; the question names it only while there is a copy to ask about.</summary>
    [Fact]
    public void TheQuitQuestionLeavesOutARestoreTheQuitWaitsFor()
    {
        string copies = Method(Source("Views", "SidebarPane.Menus.cs"), "internal static IReadOnlyList<string> CopiesBeingSaved(");
        int leftOut = At(copies, "if (CourseActivity.ARestoreHoldsAQuit(mark[..mark.LastIndexOf('|')], code)) continue;", 0);
        Assert.True(leftOut < At(copies, "codes.Add(", 0));
    }

    /// <summary>From the quit until it is taken back no restore begins, and every window draws its Restores again at both.</summary>
    [Fact]
    public void NoRestoreBeginsOnceAQuitHasGoneAhead()
    {
        Assert.Contains("if (QuitGoingAhead.Shared.HasGoneAhead) return true;", Method(Source("Views", "SidebarPane.xaml.cs"), "internal bool RestoreWaits(string courseCode)"));
        string window = Source("MainWindow.xaml.cs");
        Assert.Contains("SidebarPane.TheQuitChanged();", Method(window, "private async void AskBeforeQuittingThroughWork("));
        Assert.Contains("SidebarPane.TheQuitChanged();", Method(window, "private void LetHeldCopiesGo()"));
    }

    /// <summary>A course that was removed has nothing to copy first, and only the door holds it: from the press, until just before the list is read again.</summary>
    [Theory]
    [InlineData("private async Task RestoreWholeCourse(", "using (CourseActivity.BeginRestore(askedIn, item.CourseCode))")]
    [InlineData("private async Task RestoreFromTheArchive(", "using (item.SectionNumber is null ? CourseActivity.BeginRestore(askedIn, item.CourseCode) : null)")]
    public void TheCourseIsHeldFromThePress(string signature, string holds)
    {
        string method = Method(Source("Views", "SidebarPane.xaml.cs"), signature);
        int held = At(method, holds, 0);
        int marked = At(method, "_zipping.Add(zipKey);", held);
        At(method, "await Task.Run(", marked);
        Assert.DoesNotContain("await ", method[held..marked]);
        int letGo = At(method, "\n            }\n", held);
        Assert.True(letGo > At(method, "_zipping.Remove(zipKey);", marked), "the course is let go of before the restore ends");
        Assert.True(letGo < At(method, "ReadAgainAfterARestoreOf(", 0), "the list is read while the course is still held");
    }

    // MARK: - Functions: the window shows another folder by now

    /// <summary>Every way out of both restores asks which folder the window shows before it says anything, and every Try Again asks once more.</summary>
    [Theory]
    [InlineData("private async Task RestoreWholeCourse(", 4, "await RestoreWholeCourse(item);")]
    [InlineData("private async Task RestoreFromTheArchive(", 5, "await RestoreFromTheArchive(item);")]
    public void NothingIsSaidInAWindowThatShowsAnotherFolder(string signature, int failures, string again)
    {
        string method = Method(Source("Views", "SidebarPane.xaml.cs"), signature);
        MatchCollection caught = Regex.Matches(method, @"\n        catch \([^\n]*\)\n        \{\n(?<first>[^\n]*)\n");
        Assert.Equal(failures, caught.Count);
        foreach (Match one in caught) Assert.Equal(Guard, one.Groups["first"].Value.Trim());
        int said = At(method, "await SayWhatARestoreKept(", 0);
        int asked = method.LastIndexOf(Guard, said, StringComparison.Ordinal);
        Assert.True(asked > caught[^1].Index, "what was kept is said without asking which folder the window shows");
        Assert.DoesNotContain("await ", method[asked..said]);
        // The materials' alert asks it inside, for every command that shows it.
        foreach (string before in method.Split(again)[..^1])
        {
            string condition = before[before.LastIndexOf("if (await AskToTryAgain", StringComparison.Ordinal)..];
            Assert.True(condition.Contains("AfterTheMaterials(", StringComparison.Ordinal)
                        || condition.Contains("&& !TheFolderMovedUnderThisConfirmation(askedIn))", StringComparison.Ordinal), condition);
        }
    }

    /// <summary>Restore Section N too: its Try Again would otherwise put one folder's backup into the other's course.</summary>
    [Fact]
    public void ASectionsTryAgainRunsOnlyInTheFolderItWasAskedIn()
    {
        Assert.Matches(@"AskToTryAgainAfterAHeldFile\(result\.Title, result\.Message\)\s*&& !TheFolderMovedUnderThisConfirmation\(askedIn\)\)\s*await RestoreOneSection\(",
            Method(Source("Views", "SidebarPane.xaml.cs"), "private async Task RestoreOneSection("));
    }

    /// <summary>Back Up Now too: its Try Again would otherwise save one folder's course among the other's backups.</summary>
    [Fact]
    public void BackUpNowsTryAgainRunsOnlyInTheFolderItWasAskedIn()
    {
        Assert.Matches(@"AskToTryAgainAfterAHeldFile\(alert\.Title, alert\.Message\)\s*&& !TheFolderMovedUnderThisConfirmation\(askedIn\)\)\s*await BackUpCourse\(course\);",
            Method(Source("Views", "SidebarPane.xaml.cs"), "private async Task BackUpCourse("));
    }

    // MARK: - Functions: Delete Archive

    /// <summary>The page, the row's menu, the menu bar and the press itself, for one archive and for a group.</summary>
    [Fact]
    public void DeleteArchiveWaitsAtEveryDoorWhileItsCourseIsRestored()
    {
        string sidebar = Source("Views", "SidebarPane.xaml.cs");
        string groups = Source("Views", "SidebarPane.ArchivedGroups.cs");
        string window = Source("MainWindow.xaml.cs");
        string menus = Source("MainWindow.Menus.cs");
        Assert.Contains("|| (Workspace.WorkspacePath is { } folder && CourseActivity.CourseIsBeingRestored(folder, item.CourseCode));", sidebar);
        Assert.Contains("ReadsAgainWhileOpen(menu, () => delete.IsEnabled = !DeleteArchiveWaits(item));", Method(sidebar, "private MenuFlyout ArchivedMenu("));
        Assert.Contains("if (askedIn is null || DeleteArchiveWaits(item)) return;", Method(sidebar, "public async void DeleteArchive("));
        Assert.Contains("if (DeleteArchiveWaits(item)) return true;", Method(groups, "internal bool DeleteArchivedGroupWaits("));
        Assert.Contains("ReadsAgainWhileOpen(menu, () => delete.IsEnabled = !DeleteArchivedGroupWaits(group));", Method(groups, "private MenuFlyout ArchivedGroupMenu("));
        Assert.Contains("if (askedIn is null || DeleteArchivedGroupWaits(group)) return;", Method(groups, "public async void DeleteArchivedGroup("));
        Assert.Contains("_deleteArchiveWaitsAsDrawn = Sidebar.DeleteArchiveWaits(item);", window);
        Assert.Contains("_deleteArchiveWaitsAsDrawn = Sidebar.DeleteArchivedGroupWaits(group);", window);
        string stale = Method(window, "private bool RestorePaneIsStale()");
        Assert.Contains("if (Sidebar.DeleteArchiveWaits(item) != _deleteArchiveWaitsAsDrawn) return true;", stale);
        Assert.Contains("if (Sidebar.DeleteArchivedGroupWaits(group) != _deleteArchiveWaitsAsDrawn) return true;", stale);
        Assert.Contains("Restoring = (archived is not null && Sidebar.DeleteArchiveWaits(archived))", menus);
        Assert.Contains("|| (archivedGroup is not null && Sidebar.DeleteArchivedGroupWaits(archivedGroup)),", menus);
    }

    // MARK: - Functions: settings being typed in another course

    [Fact]
    public void TheReadingAfterARestoreKeepsWhatIsTypedInAnotherCourseOnly()
    {
        Course other = ACourse("TST2O", "Two");
        Course restored = ACourse("TST1O", "One");
        other.Configuration.CourseName = "Typed, not saved";
        restored.Configuration.CourseName = "Typed before the restore";
        Course restoredNow = ACourse("TST1O", "From the backup");
        Course otherNow = ACourse("TST2O", "Two");

        List<Course> shown = CourseRereading.KeepingUnsavedEdits([restoredNow, otherNow], CourseRereading.AllBut("tst1o", [restored, other]));

        Assert.Equal(2, shown.Count);
        Assert.Same(restoredNow, shown[0]);
        Assert.Equal("From the backup", shown[0].Configuration.CourseName);
        Assert.Same(other, shown[1]);
        Assert.Equal("Typed, not saved", shown[1].Configuration.CourseName);
    }

    [Theory]
    [InlineData("private async Task RestoreOneSection(", "ReadAgainAfterARestoreOf(item.CourseCode);")]
    [InlineData("private async Task RestoreWholeCourse(", "ReadAgainAfterARestoreOf(item.CourseCode);")]
    [InlineData("private async Task RestoreFromTheArchive(", "ReadAgainAfterARestoreOf(back.CourseCode);")]
    public void EveryRestoreReadsTheListThatWay(string signature, string reads)
    {
        string sidebar = Source("Views", "SidebarPane.xaml.cs");
        string method = Method(sidebar, signature);
        Assert.Contains(reads, method);
        Assert.DoesNotContain("Workspace.Reload();", method);
        Assert.Contains("Workspace.ReloadKeepingUnsavedEdits(CourseRereading.AllBut(folder, Workspace.Courses));", sidebar);
    }

    // MARK: - Functions: helpers

    private static Course ACourse(string code, string name) =>
        new(code, Path.Combine(Path.GetTempPath(), "plantoir-restore-under-way", code),
            CourseConfiguration.FromBytes(System.Text.Encoding.UTF8.GetBytes($"{{\"course_code\":\"{code}\",\"course_name\":\"{name}\"}}")));

    private static string Source(params string[] parts) =>
        File.ReadAllText(Path.Combine([ContractLoader.RepositoryRoot, "windows-app", "Plantoir", .. parts])).Replace("\r\n", "\n");

    /// <summary>One method of a source file, from its first line to its closing brace.</summary>
    private static string Method(string source, string firstLine)
    {
        int start = At(source, firstLine, 0);
        return source[start..At(source, "\n    }\n", start)];
    }

    private static int At(string text, string what, int from)
    {
        int at = text.IndexOf(what, from, StringComparison.Ordinal);
        Assert.True(at >= 0, "not found: " + what);
        return at;
    }
}
