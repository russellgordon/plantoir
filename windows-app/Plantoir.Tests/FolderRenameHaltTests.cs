using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #899 W8b-20a2 (documentation 12, "What W8 owes from U4b2-7" and "-8"; the
/// mac's <c>FolderRenameRun.haltIfStillPlanning</c>): a Rename folder that is
/// only planning is halted through ONE function, called by the sheet's Cancel
/// and by the Course Settings page going away. In one entry of the activity
/// lock it refuses once the swap has begun, and otherwise ends the claim (the
/// course is given back at once) and cancels the plan's token; the rename
/// returns without waiting for the walk, writes nothing, and drops what the
/// walk delivers later. Cancel is enabled while planning, not once swapping.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class FolderRenameHaltTests : IDisposable
{
    // MARK: - Stored properties

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-rename-halt-");
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    /// <summary>Lets a held walk go; set in Dispose too, so a failed test leaves no thread waiting.</summary>
    private readonly ManualResetEventSlim _letGo = new(false);

    private const string Settings =
        "{\"course_code\":\"ICS3U\",\"num_sections\":2,\"section_numbers\":[1,2],\"per_section_folders\":[\"All Classes\",\"Tasks\"],"
        + "\"shared_folders\":[\"Concepts\"],\"hidden\":[],\"expandable\":[\"Concepts\",\"Tasks\"]}";

    // MARK: - Computed properties

    private string Folder => Path.Combine(_root, "wf");
    private string CourseFolder => Path.Combine(Folder, "courses", "ICS3U");

    // MARK: - Initializer

    public FolderRenameHaltTests()
    {
        CourseActivity.Reset();
        Directory.CreateDirectory(CourseFolder);
        File.WriteAllText(Path.Combine(Folder, Workspace.MarkerLauncher), "");
        File.WriteAllText(Path.Combine(CourseFolder, "course_config.json"), Settings);
        Directory.CreateDirectory(Path.Combine(CourseFolder, "section1", "Tasks"));
        File.WriteAllText(Path.Combine(CourseFolder, "section1", "Tasks", "Quiz 1.md"), "Quiz one.\n");
        Directory.CreateDirectory(Path.Combine(CourseFolder, "section2", "Tasks"));
        File.WriteAllText(Path.Combine(CourseFolder, "section2", "Tasks", "Quiz 2.md"), "Quiz two, see [[Tasks/Quiz 1]].\n");
        Directory.CreateDirectory(Path.Combine(CourseFolder, "Concepts"));
        File.WriteAllText(Path.Combine(CourseFolder, "Concepts", "Intro.md"), "Start with [[Tasks/Quiz 1]].\n");
    }

    // MARK: - Functions

    public void Dispose()
    {
        SpecialFolderRenamer.PlanReadAPage = null;
        _letGo.Set();
        CourseActivity.Reset();
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    /// <summary>The rename as the sheet runs it: on its own thread, through its own list and door, asking the claim's swap question.</summary>
    private Task<RenameOutcome> RenameOnItsOwnThread(CourseActivity.FolderRenameClaim claim, CancellationToken cancellation, Func<bool>? swapBegins = null)
    {
        string listFolder = Path.Combine(_root, "list");
        return SpecialFolderRenamer.OnItsOwnThread(() =>
        {
            var list = new UndoForThisProcess(listFolder, UndoMode.Shadow, null);
            var door = new UndoDoor(list.Journal, list.Mode, list.Maintainers, null, trail: list.Trail);
            return SpecialFolderRenamer.Rename("Tasks", "Assessments", FolderScope.PerSection, CourseFolder, new[] { 1, 2 },
                                               null, false, list, door, swapBegins ?? (() => CourseActivity.RenameSwapBegins(claim)), cancellation);
        });
    }

    private static List<string> TreeOf(string folder)
    {
        var tree = new List<string>();
        foreach (string directory in Directory.EnumerateDirectories(folder, "*", SearchOption.AllDirectories))
            tree.Add("folder " + Path.GetRelativePath(folder, directory));
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            tree.Add("file " + Path.GetRelativePath(folder, file) + " " + Convert.ToBase64String(File.ReadAllBytes(file)));
        tree.Sort(StringComparer.Ordinal);
        return tree;
    }

    private static string Source(params string[] parts) =>
        File.ReadAllText(Path.Combine(new[] { ContractLoader.RepositoryRoot, "windows-app" }.Concat(parts).ToArray()));

    /// <summary>The text of the member that starts with <paramref name="signature"/>, up to its closing brace at four spaces.</summary>
    private static string MemberBody(string source, string signature)
    {
        int start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{signature} is not in the source");
        int end = source.IndexOf("\n    }", start, StringComparison.Ordinal);
        Assert.True(end > start, $"{signature} has no end");
        return source.Substring(start, end - start);
    }

    private static int Count(string text, string part)
    {
        int count = 0;
        int at = text.IndexOf(part, StringComparison.Ordinal);
        while (at >= 0)
        {
            count++;
            at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal);
        }
        return count;
    }

    // (a) A halt while the plan is held.

    [Fact]
    public async Task AHaltWhileThePlanIsHeldGivesTheCourseBackAtOnceAndTheRenameReturnsWithoutWaitingForTheWalk()
    {
        var before = TreeOf(Folder);
        using var reached = new ManualResetEventSlim(false);
        var letGo = _letGo;
        SpecialFolderRenamer.PlanReadAPage = page =>
        {
            reached.Set();
            letGo.Wait();
        };
        var run = new FolderRenameRun();
        Task<RenameOutcome>? walk = null;
        Task<RenameOutcome?> rename = run.Start(Folder, "ICS3U", (claim, cancellation) =>
        {
            walk = RenameOnItsOwnThread(claim, cancellation);
            return walk;
        });
        Assert.True(reached.Wait(Patience), "the plan never read a page");

        Assert.True(run.HaltIfStillPlanning(), "a rename still planning was not halted");

        // The course is given back at once, the walk still held.
        Assert.Null(CourseActivity.FolderRenameRefusal(Folder, "ICS3U"));
        Assert.False(CourseActivity.CourseIsRenamingAFolder(Folder, "ICS3U"), "the halted rename still holds the course");
        RenameOutcome? outcome = await rename.WaitAsync(Patience);
        Assert.Null(outcome);
        Assert.True(run.WasHalted);
        Assert.False(walk!.IsCompleted, "the rename waited for the walk");
        Assert.Equal(before, TreeOf(Folder));

        // The walk let go afterwards writes nothing, and the rename's answer stands.
        letGo.Set();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => walk.WaitAsync(Patience));
        Assert.Equal(before, TreeOf(Folder));
        Assert.False(File.Exists(SpecialFolderRenamer.RenameRecordPath(CourseFolder)), "a halted rename left a rename record");
        Assert.Null(await rename);
    }

    // (b) A halt once the swap has begun.

    [Fact]
    public async Task AHaltOnceTheSwapHasBegunIsRefusedAndTheRenameFinishesWhole()
    {
        var run = new FolderRenameRun();
        bool? haltedDuringTheSwap = null;
        bool? cancelEnabledDuringTheSwap = null;
        RenameOutcome? outcome = await run.Start(Folder, "ICS3U", (claim, cancellation) =>
            RenameOnItsOwnThread(claim, cancellation, () =>
            {
                bool began = CourseActivity.RenameSwapBegins(claim);
                cancelEnabledDuringTheSwap = run.CancelIsEnabled;
                haltedDuringTheSwap = run.HaltIfStillPlanning();
                return began;
            })).WaitAsync(Patience);

        Assert.False(haltedDuringTheSwap, "a rename whose swap had begun was halted");
        Assert.False(cancelEnabledDuringTheSwap, "Cancel stayed enabled once the swap began");
        Assert.NotNull(outcome);
        Assert.Equal(2, outcome!.FoldersMoved);
        Assert.False(run.WasHalted);
        Assert.True(Directory.Exists(Path.Combine(CourseFolder, "section1", "Assessments")));
        Assert.True(run.CancelIsEnabled, "Cancel is not enabled again once the rename has ended");
        Assert.True(run.HaltIfStillPlanning(), "a halt after the rename ended is refused");
    }

    // (c) Cancel's rule.

    [Fact]
    public async Task CancelIsEnabledBeforeAndWhileThePlanRunsAndNotOnceTheSwapBegins()
    {
        var run = new FolderRenameRun();
        Assert.True(run.CancelIsEnabled, "Cancel is disabled before Rename is pressed");
        using var reached = new ManualResetEventSlim(false);
        var letGo = _letGo;
        SpecialFolderRenamer.PlanReadAPage = page =>
        {
            reached.Set();
            letGo.Wait();
        };
        bool? cancelEnabledDuringTheSwap = null;
        Task<RenameOutcome?> rename = run.Start(Folder, "ICS3U", (claim, cancellation) =>
            RenameOnItsOwnThread(claim, cancellation, () =>
            {
                bool began = CourseActivity.RenameSwapBegins(claim);
                cancelEnabledDuringTheSwap = run.CancelIsEnabled;
                return began;
            }));
        Assert.True(reached.Wait(Patience), "the plan never read a page");
        Assert.True(run.CancelIsEnabled, "Cancel is disabled while the rename only plans");
        SpecialFolderRenamer.PlanReadAPage = null;
        letGo.Set();
        Assert.NotNull(await rename.WaitAsync(Patience));
        Assert.False(cancelEnabledDuringTheSwap, "Cancel stayed enabled once the swap began");
    }

    // (d) The registry.

    [Fact]
    public async Task TheRegistryHoldsARunWhileItRunsAndForgetsItHoweverItEnds()
    {
        using var reached = new ManualResetEventSlim(false);
        var letGo = _letGo;
        SpecialFolderRenamer.PlanReadAPage = page =>
        {
            reached.Set();
            letGo.Wait();
        };
        var halted = new FolderRenameRun();
        Task<RenameOutcome?> rename = halted.Start(Folder, "ICS3U", (claim, cancellation) => RenameOnItsOwnThread(claim, cancellation));
        Assert.True(reached.Wait(Patience), "the plan never read a page");
        Assert.Contains(halted, FolderRenameRun.RunsUnderWay());
        Assert.True(halted.HaltIfStillPlanning());
        await rename.WaitAsync(Patience);
        Assert.DoesNotContain(halted, FolderRenameRun.RunsUnderWay());
        SpecialFolderRenamer.PlanReadAPage = null;
        letGo.Set();

        // Ended whole.
        var whole = new FolderRenameRun();
        Assert.NotNull(await whole.Start(Folder, "ICS3U", (claim, cancellation) => RenameOnItsOwnThread(claim, cancellation)).WaitAsync(Patience));
        Assert.DoesNotContain(whole, FolderRenameRun.RunsUnderWay());

        // Ended by an exception.
        var failed = new FolderRenameRun();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            failed.Start(Folder, "ICS3U", (claim, cancellation) => throw new InvalidOperationException("planning bug")));
        Assert.DoesNotContain(failed, FolderRenameRun.RunsUnderWay());

        // Refused at the start: the course already claimed.
        using var other = CourseActivity.BeginFolderRename(Folder, "ICS3U");
        var refused = new FolderRenameRun();
        await Assert.ThrowsAsync<SpecialFolderRenamer.RenameException>(() =>
            refused.Start(Folder, "ICS3U", (claim, cancellation) => RenameOnItsOwnThread(claim, cancellation)));
        Assert.DoesNotContain(refused, FolderRenameRun.RunsUnderWay());
        Assert.Empty(FolderRenameRun.RunsUnderWay());
    }

    // (e) Together: the halt's decision and the swap's moment, each in one lock entry.

    [Fact]
    public void TheHaltDecidesInOneEntryOfTheActivityLock()
    {
        string body = MemberBody(Source("Plantoir.Core", "Models", "CourseActivity.cs"),
                                 "internal static bool EndFolderRenameIfStillPlanning(");
        Assert.Equal(1, Count(body, "lock (_gate)"));
        int locked = body.IndexOf("lock (_gate)", StringComparison.Ordinal);
        int lockEnds = body.IndexOf("\n        }", locked, StringComparison.Ordinal);
        Assert.True(lockEnds > locked, "the halt's lock has no block");
        string inside = body.Substring(locked, lockEnds - locked);
        Assert.Contains("IsSwapping", inside);
        Assert.Contains("_folderRenames.Remove(claim)", inside);
        Assert.Contains("halting.Cancel()", inside);

        string halt = MemberBody(Source("Plantoir.Core", "Models", "FolderRenameRun.cs"), "public bool HaltIfStillPlanning(");
        Assert.Contains("CourseActivity.EndFolderRenameIfStillPlanning(", halt);
    }

    // (f) Who halts: the sheet's Cancel and the page going away, nothing else.

    [Fact]
    public void TheSheetsCancelAndThePageGoingAwayEachCallTheOneHalt()
    {
        string view = Source("Plantoir", "Views", "CourseSettingsView.xaml.cs");
        // The third is the window's close (20b1): HaltTheRenameStillPlanningAsTheWindowCloses.
        Assert.Equal(3, Count(view, ".HaltIfStillPlanning()"));

        int unloaded = view.IndexOf("Unloaded += (_, _) =>", StringComparison.Ordinal);
        Assert.True(unloaded >= 0, "Course Settings has no Unloaded handler");
        string unloadedBody = view.Substring(unloaded, view.IndexOf("\n        };", unloaded, StringComparison.Ordinal) - unloaded);
        int guard = unloadedBody.IndexOf("if (!IsLoaded)", StringComparison.Ordinal);
        int halt = unloadedBody.IndexOf(".HaltIfStillPlanning()", StringComparison.Ordinal);
        Assert.True(guard >= 0 && halt > guard, "the page's Unloaded does not halt a rename still planning when the page has gone");
        int otherwise = unloadedBody.IndexOf("else", StringComparison.Ordinal);
        Assert.True(otherwise < 0 || halt < otherwise, "the page's Unloaded halts on a late Unloaded while still loaded");

        string sheet = MemberBody(view, "private async Task OpenRenameFolderDialog(");
        int closing = sheet.IndexOf("dialog.Closing += (_, args) =>", StringComparison.Ordinal);
        Assert.True(closing >= 0, "the sheet has no Closing handler for its Cancel");
        string closingBody = sheet.Substring(closing, sheet.IndexOf("\n        };", closing, StringComparison.Ordinal) - closing);
        Assert.Contains("ContentDialogResult.None", closingBody);
        Assert.Contains(".HaltIfStillPlanning()", closingBody);
        Assert.Contains("args.Cancel = true", closingBody);

        // The page's halt is not left to the window's close (20b1's) nor to LetGo.
        Assert.DoesNotContain("HaltIfStillPlanning", MemberBody(view, "internal void LetGo()"));
    }
}
