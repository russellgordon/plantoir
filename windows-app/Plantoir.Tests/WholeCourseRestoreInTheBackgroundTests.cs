using System.Collections.Concurrent;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// 873-9d1 (Russell's ruling 4, "Yes, copy the Mac"; the mac's
/// <c>WorkspaceModel.restoreBackup</c> 2855, whose only <c>await</c> is the
/// archive at 2905): a whole-course restore makes its archive off the caller's
/// thread, and only the archive; the three asks and the engine run on the
/// caller's context. The sidebar itself starts the whole restore off the
/// window's thread, since materials are counted, unpacked and compared too (#1257). The archive is held open by a gate the test releases
/// (<c>CourseRestorer.WhileArchiving</c>), never by a delay, and the caller is
/// a single-threaded context of the test's own, standing in for the window's.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class WholeCourseRestoreInTheBackgroundTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "ICS3U";

    /// <summary>A deadline for a step that never came (a hang made into a failure), never a wait for behaviour.</summary>
    private static readonly TimeSpan Deadline = TimeSpan.FromMinutes(2);

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"plantoir-restore-background-{Guid.NewGuid():N}");

    // MARK: - Computed properties

    private string Folder => Path.Combine(_root, "wf");
    private string Courses => Workspace.CoursesDirectory(Folder);
    private string CourseFolder => Path.Combine(Courses, Code);
    private string Zip => Path.Combine(_root, "ICS3U backup.zip");
    private string OwnLease => Path.Combine(Courses, ".internal", "activity", $"{Code}.{WorkLease.Building}.{Environment.ProcessId}.lease");

    // MARK: - Initializer

    public WholeCourseRestoreInTheBackgroundTests()
    {
        CourseActivity.Reset();
        ClearHooks();
        WriteCourse(CourseFolder, "LIVE");
        string then = Path.Combine(_root, "then", Code);
        WriteCourse(then, "BACKUP");
        CourseArchiver.ZipFolder(then, Zip);
    }

    public void Dispose()
    {
        ClearHooks();
        CourseActivity.Reset();
        try { CourseRestorer.DeleteTree(_root); } catch { }
    }

    // MARK: - Functions: where each step runs

    /// <summary>The mac's <c>lastZipRanOnTheMainThread</c> (<c>AssistBackupOffTheMainActorTests</c> 113 and 124).</summary>
    [Fact]
    public void TheArchiveIsMadeOffTheCallersThreadWithNoContextOfItsOwn()
    {
        SynchronizationContext? contextOfTheArchive = null;
        int threadOfTheArchive = 0;
        CourseRestorer.WhileArchiving = () =>
        {
            contextOfTheArchive = SynchronizationContext.Current;
            threadOfTheArchive = Environment.CurrentManagedThreadId;
            return Task.CompletedTask;
        };

        using var caller = new OneThreadContext();
        Finish(caller.Start(RestoreAsync));

        Assert.NotEqual(0, threadOfTheArchive);
        Assert.NotEqual(caller.ThreadId, threadOfTheArchive);
        Assert.Null(contextOfTheArchive);
        Assert.Single(Archives());
    }

    [Fact]
    public void TheAsksRunOnTheCallersContextBeforeAndAfterTheArchive()
    {
        int threadBeforeTheFirstAsk = 0, threadBeforeTheSecondAsk = 0;
        SynchronizationContext? contextBeforeTheSecondAsk = null;
        CourseRestorer.WhileRestoringTheWholeCourse = () => threadBeforeTheFirstAsk = Environment.CurrentManagedThreadId;
        CourseRestorer.JustAfterTheArchive = () =>
        {
            threadBeforeTheSecondAsk = Environment.CurrentManagedThreadId;
            contextBeforeTheSecondAsk = SynchronizationContext.Current;
        };

        using var caller = new OneThreadContext();
        Finish(caller.Start(RestoreAsync));

        Assert.Equal(caller.ThreadId, threadBeforeTheFirstAsk);
        // The second ask, the third (BeforeTheSwap) and the engine follow it with nothing awaited between.
        Assert.Equal(caller.ThreadId, threadBeforeTheSecondAsk);
        Assert.Same(caller, contextBeforeTheSecondAsk);
        Assert.Equal("BACKUP front page\n", File.ReadAllText(Path.Combine(CourseFolder, "index.md")));
    }

    // MARK: - Functions: while the archive is held

    /// <summary>
    /// 5c and 5d: the restore's lease and its hold on the course last across the
    /// archive; another program's build taken meanwhile declines; a settle run
    /// meanwhile finds no record of this restore and moves nothing.
    /// </summary>
    [Fact]
    public void WhileTheArchiveIsMadeTheLeaseHoldsAndASettleMovesNothing()
    {
        var held = HoldTheArchive(out var entered, out var gate);
        using var caller = new OneThreadContext();
        var restore = caller.Start(RestoreAsync);
        Assert.True(entered.Task.Wait(Deadline), "the archive was never reached");

        // 5d: the lease is on disk, and the course is held as being restored.
        Assert.True(File.Exists(OwnLease), "the restore's build lease is not held while the archive is made");
        Assert.True(CourseActivity.CourseIsBeingRestored(Folder, Code), "the course is not held as being restored during the archive");
        // Another program's build, taken now, after this restore's claim: this restore's lease stands in its way.
        string ownMoment = File.ReadAllLines(OwnLease)[2];
        int otherPid = Environment.ProcessId + 1;
        var otherClaim = new WorkLease.Claim(DateTime.UtcNow.AddSeconds(1).ToString("O"), otherPid);
        var inTheWay = WorkLease.FirstInTheWay(WorkLease.Asker.ABuild, Code, otherPid, otherClaim,
            new[] { new WorkLease.Other(Code, WorkLease.Building, Environment.ProcessId, ownMoment, Alive: true) });
        Assert.NotNull(inTheWay);
        Assert.Equal(Environment.ProcessId, inTheWay!.Pid);

        // 5c: a Reload's settle now finds no record of this restore (none is written before the engine) and moves nothing.
        var before = CourseFiles();
        Assert.Null(RestoreSettle.UnsettledRecord(Courses, Code, ownStaging: null));
        Assert.Empty(RestoreSettle.Settle(Courses));
        Assert.Equal(before, CourseFiles());

        gate.SetResult();
        Finish(restore);
        Assert.False(File.Exists(OwnLease), "the restore's own lease is still there after it finished");
        Assert.False(CourseActivity.CourseIsBeingRestored(Folder, Code));
        Assert.Equal("BACKUP front page\n", File.ReadAllText(Path.Combine(CourseFolder, "index.md")));
        GC.KeepAlive(held);
    }

    /// <summary>
    /// 873-9d2 (the mac's <c>WorkLeaseRegistry</c>, "ending one keeps it, ending both removes it"): a Preview
    /// pressed during the archive takes the same build lease file in this process and lets it go first; the
    /// restore's lease file stays on disk, with its first body, until the restore ends.
    /// </summary>
    [Fact]
    public void ABuildLeaseTakenAndLetGoDuringTheArchiveLeavesTheRestoresLeaseUntilTheRestoreEnds()
    {
        var held = HoldTheArchive(out var entered, out var gate);
        using var caller = new OneThreadContext();
        var restore = caller.Start(RestoreAsync);
        Assert.True(entered.Task.Wait(Deadline), "the archive was never reached");

        string restoresBody = File.ReadAllText(OwnLease);
        var preview = WorkLease.Take(Folder, Code, WorkLease.Building);
        preview.Dispose();
        Assert.True(File.Exists(OwnLease), "a build lease let go during the archive removed the restore's lease file");
        Assert.Equal(restoresBody, File.ReadAllText(OwnLease));

        gate.SetResult();
        Finish(restore);
        Assert.False(File.Exists(OwnLease), "the restore's own lease is still there after it finished");
        GC.KeepAlive(held);
    }

    /// <summary>
    /// 5b: a Preview or Deploy of the course started while the archive is made
    /// is refused at the second ask as <c>busy</c> (<c>refusalCases</c> by name);
    /// the archive stays, nothing moves, and the lease and the hold are let go.
    /// </summary>
    [Theory]
    [InlineData("preview")]
    [InlineData("deploy")]
    public void APreviewOrDeployStartedDuringTheArchiveIsRefusedAsBusyAndTheArchiveStays(string started)
    {
        var before = CourseFiles();
        HoldTheArchive(out var entered, out var gate);
        using var caller = new OneThreadContext();
        var restore = caller.Start(RestoreAsync);
        Assert.True(entered.Task.Wait(Deadline), "the archive was never reached");

        PreviewLeases.Lease? preview = null;
        IDisposable? deploy = null;
        try
        {
            if (started == "preview") preview = PreviewLeases.Take(Folder, Code, 1);
            else deploy = CourseActivity.BeginPublish(Folder, Code, 1);
            Assert.True(CourseActivity.IsPreviewingOrPublishing(Folder, Code));

            gate.SetResult();
            var refused = Assert.Throws<CourseRestorer.RestoreException>(() => Finish(restore));

            Assert.Equal("busy", CourseRestorer.ContractNameOf(CourseRestorer.WholeCourseRefusal.Busy));
            Assert.Equal(CourseRestorer.RefusalSentence(CourseRestorer.WholeCourseRefusal.Busy, Folder, Code), refused.Message);
            Assert.Single(Archives());
            Assert.Equal(before, CourseFiles());
            Assert.False(File.Exists(OwnLease), "the restore's own lease is still there after it was refused");
            Assert.False(CourseActivity.CourseIsBeingRestored(Folder, Code), "the restore still holds the course after it was refused");
        }
        finally
        {
            if (preview is not null) PreviewLeases.Release(preview);
            deploy?.Dispose();
        }
    }

    // MARK: - Functions: a quit meanwhile

    /// <summary>
    /// #1257: while the course is zipped first, a quit asks about that copy and
    /// does not wait; once it is made, the quit waits for the rest of the
    /// restore, and the restore's end wakes it.
    /// </summary>
    [Fact]
    public async Task AQuitAsksAboutTheCopyAndWaitsForTheRestOfTheRestore()
    {
        HoldTheArchive(out TaskCompletionSource entered, out TaskCompletionSource gate);
        bool heldAfterTheCopy = false;
        bool endedAtOnce = true;
        Task? theQuitsWait = null;
        CourseRestorer.JustAfterTheArchive = () =>
        {
            heldAfterTheCopy = CourseActivity.ARestoreHoldsAQuit(Folder, Code) && CourseActivity.AnyRestoreHoldsAQuit();
            theQuitsWait = CourseActivity.WhenNoRestoreHoldsAQuit();
            endedAtOnce = theQuitsWait.IsCompleted;
        };
        Task<RestoreSwap.Restored> restore = Task.Run(RestoreAsync);
        await entered.Task.WaitAsync(Deadline);
        bool heldWhileZipping = CourseActivity.AnyRestoreHoldsAQuit() || CourseActivity.ARestoreHoldsAQuit(Folder, Code);
        gate.SetResult();
        await restore.WaitAsync(Deadline);

        Assert.False(heldWhileZipping, "the quit waits for a copy it has just asked about");
        Assert.True(heldAfterTheCopy, "a quit would land between the copy and the end of the restore");
        Assert.False(endedAtOnce, "the quit's wait does not wait");
        await theQuitsWait!.WaitAsync(Deadline);
        Assert.False(CourseActivity.AnyRestoreHoldsAQuit());
    }

    // MARK: - Functions: the door, read from its source (the views are not in this project)

    private static string Sidebar() =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SidebarPane.xaml.cs"));

    private static string DoorBody()
    {
        var method = System.Text.RegularExpressions.Regex.Match(Sidebar(),
            @"private async Task RestoreWholeCourse\(BackupItem item\)\s*\{(?<body>.*?)\r?\n    \}\r?\n", System.Text.RegularExpressions.RegexOptions.Singleline);
        Assert.True(method.Success, "SidebarPane.RestoreWholeCourse is not where the scan looks");
        return method.Groups["body"].Value;
    }

    /// <summary>
    /// 5a (the mac's <c>restoreBackup</c> 2859): a press that gets through while
    /// a copy of the course is made returns before anything, saying nothing; then
    /// the course is marked as Back Up Now and the one-section restore mark it,
    /// every window told, and the mark goes in a <c>finally</c>.
    /// </summary>
    [Fact]
    public void TheDoorReturnsAtRestoreWaitsThenMarksTheCopyAndUnmarksItHoweverItEnds()
    {
        string body = DoorBody();
        Assert.Matches(@"^\s*(//[^\n]*\n\s*)*string\? askedIn = Workspace\.WorkspacePath;\s*if \(askedIn is null \|\| RestoreWaits\(item\.CourseCode\)\) return;", body);
        Assert.Matches(@"try\s*\{\s*lock \(_zipping\) _zipping\.Add\(zipKey\);\s*CopyMarkChanged\?\.Invoke\(\);\s*_window\.ApplyMenuEnablement\(\);\s*RestoreAvailabilityChanged\?\.Invoke\(this, EventArgs\.Empty\);\s*restored = await Task\.Run\(\(\) => CourseRestorer\.RestoreWholeCourse\(", body);
        Assert.Matches(@"finally\s*\{\s*lock \(_zipping\) _zipping\.Remove\(zipKey\);\s*CopyMarkChanged\?\.Invoke\(\);\s*_window\.ApplyMenuEnablement\(\);\s*RestoreAvailabilityChanged\?\.Invoke\(this, EventArgs\.Empty\);\s*\}", body);
        Assert.True(body.IndexOf("RestoreWaits(", StringComparison.Ordinal) < body.IndexOf("_zipping.Add(", StringComparison.Ordinal),
            "the door marks the course before it asks whether a copy is already being made");
    }

    /// <summary>Every place that sets or clears the copy mark tells every window, by the one static event.</summary>
    [Fact]
    public void EveryCopyMarkChangeIsAnnounced()
    {
        string sidebar = Sidebar();
        int adds = System.Text.RegularExpressions.Regex.Matches(sidebar, @"_zipping\.Add\(zipKey\);\s*CopyMarkChanged\?\.Invoke\(\);").Count;
        int removes = System.Text.RegularExpressions.Regex.Matches(sidebar, @"_zipping\.Remove\(zipKey\);\s*CopyMarkChanged\?\.Invoke\(\);").Count;
        // Back Up Now, Remove Course (#1257), Restore Section N, the whole course, and Restore from Archive (#1162).
        Assert.Equal(5, adds);
        Assert.Equal(5, removes);
        Assert.Equal(5, System.Text.RegularExpressions.Regex.Matches(sidebar, @"_zipping\.Add\(").Count);
        string window = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "MainWindow.xaml.cs"));
        Assert.Contains("SidebarPane.CopyMarkChanged += ActivityChanged;", window);
        Assert.Contains("SidebarPane.CopyMarkChanged += RestorePaneChanged;", window);
        Assert.Contains("SidebarPane.CopyMarkChanged -= ActivityChanged;", window);
        Assert.Contains("SidebarPane.CopyMarkChanged -= RestorePaneChanged;", window);
    }

    /// <summary>All Backups' Restore… reads <c>RestoreWaits</c> as every other Restore… does (the mac's <c>AllBackupsView</c> 229).</summary>
    [Fact]
    public void AllBackupsRestoreReadsRestoreWaits()
    {
        Assert.Contains("restoreItem.IsEnabled = Chosen() is [var one] && !RestoreWaits(one.CourseCode) && !RenameHolds(SubjectMenuRules.Row.Backup, one.CourseCode) && MaterialsHoldOf(one.CourseCode) == MaterialsHold.None;", Sidebar());
    }

    /// <summary>
    /// 873-9d1f (review 3d's MEDIUM 1): the window is free while the archive is made, so the teacher may open
    /// another dialog meanwhile. Every alert the whole-course door shows (a failure, or a refusal at any of the
    /// three asks, all caught in the one <c>catch</c>; and what was kept) waits for that dialog to close and is
    /// shown once, never dropped, as the one-section restore's does. (#912 W15: the catch's line follows W9's
    /// AlertForARefusedRestore; this test pinned the line W9 replaced and was red since W9.)
    /// </summary>
    [Fact]
    public void EveryAlertTheDoorShowsWaitsForTheSlot()
    {
        string body = DoorBody();
        // The catch's alert is #912 W9's: its title and message come from AlertForARefusedRestore (Russell's own
        // words for a backup that will not unpack, BackupProblemTitle.Restoring over the error's sentence otherwise),
        // and it still waits for the slot.
        Assert.Contains("(string title, string message) = RestoreWholeCourseWording.AlertForARefusedRestore(item.CourseCode, error);", body);
        Assert.Contains("await ShowError(title, message, waitForTheSlot: true);", body);
        var alerts = System.Text.RegularExpressions.Regex.Matches(body, @"ShowError\((?<arguments>[^;]*)\);");
        Assert.Single(alerts);
        // What was kept is said by the one route both restores share (#1163), which waits for the slot too.
        Assert.Contains("await SayWhatARestoreKept(restored, item.CourseCode, askedIn);", body);
        Assert.Contains("kept, waitForTheSlot: true, setAsideFolders: folders);", Sidebar());
        foreach (System.Text.RegularExpressions.Match alert in alerts)
            Assert.EndsWith("waitForTheSlot: true", alert.Groups["arguments"].Value);
    }

    /// <summary>
    /// 873-9d1f (review 3d's LOW 1): the Debug-only test hold keeps one watcher per held archive, so two archives
    /// held at once are each released by the release file, even after a garbage collection while both wait.
    /// </summary>
    [Fact]
    public async Task TwoArchivesHeldAtOnceAreEachReleased()
    {
        Directory.CreateDirectory(_root);
        string releaseFile = Path.Combine(_root, "release-the-archives");
        CourseRestorer.HoldTheArchiveForTestsUntil(releaseFile);
        try
        {
            Task first = CourseRestorer.WhileArchiving!();
            Task second = CourseRestorer.WhileArchiving!();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            await File.WriteAllTextAsync(releaseFile, "go");
            Task both = Task.WhenAll(first, second);
            Assert.Same(both, await Task.WhenAny(both, Task.Delay(Deadline)));
        }
        finally { CourseRestorer.WhileArchiving = null; }
    }

    // MARK: - Functions: helpers

    private static void ClearHooks()
    {
        CourseRestorer.WhileArchiving = null;
        CourseRestorer.WhileRestoringTheWholeCourse = null;
        CourseRestorer.JustAfterTheArchive = null;
    }

    /// <summary>The archive, once written, waits on a gate this test releases; <paramref name="entered"/> says it is waiting.</summary>
    private static object HoldTheArchive(out TaskCompletionSource entered, out TaskCompletionSource gate)
    {
        var enteredHere = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateHere = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CourseRestorer.WhileArchiving = () =>
        {
            enteredHere.TrySetResult();
            return gateHere.Task;
        };
        entered = enteredHere;
        gate = gateHere;
        return gateHere;
    }

    /// <summary>The restore's end, its exception rethrown as itself.</summary>
    private static void Finish(Task restore)
    {
        Assert.True(((IAsyncResult)restore).AsyncWaitHandle.WaitOne(Deadline), "the restore never ended");
        restore.GetAwaiter().GetResult();
    }

    private async Task<RestoreSwap.Restored> RestoreAsync()
    {
        var item = new BackupItem(Code, DateTime.Now, Zip);
        var current = new Course(Code, CourseFolder, CourseConfiguration.Load(Path.Combine(CourseFolder, "course_config.json")));
        return await CourseRestorer.RestoreWholeCourse(item, current, Courses);
    }

    private List<string> Archives()
    {
        string shelf = CourseArchiver.BackupsDirectory(Courses, Code);
        var found = new List<string>();
        if (!Directory.Exists(shelf)) return found;
        foreach (string zip in Directory.GetFiles(shelf, "*.zip"))
            found.Add(zip);
        return found;
    }

    private SortedDictionary<string, string> CourseFiles()
    {
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(CourseFolder, "*", SearchOption.AllDirectories))
            files[Path.GetRelativePath(CourseFolder, file)] = File.ReadAllText(file);
        return files;
    }

    private static void WriteCourse(string folder, string tag)
    {
        Directory.CreateDirectory(Path.Combine(folder, "section1"));
        File.WriteAllText(Path.Combine(folder, "course_config.json"), $"{{\"course_code\": \"{Code}\", \"tag\": \"{tag}\"}}");
        File.WriteAllText(Path.Combine(folder, "index.md"), tag + " front page\n");
        File.WriteAllText(Path.Combine(folder, "section1", "index.md"), tag + " section\n");
    }

    /// <summary>
    /// One thread that runs everything posted to it, in order, as the window's
    /// interface thread does: the restore is started on it, and every
    /// continuation that keeps the caller's context comes back to it.
    /// </summary>
    private sealed class OneThreadContext : SynchronizationContext, IDisposable
    {
        // MARK: - Stored properties

        private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _work = new();
        private readonly Thread _thread;

        // MARK: - Computed properties

        public int ThreadId => _thread.ManagedThreadId;

        // MARK: - Initializer

        public OneThreadContext()
        {
            _thread = new Thread(Pump) { IsBackground = true, Name = "the test's interface thread" };
            _thread.Start();
        }

        // MARK: - Functions

        public override void Post(SendOrPostCallback d, object? state) => _work.Add((d, state));

        public override void Send(SendOrPostCallback d, object? state) => throw new NotSupportedException("the window's thread is never waited on");

        public Task<T> Start<T>(Func<Task<T>> work)
        {
            var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            async Task Run()
            {
                try { done.SetResult(await work()); }
                catch (Exception error) { done.SetException(error); }
            }
            Post(_ => _ = Run(), null);
            return done.Task;
        }

        public void Dispose() => _work.CompleteAdding();

        private void Pump()
        {
            SetSynchronizationContext(this);
            foreach (var (callback, state) in _work.GetConsumingEnumerable())
                callback(state);
        }
    }
}
