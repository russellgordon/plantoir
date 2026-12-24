using System.IO.Compression;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>#1145, the mac's <c>KeepFiveHoldsTests</c>: the five newest rule passes over a backup something still needs (<c>backups.pruneHolds</c>).</summary>
[Collection(SharedActivityState.Name)]
public sealed class KeepFiveHoldsTests : IDisposable
{
    private readonly BackupSpaceFixture _fixture = new();

    private string TrailPath => Path.Combine(_fixture.Folder, "activity.txt");

    public KeepFiveHoldsTests() => ActivityTrail.SetCustomLogPathForTesting(TrailPath);

    public void Dispose()
    {
        _fixture.Dispose();
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
    }

    /// <summary>How often the trail says the older backups were kept (<c>activityTrail</c>, "older backups kept").</summary>
    private int TimesRecorded()
    {
        string line = (string)ContractLoader.LoadJson("shared-rules.json")["activityTrail"]!["mustRecord"]!.AsArray()
            .Single(each => (string?)each!["event"] == "older backups kept")!["line"]!;
        return File.Exists(TrailPath) ? File.ReadAllLines(TrailPath).Count(each => each.EndsWith("· " + line, StringComparison.Ordinal)) : 0;
    }

    public static IEnumerable<object[]> CaseNames() =>
        BackupSpaceFixture.Contract["pruneHolds"]!["cases"]!.AsArray().Select(each => new object[] { (string)each!["name"]! });

    /// <summary>Every case: pruned with the hold in force, then let go of and pruned again. MUST FAIL with any one hold left out of the question.</summary>
    [Theory]
    [MemberData(nameof(CaseNames))]
    public void EveryPruneHoldsCase(string name)
    {
        JsonNode row = BackupSpaceFixture.Contract["pruneHolds"]!["cases"]!.AsArray().Single(each => (string)each!["name"]! == name)!;
        string[] existing = Strings(row["existing"]);
        foreach (string backup in existing) _fixture.Make(backup);

        IDisposable hold = _fixture.TakeHold((string)row["heldBy"]!, (string?)row["heldBackup"], (string?)row["sessionBegan"]);
        Prune();
        var gone = Strings(row["expectDeleted"]).ToList();
        AssertGone(existing, gone, "with the hold in force");
        // Ruling 209.24N: said once however often it is asked, and only when it could not be told.
        Prune();
        Assert.Equal((string?)row["expectRecorded"] == "older backups kept" ? 1 : 0, TimesRecorded());

        hold.Dispose();
        if (row["expectDeletedOnceFree"] is not { } onceFree) return;
        Prune();
        gone.AddRange(Strings(onceFree));
        AssertGone(existing, gone, "once it was free");

        void Prune() => CourseArchiver.PruneBackups((string)row["course"]!, _fixture.Courses, BackupSpaceFixture.Now, _fixture.Journal);
    }

    /// <summary>Ruling 209.24N: nothing is written with nothing past the five, and it is written again once it could be told in between. MUST FAIL with the line written whenever it cannot be told.</summary>
    [Fact]
    public void KeepingEveryOlderBackupIsRecordedOnlyWhenOneWouldHaveGone()
    {
        for (int day = 1; day <= 5; day++) _fixture.Make(BackupSpaceFixture.Assistants(day));
        IDisposable hold = _fixture.TakeHold("cannotTell", null, null);
        Prune();
        Assert.Equal(0, TimesRecorded());

        _fixture.Make(BackupSpaceFixture.Assistants(6));
        Prune();
        Prune();
        Assert.Equal(1, TimesRecorded());

        hold.Dispose();
        Prune();
        Assert.False(_fixture.IsThere(BackupSpaceFixture.Assistants(1)));
        _fixture.Make(BackupSpaceFixture.Assistants(7));
        using (_fixture.TakeHold("cannotTell", null, null)) Prune();
        Assert.Equal(2, TimesRecorded());

        void Prune() => CourseArchiver.PruneBackups(BackupSpaceFixture.Code, _fixture.Courses, BackupSpaceFixture.Now);
    }

    /// <summary>Copies an outside assistant made come back to five when a window opens the folder, in every course. MUST FAIL with the opening's pruning gone.</summary>
    [Fact]
    public async Task OpeningTheFolderBringsEveryCourseBackToFive()
    {
        for (int day = 1; day <= 7; day++)
        {
            _fixture.Make(BackupSpaceFixture.Assistants(day));
            _fixture.Make(BackupSpaceFixture.Assistants(day).Replace("ICS3U", "MPM2D"));
        }
        _fixture.Make("ICS3U_backup_2026-08-01_090000.zip");
        BackupSpaceKeeper.News? heard = null;
        void Hear(BackupSpaceKeeper.News news) { if (news.CoursesDirectory == _fixture.Courses) heard = news; }
        BackupSpaceKeeper.Ended += Hear;
        try
        {
            BackupSpaceKeeper.Outcome outcome = await BackupSpaceKeeper.StartPruningAtOpening(_fixture.Courses);
            Assert.Equal(4, outcome.PrunedByTheFives);
        }
        finally { BackupSpaceKeeper.Ended -= Hear; }
        Assert.Equal(11, _fixture.Names().Length);
        Assert.True(_fixture.IsThere("ICS3U_backup_2026-08-01_090000.zip"));
        Assert.True(heard?.BackupsWent);
    }

    /// <summary>A space pass brings every course back to five, the one alert answered or not. MUST FAIL with the pass's pruning gone.</summary>
    [Fact]
    public void ASpacePassBringsEveryCourseBackToFive()
    {
        _fixture.Told = false;
        for (int day = 1; day <= 7; day++) _fixture.Make(BackupSpaceFixture.Assistants(day).Replace("ICS3U", "MPM2D"));
        string made = Path.GetFileName(_fixture.Make(BackupSpaceFixture.Assistants(9)));

        Assert.Equal(2, _fixture.Pass(made).PrunedByTheFives);
        Assert.Equal(6, _fixture.Names().Length);
        Assert.Empty(_fixture.Bin.Took);
    }

    /// <summary>The copy just saved is kept, whatever later stamps five others carry, and its own record holds nothing by then. MUST FAIL with the pruning run while the course still counts as being copied.</summary>
    [Fact]
    public void ARealSavedCopyPrunesTheOldestAndKeepsItself()
    {
        string folder = Path.Combine(_fixture.Courses, "ICS3U");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "course_config.json"), """{"course_code":"ICS3U"}""");
        for (int day = 1; day <= 6; day++) _fixture.Make(BackupSpaceFixture.Assistants(day));
        _fixture.Watch.Now = null;   // the copy is stamped by the real clock
        _fixture.Limit = BackupSpaceLimit.OneGigabyte;
        Course course = Workspace.DiscoverCourses(_fixture.Folder).Single();

        string made = CourseArchiver.BackUpCourse(course, _fixture.Courses, new BackupOccasion.Assistant(1));
        BackupSpaceKeeper.Outcome outcome = _fixture.Watch.LastStarted!.GetAwaiter().GetResult();

        Assert.Equal(0, outcome.PrunedByTheFives);   // the copy's own pruning did it, not the pass after it
        Assert.True(File.Exists(made));
        Assert.False(_fixture.IsThere(BackupSpaceFixture.Assistants(1)));
        Assert.False(_fixture.IsThere(BackupSpaceFixture.Assistants(2)));
        Assert.True(_fixture.IsThere(BackupSpaceFixture.Assistants(3)));
        Assert.False(BackupHolds.IsHeldHere(made), "the pass ended and still holds the backup");
    }

    /// <summary>
    /// A backup opened for reference is held while it is read, by the import's
    /// own door, and let go of however the reading ends: opened, stopped or
    /// refused. Asked of the hold itself: Windows deletes no file that is open,
    /// so a pruning tried while the zip is open would pass without it. MUST
    /// FAIL with the hold gone from <see cref="ReferenceZipSource.OpenHeld"/>.
    /// </summary>
    [Fact]
    public async Task ABackupOpenedForReferenceIsHeldWhileItIsRead()
    {
        for (int day = 1; day <= 6; day++) _fixture.Make(BackupSpaceFixture.Assistants(day));
        string oldest = _fixture.PathOf(BackupSpaceFixture.Assistants(1));
        File.Delete(oldest);
        using (ZipArchive zip = ZipFile.Open(oldest, ZipArchiveMode.Create))
        using (var settings = new StreamWriter(zip.CreateEntry("ICS3U/course_config.json").Open()))
            settings.Write("""{"course_code":"ICS3U"}""");
        string into = Path.Combine(_fixture.Folder, "opened");
        Directory.CreateDirectory(into);
        bool? held = null;
        long RoomAskedWhileItIsRead(string folder)
        {
            held = BackupHolds.IsHeldHere(oldest);
            return 100_000_000_000;
        }

        ReferenceZipSource.Outcome opened = await ReferenceZipSource.OpenHeld(oldest, _fixture.Courses, into, RoomAskedWhileItIsRead);
        try { Assert.NotNull(opened.CourseFolder); }
        finally { ReferenceZipSource.Remove(opened.OpenedInto); }
        Assert.True(held is true, "the backup was read and nothing held it");
        Assert.False(BackupHolds.IsHeldHere(oldest), "still held once it was opened");

        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.True((await ReferenceZipSource.OpenHeld(oldest, _fixture.Courses, into, RoomAskedWhileItIsRead, stop.Token)).WasStopped);
        Assert.False(BackupHolds.IsHeldHere(oldest), "still held once it was stopped");

        string notAZip = _fixture.PathOf(BackupSpaceFixture.Assistants(2));
        Assert.NotNull((await ReferenceZipSource.OpenHeld(notAZip, _fixture.Courses, into, RoomAskedWhileItIsRead)).Refusal);
        Assert.False(BackupHolds.IsHeldHere(notAZip), "still held once it was refused");

        CourseArchiver.PruneBackups(BackupSpaceFixture.Code, _fixture.Courses, BackupSpaceFixture.Now);
        Assert.False(_fixture.IsThere(BackupSpaceFixture.Assistants(1)));
    }

    /// <summary>From the asking to the deleting nothing else can take hold of a backup. MUST FAIL with the five newest rule run outside the one lock.</summary>
    [Fact]
    public void NothingTakesHoldBetweenTheAskingAndTheDeleting()
    {
        for (int day = 1; day <= 6; day++) _fixture.Make(BackupSpaceFixture.Assistants(day));
        bool? anotherCould = null;
        _fixture.Watch.OnceAskedByTheFives = () =>
        {
            var another = new Thread(() =>
            {
                bool took = Monitor.TryEnter(BackupHolds.Gate);
                if (took) Monitor.Exit(BackupHolds.Gate);
                anotherCould = took;
            });
            another.Start();
            another.Join();
        };

        CourseArchiver.PruneBackups(BackupSpaceFixture.Code, _fixture.Courses, BackupSpaceFixture.Now);

        Assert.True(anotherCould is false, "another thread could take hold of a backup about to be deleted");
        Assert.False(_fixture.IsThere(BackupSpaceFixture.Assistants(1)));
    }

    /// <summary>The process an assistant talks to starts no pass either; the app starts it once the call has ended. MUST FAIL with the after-the-call pass gone.</summary>
    [Fact]
    public async Task ACopyAServerSavedGetsItsPassFromTheApp()
    {
        for (int day = 1; day <= 5; day++) _fixture.Make(BackupSpaceFixture.Assistants(day));
        _fixture.Watch.Now = new DateTime(2026, 9, 6);
        var copies = BackupSpaceKeeper.CopiesSavedByAServer.Before(_fixture.Courses);
        _fixture.Watch.Now = BackupSpaceFixture.Now;
        _fixture.Make(BackupSpaceFixture.Assistants(6));

        Assert.Equal(1, copies.StartTheirPasses());
        await _fixture.Watch.LastStarted!;
        Assert.False(_fixture.IsThere(BackupSpaceFixture.Assistants(1)));
        Assert.Equal(5, _fixture.Names().Length);

        Assert.Equal(0, BackupSpaceKeeper.CopiesSavedByAServer.Before(_fixture.Courses).StartTheirPasses());
    }

    private void AssertGone(string[] existing, List<string> gone, string when)
    {
        foreach (string name in existing)
            Assert.True(_fixture.IsThere(name) != gone.Contains(name), $"{name} should {(gone.Contains(name) ? "" : "not ")}have gone {when}");
    }

    private static string[] Strings(JsonNode? array) => array!.AsArray().Select(each => (string)each!).ToArray();
}
