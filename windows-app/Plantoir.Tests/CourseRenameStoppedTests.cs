using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #1031, rulings 227.6 and 227.7 (the mac's <c>CourseRenameStoppedTests</c>
/// by meaning): a course or a club that could not be renamed is told the one
/// true cause and its cure, <c>course-management.json</c> →
/// <c>renameCourseThatStopped</c>, and Try Again renames. The cause is read
/// from the error's type and code and from the folder as it now is, never
/// from the error's words, so every error here says something untrue or
/// nothing at all. Through the fake scheduler.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class CourseRenameStoppedTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string WhatWindowsSays = "what Windows says";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-1031w-");
    private readonly FakeScheduler _scheduler;

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string Courses => Path.Combine(Folder, "courses");
    private string Club => Path.Combine(Courses, "CHESS CLUB");
    private string Page => Path.Combine(Club, "section1", "index.md");

    private static JsonNode Contract => ContractLoader.LoadJson("course-management.json")["renameCourseThatStopped"]!;

    // ---- Initializer ---------------------------------------------------------------

    public CourseRenameStoppedTests()
    {
        CourseActivity.Reset();
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_root, "activity.txt"));
        _scheduler = new FakeScheduler(_root);
        TaskScheduling.ForgetTheList();
        Directory.CreateDirectory(Path.Combine(Club, "section1"));
        File.WriteAllText(Path.Combine(Club, "course_config.json"), "{\n  \"course_code\" : \"CHESS CLUB\",\n  \"section_numbers\" : [1]\n}\n");
        File.WriteAllText(Page, "# Chess Club\n");
        File.WriteAllText(Path.Combine(Folder, Workspace.MarkerLauncher), "");
        File.WriteAllText(Path.Combine(Folder, "deploy.ps1"), "# stub");
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        CourseActivity.Reset();
        _scheduler.Dispose();
        TaskScheduling.ForgetTheList();
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private UndoForThisProcess List() => new(Path.Combine(_root, "state", "undo"), _ => { });

    private void Rename(UndoSeams? seams = null)
    {
        UndoForThisProcess list = List();
        UndoDoor? door = seams is null ? null : new UndoDoor(list.Journal, list.Maintainers, seams: seams, trail: list.Trail);
        CourseRenamer.Rename(ScheduledRun.ReadCourse(Folder, "CHESS CLUB")!, "GO CLUB", Courses, new[] { "CHESS CLUB" }, list, door);
    }

    /// <summary>The rename stopped: its cause, with the club still under its own name and untouched.</summary>
    private void AssertStopped(CourseRenameCause cause, UndoSeams? seams = null)
    {
        var stopped = Assert.Throws<CourseRenameStopped>(() => Rename(seams));
        Assert.Equal(cause, stopped.Cause);
        Assert.Equal("CHESS CLUB could not be renamed.", stopped.Title);
        Assert.Equal(new CourseRenameStopped("CHESS CLUB", "CHESS CLUB", cause).Paragraphs, stopped.Paragraphs);
        Assert.DoesNotContain(WhatWindowsSays, stopped.Message);
        Assert.True(Directory.Exists(Club), "the club's folder moved");
        Assert.False(Directory.Exists(Path.Combine(Courses, "GO CLUB")));
        Assert.Contains("\"CHESS CLUB\"", File.ReadAllText(Path.Combine(Club, "course_config.json")));
    }

    /// <summary>What stood in the way is gone: the same rename from the start, which is what Try Again does, renames.</summary>
    private void AssertTryAgainRenames()
    {
        Rename();
        Assert.False(Directory.Exists(Club));
        Assert.Equal("# Chess Club\n", File.ReadAllText(Path.Combine(Courses, "GO CLUB", "section1", "index.md")));
    }

    private static UndoSeams TheFolderAnswers(int error) => new()
    {
        RenameAnswers = (from, _) => from.EndsWith("CHESS CLUB", StringComparison.OrdinalIgnoreCase) ? error : null,
    };

    // ---- Functions: the words --------------------------------------------------------

    /// <summary>Every case of the contract that is Windows', with its buttons in order.</summary>
    [Fact]
    public void TheContractsCasesAreWhatIsSaid()
    {
        Assert.Equal(new[] { "tryAgainButton", "cancelButton" }, Contract["buttons"]!["windows"]!.AsArray().Select(button => button!.ToString()));
        Assert.Equal("tryAgainButton", Contract["buttons"]!["default"]!.ToString());
        Assert.Equal(Contract["wording"]!["tryAgainButton"]!.ToString(), CourseRenameStopped.TryAgainButton);
        Assert.Equal(Contract["wording"]!["cancelButton"]!.ToString(), CourseRenameStopped.CancelButton);
        Assert.Equal(Contract["wording"]!["inUse"]!["windows"]!.ToString(), CourseRenameStopped.InUse);
        int read = 0;
        foreach (JsonNode? one in Contract["cases"]!.AsArray())
        {
            if (one!["platform"] is { } platform && platform.ToString() != "windows") continue;
            CourseRenameCause cause = one["cause"]!.ToString() switch
            {
                "anotherChange" => CourseRenameCause.AnotherChange,
                "diskFull" => CourseRenameCause.DiskFull,
                "inUse" => CourseRenameCause.InUse,
                "anyOther" => CourseRenameCause.AnyOther,
                var unknown => throw new InvalidOperationException("a cause Windows does not know: " + unknown),
            };
            string course = one["course"]!.ToString();
            var said = new CourseRenameStopped(course, course, cause, listIsBusy: one["listIsBusy"]?.GetValue<bool>() ?? false);
            Assert.Equal(one["title"]!.ToString(), said.Title);
            Assert.Equal(one["under"]!.AsArray().Select(paragraph => paragraph!.ToString()), said.Paragraphs);
            Assert.Equal(string.Join("\n\n", said.Paragraphs), said.Message);
            read++;
        }
        Assert.Equal(5, read);
    }

    // ---- Functions: each cause, from the system ----------------------------------------

    /// <summary>A page open in a program that lets others read it: Windows says only "access denied" of the folder, and the open page is found.</summary>
    [Fact]
    public void AnOpenPageIsInUse()
    {
        using (new FileStream(Page, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            AssertStopped(CourseRenameCause.InUse);
        }
        AssertTryAgainRenames();
    }

    /// <summary>A page held closed to readers stops the folder's listing, before the step is made.</summary>
    [Fact]
    public void APageHeldClosedToReadersIsInUse()
    {
        using (new FileStream(Page, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            AssertStopped(CourseRenameCause.InUse);
        }
        AssertTryAgainRenames();
    }

    /// <summary>Windows' own "in use" of the folder itself needs nothing found.</summary>
    [Theory]
    [InlineData(32)]
    [InlineData(33)]
    public void AFolderWindowsSaysIsInUseIsInUse(int error) => AssertStopped(CourseRenameCause.InUse, TheFolderAnswers(error));

    /// <summary>Access denied with nothing open is want of permission: closing a program would not cure it.</summary>
    [Fact]
    public void AccessDeniedWithNothingOpenIsAnyOther()
    {
        AssertStopped(CourseRenameCause.AnyOther, TheFolderAnswers(5));
        AssertTryAgainRenames();
    }

    /// <summary>A full disk, at the folder and at the Undo list, which is written first.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFullDiskIsSaidWhereverItFilled(bool atTheList)
    {
        AssertStopped(CourseRenameCause.DiskFull, atTheList
            ? new UndoSeams { AsTheBeginIsWritten = () => throw new IOException(WhatWindowsSays, unchecked((int)0x80070070)) }
            : TheFolderAnswers(112));
        AssertTryAgainRenames();
    }

    /// <summary>An Undo list that could not be written for another reason, whatever its words say.</summary>
    [Fact]
    public void AListThatCannotBeWrittenIsAnyOther() =>
        AssertStopped(CourseRenameCause.AnyOther, new UndoSeams { AsTheBeginIsWritten = () => throw new IOException(WhatWindowsSays + ": the disk is full") });

    /// <summary>Told by type and code, never by words that look like a cause.</summary>
    [Fact]
    public void TheCauseIsNeverReadFromTheWords()
    {
        Assert.Equal(CourseRenameCause.AnotherChange, CourseRenameStopped.CauseOf(new UndoStepAnotherChangeException(listIsBusy: false), Club));
        Assert.Equal(CourseRenameCause.AnyOther, CourseRenameStopped.CauseOf(new IOException("There is not enough space on the disk."), Club));
        Assert.Equal(CourseRenameCause.AnyOther, CourseRenameStopped.CauseOf(new IOException("another change to this folder is under way"), Club));
        Assert.Equal(CourseRenameCause.AnyOther, CourseRenameStopped.CauseOf(
            new UndoStepRefusedException(new UndoRefusal(UndoRefusalKind.FileIsInUse, "courses/CHESS CLUB"), "is in use by another program"), Club));
        Assert.Equal(new[] { "Another change to CHESS CLUB is still being made.", RefusedForAnotherChange.WaitAMoment },
                     CourseRenameStopped.For(new UndoStepAnotherChangeException(listIsBusy: false), "CHESS CLUB", Club).Paragraphs);
        Assert.Equal("Another change is still being made.",
                     CourseRenameStopped.For(new UndoStepAnotherChangeException(listIsBusy: true), "CHESS CLUB", Club).Paragraphs[0]);
    }

    /// <summary>The folder is named by its own name, not by the code.</summary>
    [Fact]
    public void TheFolderIsNamedByItsOwnName()
    {
        var refused = new UndoStepRefusedException(new UndoRefusal(UndoRefusalKind.FileIsInUse) { SharingViolation = true }, WhatWindowsSays);
        CourseRenameStopped said = CourseRenameStopped.For(refused, "Chess Club", Club + Path.DirectorySeparatorChar);
        Assert.Equal("Chess Club could not be renamed.", said.Title);
        Assert.StartsWith("“CHESS CLUB”, or something in it,", Assert.Single(said.Paragraphs));
    }

    // ---- Functions: the sidebar --------------------------------------------------------

    private static string Between(string from, string to)
    {
        string pane = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SidebarPane.xaml.cs")).Replace("\r\n", "\n");
        int start = pane.IndexOf(from, StringComparison.Ordinal);
        Assert.True(start >= 0, "not found: " + from);
        int end = pane.IndexOf(to, start, StringComparison.Ordinal);
        Assert.True(end > start, "not found after it: " + to);
        return pane[start..end];
    }

    /// <summary>
    /// Try Again goes round from the start: the unit word and every other
    /// refusal are asked again, the code typed is kept, and it is asked for
    /// only when there is none yet (trap four). A window that shows another
    /// folder by then is left alone.
    /// </summary>
    [Fact]
    public void TryAgainStartsFromTheStartWithTheCodeTyped()
    {
        string rename = Between("public async Task OpenRenameCourseDialog(", "\n    }\n");
        int typed = rename.IndexOf("string? typed = null;", StringComparison.Ordinal);
        int round = rename.IndexOf("while (true)", StringComparison.Ordinal);
        int unitWord = rename.IndexOf("CourseRenameStopped? stopped = CourseRenamer.UnitWordRenameRefusal(folder, course.Code);", StringComparison.Ordinal);
        int others = rename.IndexOf("if (await SaidWhyItCannotBeRenamedNow(course, folder)) return;", StringComparison.Ordinal);
        int asks = rename.IndexOf("typed ??= await AskForTheNewCode(course, folder);", StringComparison.Ordinal);
        int renames = rename.IndexOf("stopped = await RenameTheCourse(course, typed, folder);", StringComparison.Ordinal);
        int says = rename.IndexOf("if (!await AskToTryAgain(stopped.Title, stopped.Message, CourseRenameStopped.CancelButton)) return;", StringComparison.Ordinal);
        int moved = rename.IndexOf("if (TheFolderMovedUnderThisConfirmation(askedIn)) return;", StringComparison.Ordinal);
        Assert.True(typed >= 0 && typed < round && round < unitWord && unitWord < others && others < asks && asks < renames && renames < says && says < moved,
                    "Try Again no longer starts from the start with the code typed:\n" + rename);
        Assert.DoesNotContain("ShowError(", rename);
    }

    /// <summary>Try Again is first and the default, Cancel is Escape's; and what stopped the rename is answered after Obsidian's vaults are open again, never shown before.</summary>
    [Fact]
    public void TheMessageHasTryAgainAndCancelAndComesAfterObsidian()
    {
        string asks = Between("private async Task<bool> AskToTryAgain(", "\n    }\n");
        Assert.Contains("PrimaryButtonText = RestoreWholeCourseWording.TryAgainButton,", asks);
        Assert.Contains("CloseButtonText = closeButton,", asks);
        Assert.Contains("DefaultButton = ContentDialogButton.Primary,", asks);
        Assert.Equal(CourseRenameStopped.TryAgainButton, RestoreWholeCourseWording.TryAgainButton);

        string renames = Between("private async Task<CourseRenameStopped?> RenameTheCourse(", "\n    }\n");
        int obsidian = renames.IndexOf("await RenameCourseObsidianQuestion.AskThenRenameAsync(", StringComparison.Ordinal);
        int stopped = renames.IndexOf("catch (CourseRenameStopped stopped)", StringComparison.Ordinal);
        int any = renames.IndexOf("catch (Exception ex)", StringComparison.Ordinal);
        Assert.True(obsidian >= 0 && obsidian < stopped && stopped < any);
        Assert.Contains("return stopped;", renames[stopped..any]);
        Assert.DoesNotContain("AskToTryAgain", renames);
    }
}
