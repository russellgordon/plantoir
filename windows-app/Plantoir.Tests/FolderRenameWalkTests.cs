using System.Diagnostics;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;
using Xunit.Abstractions;

namespace Plantoir.Tests;

/// <summary>
/// #899 W8b-20a1 (documentation 12, "What W8 owes from U4b2-8"; the mac's
/// <c>planHaltingAtCancel</c> and <c>stopIfThePlanIsHalted</c>): every
/// Rename folder runs its plan and its make on a thread of its own, never a
/// thread of the shared pool; the plan walk takes a cancellation token and
/// checks it between folders and before and after each page it reads; a
/// cancelled plan stops at the next check, writing nothing and leaving no
/// rename record, by throwing <see cref="OperationCanceledException"/>.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class FolderRenameWalkTests : IDisposable
{
    // MARK: - Stored properties

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-rename-walk-");
    private readonly ITestOutputHelper _output;

    private const string Settings =
        "{\"course_code\":\"ICS3U\",\"num_sections\":2,\"section_numbers\":[1,2],\"per_section_folders\":[\"All Classes\",\"Tasks\"],"
        + "\"shared_folders\":[\"Concepts\"],\"hidden\":[],\"expandable\":[\"Concepts\",\"Tasks\"]}";

    // MARK: - Computed properties

    private string Folder => Path.Combine(_root, "wf");
    private string CourseFolder => CourseIn(Folder);
    private string ReleaseFile => Path.Combine(_root, "release", "go");

    // MARK: - Initializer

    public FolderRenameWalkTests(ITestOutputHelper output)
    {
        _output = output;
        CourseActivity.Reset();
        Directory.CreateDirectory(Path.GetDirectoryName(ReleaseFile)!);
        MakeCourse(Folder);
    }

    // MARK: - Functions

    public void Dispose()
    {
        SpecialFolderRenamer.PlanReadAPage = null;
        SpecialFolderRenamer.PlanPlannedAFolder = null;
#if DEBUG
        if (!File.Exists(ReleaseFile)) File.WriteAllText(ReleaseFile, "");
        SpecialFolderRenamer.HoldsItsPlanForTestsUntil = null;
#endif
        CourseActivity.Reset();
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static string CourseIn(string workingFolder) => Path.Combine(workingFolder, "courses", "ICS3U");

    /// <summary>A course with Tasks in two sections (two moves) and three pages, two of them linking to Tasks.</summary>
    private static void MakeCourse(string workingFolder)
    {
        string course = CourseIn(workingFolder);
        Directory.CreateDirectory(course);
        File.WriteAllText(Path.Combine(workingFolder, Workspace.MarkerLauncher), "");
        File.WriteAllText(Path.Combine(course, "course_config.json"), Settings);
        Directory.CreateDirectory(Path.Combine(course, "section1", "Tasks"));
        File.WriteAllText(Path.Combine(course, "section1", "Tasks", "Quiz 1.md"), "Quiz one.\n");
        Directory.CreateDirectory(Path.Combine(course, "section2", "Tasks"));
        File.WriteAllText(Path.Combine(course, "section2", "Tasks", "Quiz 2.md"), "Quiz two, see [[Tasks/Quiz 1]].\n");
        Directory.CreateDirectory(Path.Combine(course, "Concepts"));
        File.WriteAllText(Path.Combine(course, "Concepts", "Intro.md"), "Start with [[Tasks/Quiz 1]].\n");
    }

    /// <summary>The rename as the sheet runs it, through its own list and door, with <paramref name="cancellation"/>.</summary>
    private RenameOutcome RenameIn(string workingFolder, string listFolder, CancellationToken cancellation)
    {
        var list = new UndoForThisProcess(listFolder, UndoMode.Shadow, null);
        var door = new UndoDoor(list.Journal, list.Mode, list.Maintainers, null, trail: list.Trail);
        return SpecialFolderRenamer.Rename("Tasks", "Assessments", FolderScope.PerSection, CourseIn(workingFolder), new[] { 1, 2 },
                                           null, false, list, door, null, cancellation);
    }

    /// <summary>Every folder and every file's bytes under <paramref name="folder"/>, by place: the tree byte for byte.</summary>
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

    private static int ThreadsInThisProcess()
    {
        using var process = Process.GetCurrentProcess();
        return process.Threads.Count;
    }

    // (a) The thread.

    [Fact]
    public async Task TheRenamesWorkRunsOnAThreadOfItsOwnNeverThePool()
    {
        bool onThePool = await SpecialFolderRenamer.OnItsOwnThread(() => Thread.CurrentThread.IsThreadPoolThread)
            .WaitAsync(TimeSpan.FromSeconds(30));
        Assert.False(onThePool, "the rename's work ran on a thread of the shared pool");
    }

    [Fact]
    public void CourseSettingsStartsTheRenameThroughTheOneFunctionAndNoTaskRunWrapsIt()
    {
        string body = MemberBody(Source("Plantoir", "Views", "CourseSettingsView.xaml.cs"), "private async Task<string?> RenameFolderAsync(");
        Assert.Contains("SpecialFolderRenamer.OnItsOwnThread(", body);
        Assert.Contains("SpecialFolderRenamer.Rename(", body);
        Assert.DoesNotContain("Task.Run(", body);
    }

    // (b) The token.

    [Fact]
    public void APlanCancelledBeforeTheWalkWritesNothingAndLeavesNoRecord()
    {
        var before = TreeOf(Folder);
        using var halt = new CancellationTokenSource();
        halt.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() => RenameIn(Folder, Path.Combine(_root, "list"), halt.Token));

        Assert.Equal(before, TreeOf(Folder));
        Assert.False(File.Exists(SpecialFolderRenamer.RenameRecordPath(CourseFolder)), "a cancelled plan left a rename record");
    }

    [Fact]
    public void APlanCancelledAfterAPageIsReadStopsThereWritingNothingAndLeavingNoRecord()
    {
        var before = TreeOf(Folder);
        using var halt = new CancellationTokenSource();
        int pagesRead = 0;
        SpecialFolderRenamer.PlanReadAPage = page =>
        {
            pagesRead++;
            halt.Cancel();
        };

        Assert.ThrowsAny<OperationCanceledException>(() => RenameIn(Folder, Path.Combine(_root, "list"), halt.Token));

        Assert.Equal(1, pagesRead);
        Assert.Equal(before, TreeOf(Folder));
        Assert.False(File.Exists(SpecialFolderRenamer.RenameRecordPath(CourseFolder)), "a cancelled plan left a rename record");
    }

    [Fact]
    public void APlanCancelledBetweenTwoFoldersStopsBeforeTheSecondWritingNothingAndLeavingNoRecord()
    {
        var before = TreeOf(Folder);
        using var halt = new CancellationTokenSource();
        int foldersPlanned = 0;
        int pagesRead = 0;
        SpecialFolderRenamer.PlanPlannedAFolder = folder =>
        {
            foldersPlanned++;
            halt.Cancel();
        };
        SpecialFolderRenamer.PlanReadAPage = page => pagesRead++;

        Assert.ThrowsAny<OperationCanceledException>(() => RenameIn(Folder, Path.Combine(_root, "list"), halt.Token));

        Assert.Equal(1, foldersPlanned);
        Assert.Equal(0, pagesRead);
        Assert.Equal(before, TreeOf(Folder));
        Assert.False(File.Exists(SpecialFolderRenamer.RenameRecordPath(CourseFolder)), "a cancelled plan left a rename record");
    }

    // (c) The key rule of the swap in one place (19a2 review 1, LOW 2).

    [Fact]
    public void TheSwapAsksTheRestoreInsideTheOneLockEntryThatMarksIt()
    {
        string body = MemberBody(Source("Plantoir.Core", "Models", "CourseActivity.cs"), "public static bool RenameSwapBegins(");
        int lockAt = body.IndexOf("lock (_gate)", StringComparison.Ordinal);
        Assert.True(lockAt >= 0, "RenameSwapBegins takes no lock");
        Assert.Equal(-1, body.IndexOf("lock (_gate)", lockAt + 1, StringComparison.Ordinal));
        int restoreAt = body.IndexOf("CourseIsBeingRestoredLocked(", StringComparison.Ordinal);
        int markAt = body.IndexOf("MarkSwappingLocked(", StringComparison.Ordinal);
        Assert.True(restoreAt > lockAt, "the restore is not asked inside the lock");
        Assert.True(markAt > restoreAt, "the swap is not marked inside the same lock, after the restore is asked");
        Assert.DoesNotContain("_restores", body);
    }

#if DEBUG
    // (d) The measurement: sixteen held plans, each on its own thread.

    [Fact]
    public async Task SixteenHeldPlansAllStartAndThePoolStaysFree()
    {
        const int plans = 16;
        int held = 0;
        var allHeld = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Held()
        {
            if (Interlocked.Increment(ref held) == plans) allHeld.TrySetResult();
        }
        var onThePool = new bool[plans];
        var renames = new List<Task<RenameOutcome>>();
        for (int index = 0; index < plans; index++) MakeCourse(Path.Combine(_root, "m", "wf" + index));

        SpecialFolderRenamer.HoldsItsPlanForTestsUntil = ReleaseFile;
        SpecialFolderRenamer.PlanIsHeldForTests += Held;
        try
        {
            int threadsBefore = ThreadsInThisProcess();
            for (int index = 0; index < plans; index++)
            {
                int plan = index;
                renames.Add(SpecialFolderRenamer.OnItsOwnThread(() =>
                {
                    onThePool[plan] = Thread.CurrentThread.IsThreadPoolThread;
                    return RenameIn(Path.Combine(_root, "m", "wf" + plan), Path.Combine(_root, "m", "list" + plan), CancellationToken.None);
                }));
            }

            await allHeld.Task.WaitAsync(TimeSpan.FromSeconds(60));
            int unrelated = await Task.Run(() => 6 * 7).WaitAsync(TimeSpan.FromSeconds(30));
            int threadsHeld = ThreadsInThisProcess();

            File.WriteAllText(ReleaseFile, "");
            await Task.WhenAll(renames).WaitAsync(TimeSpan.FromSeconds(120));
            int threadsAfter = ThreadsInThisProcess();

            _output.WriteLine($"MEASURED threads before {threadsBefore}, while {plans} plans held {threadsHeld}, after release {threadsAfter}; processors {Environment.ProcessorCount}");
            Assert.Equal(42, unrelated);
            for (int plan = 0; plan < plans; plan++) Assert.False(onThePool[plan], $"plan {plan} ran on a thread of the shared pool");
            foreach (var rename in renames) Assert.True(rename.Result.Succeeded, "a released plan did not finish its rename");
        }
        finally
        {
            SpecialFolderRenamer.PlanIsHeldForTests -= Held;
        }
    }
#endif
}
