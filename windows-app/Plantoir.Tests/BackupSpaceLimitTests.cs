using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.SharedMedia;

namespace Plantoir.Tests;

/// <summary>#1063, the mac's <c>BackupSpaceLimitTests</c> and <c>BackupSpaceHoldsTests</c>: the limit on what one working folder's backups use (<c>backups.spaceLimit</c>).</summary>
[Collection(SharedActivityState.Name)]
public sealed class BackupSpaceLimitTests : IDisposable
{
    // ---- Stored properties

    private readonly BackupSpaceFixture _fixture = new();

    // ---- Computed properties

    private static JsonNode Rule => BackupSpaceFixture.Contract["spaceLimit"]!;

    private static string First => BackupSpaceFixture.Assistants(1);
    private static string Second => BackupSpaceFixture.Assistants(2);
    private static string Third => BackupSpaceFixture.Assistants(3);

    // ---- Functions

    public void Dispose() => _fixture.Dispose();

    // ---- The rule, from the contract

    /// <summary>Every removeCases row. MUST FAIL with the newest, the teacher's own, or an unreadable list made removable.</summary>
    [Fact]
    public void EveryRemoveCase()
    {
        foreach (JsonNode? row in Rule["removeCases"]!.AsArray())
        {
            string name = (string)row!["name"]!;
            var entries = new List<BackupSpace.Entry>();
            var held = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonNode? backup in row["backups"]!.AsArray())
            {
                string file = (string)backup!["name"]!;
                BackupItem item = BackupItem.From(_fixture.PathOf(file), file.Split('_')[0])!;
                var pictures = new Dictionary<string, long>();
                if (backup["pictures"] is JsonObject listed)
                    foreach ((string checksum, JsonNode? size) in listed) pictures[checksum] = (long)size!;
                entries.Add(new BackupSpace.Entry(item, (long)backup["bytes"]!, pictures, (bool?)backup["listUnreadable"] ?? false));
                if ((bool?)backup["held"] == true || file == (string?)row["justMade"]) held.Add(BackupHolds.Comparable(item.FilePath));
            }
            BackupSpaceLimit limit = BackupSpaceLimit.Reading((string)row["limit"]!);

            BackupSpace.Decision decision = BackupSpace.Decide(entries, limit, held, BackupSpaceFixture.Now);

            Assert.True(Strings(row["expectRemoved"]).SequenceEqual(decision.ToRemove.Select(each => Path.GetFileName(each.Item.FilePath))), name);
            Assert.True((bool)row["fits"]! == decision.Fits, name + ": fits");
            // What ALL the case's backups use, before any goes, as the mac's test reads it.
            Assert.True((long)row["expectInUse"]! == BackupSpace.InUse(entries), $"{name}: in use {BackupSpace.InUse(entries)}");
            if (row["expectTeachersOwn"] is { } own) Assert.Equal((long)own, BackupSpace.InUseByTheTeachersOwn(entries));
            Assert.True((row["expectTeachersOwn"] is not null) == BackupSpace.TheTeachersOwnPassTheLimit(entries, limit), name + ": the pane's line");
        }
    }

    [Fact]
    public void EveryDueCase()
    {
        foreach (JsonNode? row in Rule["alert"]!["dueCases"]!.AsArray())
        {
            var entries = new List<BackupSpace.Entry>();
            if ((long)row!["teachersOwn"]! is > 0 and long own) entries.Add(Entry("ICS3U_backup_2026-08-01_090000.zip", own));
            if ((long)row["plantoirs"]! is > 0 and long plantoirs) entries.Add(Entry(First, plantoirs));
            Assert.True((bool)row["expectDue"]! == BackupSpace.IsAlertDue(entries, BackupSpaceLimit.Reading((string)row["limit"]!)), (string)row["name"]!);
        }
    }

    [Fact]
    public void TheChoicesAndEveryWordAreTheContracts()
    {
        JsonArray choices = Rule["choices"]!.AsArray();
        Assert.Equal(choices.Count, BackupSpaceLimit.All.Count);
        for (int index = 0; index < choices.Count; index++)
        {
            Assert.Equal((string)choices[index]!["stored"]!, BackupSpaceLimit.All[index].Stored);
            Assert.Equal((string)choices[index]!["title"]!, BackupSpaceLimit.All[index].Title);
            Assert.Equal((long?)choices[index]!["bytes"], BackupSpaceLimit.All[index].Bytes);
        }
        Assert.Equal((string)Rule["default"]!, new AppSettings().BackupSpaceLimit);
        Assert.Equal((string)Rule["default"]!, BackupSpaceLimit.Reading("something else").Stored);
        foreach (JsonNode? row in Rule["sizeWords"]!["cases"]!.AsArray())
            Assert.Equal((string)row![1]!, BackupSpaceWording.Size((long)row[0]!));

        JsonNode alert = Rule["alert"]!, pane = Rule["pane"]!;
        Assert.Equal((string)alert["title"]!, BackupSpaceWording.AlertTitle);
        string message = ((string)alert["message"]!).Replace("{used}", "640 MB").Replace("{limit}", "1 GB").Replace("the Trash", "the Recycle Bin");
        Assert.Equal(message + "\n\n" + (string)alert["second"]!, BackupSpaceWording.AlertMessage(640_000_000, BackupSpaceLimit.OneGigabyte));
        Assert.Equal(Strings(alert["buttons"]), new[] { BackupSpaceWording.NotNowButton, BackupSpaceWording.OpenSettingsButton });
        Assert.Equal((string)pane["title"]!, BackupSpaceWording.PaneTitle);
        Assert.Equal(((string)pane["uses"]!).Replace("{used}", "640 MB"), BackupSpaceWording.Uses(640_000_000));
        Assert.Equal(((string)pane["over"]!).Replace("{teachers}", "1.1 GB"), BackupSpaceWording.OverTheLimit(1_100_000_000));
        Assert.Equal((string)pane["showAllBackups"]!["title"]!, BackupSpaceWording.ShowAllBackupsButton);
    }

    /// <summary>The trail's lines are the contract's, saying Recycle Bin, and never a size.</summary>
    [Fact]
    public void TheTrailLinesAreTheContracts()
    {
        JsonArray events = ContractLoader.LoadJson("shared-rules.json")["activityTrail"]!["mustRecord"]!.AsArray();
        string Line(string name) => (string)events.Single(each => (string?)each!["event"] == name)!["line"]!;
        string[] forms = Line("backups moved to the Trash for space").Replace("Trash", "Recycle Bin").Split(" | ");

        Assert.Equal(forms[0].Replace("{n}", "2").Replace("{names}", $"{First}, {Second}"),
                     BackupSpaceKeeper.TrailLine(new() { Moved = [_fixture.PathOf(First), _fixture.PathOf(Second)] }));
        Assert.Equal(forms[1], BackupSpaceKeeper.TrailLine(new() { HasNoRecycleBin = true }));
        Assert.Equal(forms[2], BackupSpaceKeeper.TrailLine(new() { CouldNotTell = true }));
        Assert.Equal(forms[3].Replace("{n}", "2"), BackupSpaceKeeper.TrailLine(new() { CouldNotMove = 2 }));
        Assert.Null(BackupSpaceKeeper.TrailLine(new() { InUse = 5_000, PrunedByTheFives = 3 }));
        Assert.Equal(Line("backup space limit chosen in Settings"), BackupSpaceWording.LimitChosenTrail);
    }

    // ---- A pass

    [Fact]
    public void APassMovesTheOldestToTheRecycleBinAndTheRestFit()
    {
        ThreeOfFourHundred();
        BackupSpaceKeeper.Outcome outcome = _fixture.Pass(Third);
        Assert.Equal(new[] { First }, _fixture.Bin.Took);
        Assert.Equal(800, outcome.InUse);
    }

    /// <summary>Ruling 181. MUST FAIL with the told flag not asked for.</summary>
    [Fact]
    public void NothingGoesBeforeTheAlertIsAnswered()
    {
        ThreeOfFourHundred();
        _fixture.Told = false;
        BackupSpaceKeeper.News? heard = null;
        void Hear(BackupSpaceKeeper.News news) { if (news.CoursesDirectory == _fixture.Courses) heard = news; }
        BackupSpaceKeeper.Ended += Hear;
        try { _fixture.Pass(Third); }
        finally { BackupSpaceKeeper.Ended -= Hear; }
        Assert.Empty(_fixture.Bin.Took);
        Assert.True(heard is { AlertIsDue: true, InUse: 1_200 });
    }

    /// <summary>Taken when the backup is saved: an answer given while its pass waits removes nothing yet.</summary>
    [Fact]
    public void AnAnswerGivenAfterTheBackupWasSavedWaitsForTheNext()
    {
        ThreeOfFourHundred();
        _fixture.Told = false;
        _fixture.Watch.OnceMeasured = () => _fixture.Told = true;
        _fixture.Pass(Third);
        Assert.Empty(_fixture.Bin.Took);
    }

    [Fact]
    public void ABackUpTheTeacherPressedRemovesNothing()
    {
        ThreeOfFourHundred();
        _fixture.Pass(Third, new BackupOccasion.TeacherPressedBackUp());
        Assert.Empty(_fixture.Bin.Took);
        _fixture.Pass(Third, new BackupOccasion.BeforeAnAction());
        Assert.Equal(new[] { First }, _fixture.Bin.Took);
    }

    /// <summary>Each hold, taken once the pass has measured, is still seen: the oldest stays and the next goes. MUST FAIL with who holds a backup asked before the measuring.</summary>
    [Theory]
    [InlineData("conversation")]
    [InlineData("outsideSession")]
    [InlineData("beingRead")]
    public void AHoldTakenWhileThePassMeasuredIsSeen(string by)
    {
        ThreeOfFourHundred();
        IDisposable? hold = null;
        _fixture.Watch.OnceMeasured = () => hold ??= _fixture.TakeHold(by, First, null);
        _fixture.Pass(Third);
        Assert.Equal(new[] { Second }, _fixture.Bin.Took);
        hold!.Dispose();
    }

    [Fact]
    public void ACourseBeingPutBackKeepsItsBackups()
    {
        ThreeOfFourHundred();
        using (CourseActivity.BeginRestore(_fixture.Folder, BackupSpaceFixture.Code)) _fixture.Pass(Third);
        Assert.Empty(_fixture.Bin.Took);
    }

    /// <summary>The backup just made stays, though it is not the newest. MUST FAIL with a backup free before its own pass is over.</summary>
    [Fact]
    public void TheBackupJustMadeStaysThoughOthersAreNewer()
    {
        ThreeOfFourHundred();
        _fixture.Pass(First);
        Assert.Equal(new[] { Second }, _fixture.Bin.Took);
    }

    /// <summary>A copy a menu's server saved is held before its call has ended, though the app has not been told of it yet. MUST FAIL with a call under way holding nothing.</summary>
    [Fact]
    public async Task ACopySavedByACallStillUnderWayStays()
    {
        const string menus = "ICS3U_backup_2026-09-04_120000_menu-section1.zip";
        string newer = BackupSpaceFixture.Assistants(5).Replace("ICS3U", "MPM2D");
        _fixture.Watch.Now = new DateTime(2026, 9, 4, 11, 59, 59);
        var call = BackupSpaceKeeper.CopiesSavedByAServer.Before(_fixture.Courses);
        _fixture.Watch.Now = BackupSpaceFixture.Now;
        _fixture.Make(menus, 900);
        _fixture.Make(newer, 600);

        _fixture.Pass(newer);
        Assert.Empty(_fixture.Bin.Took);

        call.StartTheirPasses();
        await _fixture.Watch.LastStarted!;
        _fixture.Pass(newer);
        Assert.Equal(new[] { menus }, _fixture.Bin.Took);
    }

    /// <summary>Two passes started together never leave the folder without its newest backup.</summary>
    [Fact]
    public async Task TwoPassesTogetherLeaveBothOfTheBackupsJustMade()
    {
        string other = BackupSpaceFixture.Assistants(2).Replace("ICS3U", "MPM2D");
        _fixture.Make(First, 600);
        _fixture.Make(other, 600);
        Task<BackupSpaceKeeper.Outcome> one = BackupSpaceKeeper.Start(_fixture.PathOf(First), new BackupOccasion.Assistant(1), _fixture.Courses);
        Task<BackupSpaceKeeper.Outcome> two = BackupSpaceKeeper.Start(_fixture.PathOf(other), new BackupOccasion.Assistant(1), _fixture.Courses);
        await Task.WhenAll(one, two);
        Assert.True(_fixture.IsThere(other), "the newest backup of the folder went");
    }

    /// <summary>Nothing is removed when who holds what cannot be told, and it is said only when something would have gone. MUST FAIL with an unreadable record holding nothing.</summary>
    [Fact]
    public void WhenItCannotBeToldNothingGoes()
    {
        ThreeOfFourHundred();
        using IDisposable record = _fixture.TakeHold("cannotTell", null, null);
        Assert.True(_fixture.Pass(Third).CouldNotTell);
        Assert.Empty(_fixture.Bin.Took);
        _fixture.Limit = new BackupSpaceLimit("test", "test", 5_000);
        Assert.False(_fixture.Pass(Third).CouldNotTell);
    }

    [Theory]
    [InlineData("the folder's identifier")]
    [InlineData("an assist lease with no moment")]
    [InlineData("a build lease with no name")]
    public void WhatDoesNotReadHoldsEverything(string what)
    {
        ThreeOfFourHundred();
        switch (what)
        {
            case "the folder's identifier":
                File.WriteAllText(Path.Combine(_fixture.Courses, ".internal", "folder-id"), "not an identifier\n");
                break;
            case "an assist lease with no moment":
                _fixture.ActivityFile($"ICS3U.assist.{BackupSpaceFixture.AnotherProgram}.lease", BackupSpaceFixture.LeaseOfAnotherProgram(""));
                break;
            default:
                _fixture.ActivityFile($"ICS3U.build.{BackupSpaceFixture.AnotherProgram}.lease", $"{BackupSpaceFixture.AnotherProgram}\n");
                break;
        }
        Assert.True(_fixture.Pass(Third).CouldNotTell, what);
        Assert.Empty(_fixture.Bin.Took);
    }

    /// <summary>MUST FAIL with a drive that keeps no Recycle Bin handed to the shell, which deletes for good there.</summary>
    [Fact]
    public void ADriveWithNoRecycleBinLosesNothing()
    {
        ThreeOfFourHundred();
        _fixture.Bin.MostItTakes = null;
        Assert.True(_fixture.Pass(Third).HasNoRecycleBin);
        Assert.Empty(_fixture.Bin.Took);
        _fixture.Bin.MostItTakes = 399;
        Assert.Equal(1, _fixture.Pass(Third).CouldNotMove);
        Assert.Empty(_fixture.Bin.Took);
        Assert.True(_fixture.IsThere(First));
    }

    /// <summary>MUST FAIL with settings that do not read answering the defaults: No Limit would become 1 GB.</summary>
    [Fact]
    public void SettingsThatDoNotReadRemoveNothing()
    {
        string file = Path.Combine(_fixture.Folder, "settings.json");
        Assert.Equal(new StoredBackupSpace(BackupSpaceLimit.OneGigabyte, false), StoredBackupSpace.Read(file));
        new AppSettings { BackupSpaceLimit = "noLimit", BackupSpaceLimitTold = true }.Save(file);
        Assert.Equal(new StoredBackupSpace(BackupSpaceLimit.Reading("noLimit"), true), StoredBackupSpace.Read(file));
        File.WriteAllText(file, "{\"BackupSpaceLimit\": ");
        Assert.Null(StoredBackupSpace.Read(file));

        ThreeOfFourHundred();
        _fixture.Watch.OnceMeasured = () => _fixture.Watch.Stored = () => null;
        _fixture.Pass(Third);
        Assert.Empty(_fixture.Bin.Took);
    }

    /// <summary>A small backup's pictures are held before it leaves, as Delete Backup holds them. MUST FAIL with the hold left out.</summary>
    [Fact]
    public void ARemovedBackupsPicturesAreHeldFirst()
    {
        string course = Path.Combine(_fixture.Folder, "a-course");
        Directory.CreateDirectory(Path.Combine(course, "Media"));
        File.WriteAllBytes(Path.Combine(course, "Media", "one.png"), new byte[600]);
        var store = new SharedMediaStore(_fixture.Courses);
        string small = First.Replace(".zip", "_shared-media.zip");
        store.WriteSmallBackup(course, BackupSpaceFixture.Code, small);
        _fixture.Make(Second, 700);
        _fixture.Make(Third, 200);
        int holdsAsItLeft = 0;
        _fixture.Bin.Taking = _ => holdsAsItLeft = Directory.GetFiles(store.ListsFolder, "undo-space-*").Length;

        _fixture.Pass(Third);

        Assert.Equal(new[] { small }, _fixture.Bin.Took);
        Assert.Equal(1, holdsAsItLeft);
        Assert.Single(Directory.GetFiles(store.ListsFolder, "undo-space-*"));
    }

    // ---- Helpers

    private void ThreeOfFourHundred()
    {
        foreach (string name in new[] { First, Second, Third }) _fixture.Make(name, 400);
    }

    private BackupSpace.Entry Entry(string name, long bytes) =>
        new(BackupItem.From(_fixture.PathOf(name), BackupSpaceFixture.Code)!, bytes, new Dictionary<string, long>());

    private static string[] Strings(JsonNode? array) => array!.AsArray().Select(each => (string)each!).ToArray();
}
