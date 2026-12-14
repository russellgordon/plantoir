using Plantoir.Core.Assist;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #899 Win-25 (Windows' half of U4d-6y's externals): a scheduled publish is
/// an <c>external</c> value Windows can read, remove and set again, family
/// <c>scheduledDeploy:&lt;task name&gt;</c>, value
/// <c>{"xml": base64, "job": base64}</c> (contract
/// <c>undoJournal.opKinds.external</c>: "Windows defines its own value for its
/// own job"). Through the fake scheduler; the real one only in step 0
/// (<c>windows-app/notes/899-wu4d-6s-a-scheduled-publish-as-an-external-value.md</c>).
/// </summary>
[Collection(SharedActivityState.Name)]
public class UndoScheduledDeployPlaceTests : IDisposable
{
    private static readonly IReadOnlyList<Plantoir.Core.Models.CourseConfiguration.DeployDestination> Netlify =
        [new("netlify", "")];

    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-w25").FullName;
    private readonly FakeScheduler _scheduler;
    private readonly string _folder;

    public UndoScheduledDeployPlaceTests()
    {
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_root, "activity.txt"));
        _scheduler = new FakeScheduler(_root);
        TaskScheduling.ForgetTheList();
        _folder = Path.Combine(_root, "Working");
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), "# marker");
    }

    public void Dispose()
    {
        _scheduler.Dispose();
        TaskScheduling.ForgetTheList();
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); } catch { }
        GC.SuppressFinalize(this);
    }

    private string ScheduleOne(DateTime when)
    {
        Assert.Null(TaskScheduling.Schedule(_folder, "ICS3U", 1, when, Netlify));
        return TaskScheduling.NameFor("ICS3U", 1, _folder);
    }

    private static string Target(string taskName) => "scheduledDeploy:" + taskName;

    private static byte[] Member(UndoJson? value, string name)
    {
        var members = Assert.IsType<UndoJson.Members>(value);
        var text = Assert.IsType<UndoJson.Text>(members.Items[name]);
        return Convert.FromBase64String(text.Value);
    }

    [Fact]
    public void ASetTaskIsReadAsItsDefinitionAndItsJobFile()
    {
        string name = ScheduleOne(DateTime.Now.AddDays(2));
        var reading = new UndoScheduledDeployPlaces().Read(Target(name));

        Assert.False(reading.NotSet);
        Assert.False(reading.CannotTell);
        // The XML as a file holds it: UTF-16 with its byte-order mark, the text Task Scheduler gives.
        byte[] xml = Member(reading.Value, "xml");
        Assert.Equal(System.Text.Encoding.Unicode.GetPreamble().Concat(System.Text.Encoding.Unicode.GetBytes(_scheduler.Definitions[name])).ToArray(), xml);
        Assert.Equal(File.ReadAllBytes(TaskScheduling.JobPath(name)), Member(reading.Value, "job"));
        // Reading changes nothing.
        Assert.Single(_scheduler.Created);
        Assert.Empty(_scheduler.Deleted);
    }

    [Fact]
    public void ATaskWithNoJobFileLeavesJobOut()
    {
        string name = ScheduleOne(DateTime.Now.AddDays(2));
        File.Delete(TaskScheduling.JobPath(name));
        var reading = new UndoScheduledDeployPlaces().Read(Target(name));
        var members = Assert.IsType<UndoJson.Members>(reading.Value);
        Assert.False(members.Items.ContainsKey("job"));
    }

    [Fact]
    public void AnAbsentTaskIsNotSet()
    {
        var reading = new UndoScheduledDeployPlaces().Read(Target("Plantoir deploy ICS3U section 9 0000abcd"));
        Assert.True(reading.NotSet);
        Assert.False(reading.CannotTell);
    }

    [Fact]
    public void AnotherFamilyIsCannotTell()
    {
        Assert.True(new UndoScheduledDeployPlaces().Read("preference:defaultHost").CannotTell);
    }

    [Fact]
    public void RemovedThenSetBackGivesTheSameValueByteForByte()
    {
        string name = ScheduleOne(DateTime.Now.AddDays(2));
        var place = new UndoScheduledDeployPlaces();
        UndoJson value = place.Read(Target(name)).Value!;
        byte[] jobBefore = File.ReadAllBytes(TaskScheduling.JobPath(name));

        Assert.True(place.Write(Target(name), null));
        Assert.True(place.Read(Target(name)).NotSet);
        Assert.False(File.Exists(TaskScheduling.JobPath(name)));
        Assert.Equal(new[] { "/Delete " + name }, LastCallsNaming(name, "/Delete"));

        int createdBefore = _scheduler.CreatedXmlBytes.Count;
        Assert.True(place.Write(Target(name), value));
        Assert.Equal(createdBefore + 1, _scheduler.CreatedXmlBytes.Count);
        // Written back exactly as read: the file handed to Task Scheduler and the job file.
        Assert.Equal(Member(value, "xml"), _scheduler.CreatedXmlBytes[^1]);
        Assert.Equal(jobBefore, File.ReadAllBytes(TaskScheduling.JobPath(name)));
        // The job was in place when the task was registered.
        Assert.Equal(System.Text.Encoding.UTF8.GetString(jobBefore).TrimStart('﻿'), _scheduler.JobAtCreate[^1]!.TrimStart('﻿'));
        Assert.True(place.Read(Target(name)).Matches(value));
    }

    [Fact]
    public void ARefusedRemovalTouchesNothingAndSaysWhy()
    {
        string name = ScheduleOne(DateTime.Now.AddDays(2));
        var place = new UndoScheduledDeployPlaces();
        UndoJson value = place.Read(Target(name)).Value!;
        _scheduler.DeletingFails = true;

        Assert.False(place.Write(Target(name), null));
        Assert.True(File.Exists(TaskScheduling.JobPath(name)));
        Assert.Contains("Access is denied", place.LastRefusal ?? "");
        _scheduler.DeletingFails = false;
        Assert.True(place.Read(Target(name)).Matches(value));
    }

    [Fact]
    public void ARefusedRegistrationLeavesNoJobFile()
    {
        string name = ScheduleOne(DateTime.Now.AddDays(2));
        var place = new UndoScheduledDeployPlaces();
        UndoJson value = place.Read(Target(name)).Value!;
        Assert.True(place.Write(Target(name), null));

        _scheduler.CreatingFails = true;
        Assert.False(place.Write(Target(name), value));
        Assert.False(File.Exists(TaskScheduling.JobPath(name)));
        Assert.Contains("Access is denied", place.LastRefusal ?? "");
        Assert.True(place.Read(Target(name)).NotSet);
    }

    [Fact]
    public void AMomentGoneByIsNeverRegisteredAgain()
    {
        string name = ScheduleOne(DateTime.Now.AddHours(-1));
        var place = new UndoScheduledDeployPlaces();
        UndoJson value = place.Read(Target(name)).Value!;
        Assert.True(UndoScheduledDeployPlaces.MomentHasGoneBy(value, DateTimeOffset.Now));
        Assert.True(place.Write(Target(name), null));

        int created = _scheduler.Created.Count;
        Assert.False(place.Write(Target(name), value));
        Assert.Equal(created, _scheduler.Created.Count);
        Assert.False(File.Exists(TaskScheduling.JobPath(name)));
        Assert.True(place.Read(Target(name)).NotSet);
    }

    [Fact]
    public void AMomentStillToComeHasNotGoneBy()
    {
        string name = ScheduleOne(DateTime.Now.AddDays(2));
        UndoJson value = new UndoScheduledDeployPlaces().Read(Target(name)).Value!;
        Assert.False(UndoScheduledDeployPlaces.MomentHasGoneBy(value, DateTimeOffset.Now));
    }

    [Fact]
    public void TheReadIsNeverTheRememberedList()
    {
        string name = ScheduleOne(DateTime.Now.AddDays(2));
        Assert.Contains(TaskScheduling.All(), task => task.Name == name);
        // Gone from Task Scheduler behind the app's back, inside the list's two seconds.
        _scheduler.Tasks.Remove(name);
        _scheduler.Definitions.Remove(name);
        Assert.True(new UndoScheduledDeployPlaces().Read(Target(name)).NotSet);
    }

    [Fact]
    public async Task AWorkerThreadGetsTheSameAnswers()
    {
        string name = ScheduleOne(DateTime.Now.AddDays(2));
        var place = new UndoScheduledDeployPlaces();
        UndoJson value = place.Read(Target(name)).Value!;

        UndoExternalReading there = await Task.Run(() => place.Read(Target(name)));
        Assert.True(there.Matches(value));
        Assert.True(await Task.Run(() => place.Write(Target(name), null)));
        Assert.True(await Task.Run(() => place.Read(Target(name)).NotSet));
        Assert.True(await Task.Run(() => place.Write(Target(name), value)));
        Assert.True(place.Read(Target(name)).Matches(value));
    }

    [Fact]
    public void TheAppsPlacesAnswerBothFamilies()
    {
        string name = ScheduleOne(DateTime.Now.AddDays(2));
        string settings = Path.Combine(_root, "settings.json");
        var places = new UndoAppExternalPlaces(new UndoAppSettingsPlaces(settings, () => null), new UndoScheduledDeployPlaces());
        Assert.False(places.Read(Target(name)).NotSet);
        Assert.NotNull(places.Read(Target(name)).Value);
        Assert.True(places.Read("unknownFamily:x").CannotTell);
    }

    private List<string> LastCallsNaming(string name, string verb)
    {
        var calls = new List<string>();
        foreach (string call in _scheduler.Calls)
        {
            if (call == verb + " " + name) calls.Add(call);
        }
        return calls;
    }
}
