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
        // A definition is held only when the program it names is there (review M1-r).
        string runner = Path.Combine(_root, "Program", "Plantoir.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(runner)!);
        File.WriteAllText(runner, "");
        TaskScheduling.RunnerExecutableForTests = runner;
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

    // ---- Review fixes (2026-12-13-pm-review-win-25) -------------------------------

    [Fact]
    public void AnAccentedPathIsDecodedInTheCodePageSchtasksWrites()
    {
        // The bytes schtasks wrote to the app's pipe in VM A (OEM code page 437),
        // for C:\Users\Public\H(e acute)l(e grave)ne C(o circumflex)t(e acute)\runner.exe.
        byte[] measured =
        [
            0x43, 0x3A, 0x5C, 0x55, 0x73, 0x65, 0x72, 0x73, 0x5C, 0x50, 0x75, 0x62, 0x6C, 0x69, 0x63, 0x5C,
            0x48, 0x82, 0x6C, 0x8A, 0x6E, 0x65, 0x20, 0x43, 0x93, 0x74, 0x82,
            0x5C, 0x72, 0x75, 0x6E, 0x6E, 0x65, 0x72, 0x2E, 0x65, 0x78, 0x65,
        ];
        Assert.Equal("C:\\Users\\Public\\H\u00e9l\u00e8ne C\u00f4t\u00e9\\runner.exe",
            TaskScheduling.DefinitionEncoding(437).GetString(measured));
        // A code page that is UTF-8 is read as UTF-8.
        Assert.Equal("H\u00e9l\u00e8ne", TaskScheduling.DefinitionEncoding(65001).GetString(System.Text.Encoding.UTF8.GetBytes("H\u00e9l\u00e8ne")));
    }

    [Fact]
    public void ADefinitionHoldingAReplacementCharacterIsCannotTell()
    {
        string name = ScheduleOne(DateTime.Now.AddDays(2));
        _scheduler.Definitions[name] = _scheduler.Definitions[name].Replace("<Command>", "<Command>\ufffd", StringComparison.Ordinal);
        Assert.True(new UndoScheduledDeployPlaces().Read(Target(name)).CannotTell);
    }

    [Fact]
    public void AnAccentedProgramThatIsNotThereIsCannotTell()
    {
        // schtasks writes a letter outside its code page as a near letter, so the
        // path read is not the one registered and names no file.
        TaskScheduling.RunnerExecutableForTests = Path.Combine(_root, "L\u00f3dz Zo\u00eb", "Plantoir.exe");
        string name = ScheduleOne(DateTime.Now.AddDays(2));
        Assert.True(new UndoScheduledDeployPlaces().Read(Target(name)).CannotTell);
    }

    [Fact]
    public void AnAccentedProgramThatIsThereIsRead()
    {
        string folder = Path.Combine(_root, "H\u00e9l\u00e8ne C\u00f4t\u00e9");
        Directory.CreateDirectory(folder);
        string runner = Path.Combine(folder, "Plantoir.exe");
        File.WriteAllText(runner, "");
        TaskScheduling.RunnerExecutableForTests = runner;
        string name = ScheduleOne(DateTime.Now.AddDays(2));
        var reading = new UndoScheduledDeployPlaces().Read(Target(name));
        Assert.False(reading.CannotTell);
        Assert.False(reading.NotSet);
    }

    [Fact]
    public void AnAsciiProgramThatIsNotThereIsCannotTell()
    {
        // A name all outside the code page comes back as near ASCII letters
        // (Lukasz for the Polish name), or as ? for other scripts.
        TaskScheduling.RunnerExecutableForTests = Path.Combine(_root, "Lukasz", "Plantoir.exe");
        string name = ScheduleOne(DateTime.Now.AddDays(2));
        Assert.True(new UndoScheduledDeployPlaces().Read(Target(name)).CannotTell);
    }

    [Fact]
    public void AnAsciiProgramThatIsThereIsRead()
    {
        string name = ScheduleOne(DateTime.Now.AddDays(2));
        var reading = new UndoScheduledDeployPlaces().Read(Target(name));
        Assert.False(reading.CannotTell);
        Assert.False(reading.NotSet);
    }

    [Fact]
    public void OnlyPlantoirsOwnTasksAreReadRemovedOrSet()
    {
        string name = ScheduleOne(DateTime.Now.AddDays(2));
        var place = new UndoScheduledDeployPlaces();
        UndoJson value = place.Read(Target(name)).Value!;
        string other = "Backup every night";
        _scheduler.Tasks[other] = "10/1/2026 6:30:00 AM";

        Assert.True(place.Read(Target(other)).CannotTell);
        Assert.False(place.Write(Target(other), null));
        Assert.True(_scheduler.Tasks.ContainsKey(other));
        int created = _scheduler.Created.Count;
        Assert.False(place.Write(Target(other), value));
        Assert.Equal(created, _scheduler.Created.Count);
        Assert.Empty(LastCallsNaming(other, "/Delete"));
    }

    // ---- #899 Win-30: the definition is read through Task Scheduler's COM interface ----

    /// <summary>
    /// Registers a REAL task (Windows only, in a VM) whose program sits in a
    /// folder named <paramref name="folderName"/>, reads it through the place,
    /// and removes it: the held definition names the program with every letter.
    /// </summary>
    private void ARealTaskIsReadWithEveryLetter(string folderName)
    {
        if (!OperatingSystem.IsWindows()) return;
        string program = Path.Combine(_root, "Users", folderName, "AppData", "Local", "Programs", "Plantoir", "Plantoir.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(program)!);
        File.WriteAllText(program, "");
        string name = TaskScheduling.NamePrefix + "W30TEST " + Guid.NewGuid().ToString("N")[..8];
        string registered = TaskScheduling.TaskXml(program, name, DateTime.Now.AddDays(2));
        byte[] file = System.Text.Encoding.Unicode.GetPreamble().Concat(System.Text.Encoding.Unicode.GetBytes(registered)).ToArray();
        var fake = TaskScheduling.SchtasksForTests;
        var guard = TaskScheduling.RealSchtasksGuardForTests;
        TaskScheduling.SchtasksForTests = null;
        TaskScheduling.RealSchtasksGuardForTests = null;
        try
        {
            Assert.Null(TaskScheduling.RegisterExactly(name, file));
            var reading = new UndoScheduledDeployPlaces().Read(Target(name));
            Assert.False(reading.CannotTell, "a task whose program holds letters outside the code page was cannot tell");
            string held = System.Text.Encoding.Unicode.GetString(Member(reading.Value, "xml")).TrimStart('\uFEFF');
            Assert.Contains("<Command>" + program + "</Command>", held);
        }
        finally
        {
            TaskScheduling.RemoveByName(name);
            TaskScheduling.SchtasksForTests = fake;
            TaskScheduling.RealSchtasksGuardForTests = guard;
            TaskScheduling.ForgetTheList();
        }
    }

    /// <summary>(1) A barred L and a z with an acute, which schtasks' pipe writes as L and z.</summary>
    [Fact]
    public void AProgramWhoseFolderHoldsPolishLettersIsReadWithThem() =>
        ARealTaskIsReadWithEveryLetter("\u0141ukasz Wo\u017aniak");

    /// <summary>(2) A Chinese name, which schtasks' pipe writes as question marks.</summary>
    [Fact]
    public void AProgramWhoseFolderHoldsChineseLettersIsReadWithThem() =>
        ARealTaskIsReadWithEveryLetter("\u738b\u82b3");

    /// <summary>
    /// (5) An ASCII task (rule 4, step 0 item 3): the value is COM's text as the
    /// file that registers it, every line ending CR LF (schtasks' pipe gave CR
    /// CR LF), the same at a second read, and registered again from it the
    /// task reads back byte for byte.
    /// </summary>
    [Fact]
    public void AnAsciiTaskIsHeldAsComGivesItAndSetsBackByteForByte()
    {
        if (!OperatingSystem.IsWindows()) return;
        string program = Path.Combine(_root, "Users", "Ordinary", "Plantoir.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(program)!);
        File.WriteAllText(program, "");
        string name = TaskScheduling.NamePrefix + "W30TEST " + Guid.NewGuid().ToString("N")[..8];
        string registered = TaskScheduling.TaskXml(program, name, DateTime.Now.AddDays(2));
        byte[] file = System.Text.Encoding.Unicode.GetPreamble().Concat(System.Text.Encoding.Unicode.GetBytes(registered)).ToArray();
        var fake = TaskScheduling.SchtasksForTests;
        var guard = TaskScheduling.RealSchtasksGuardForTests;
        TaskScheduling.SchtasksForTests = null;
        TaskScheduling.RealSchtasksGuardForTests = null;
        try
        {
            Assert.Null(TaskScheduling.RegisterExactly(name, file));
            var place = new UndoScheduledDeployPlaces();
            UndoJson value = place.Read(Target(name)).Value!;
            byte[] held = Member(value, "xml");
            Assert.Equal(System.Text.Encoding.Unicode.GetPreamble(), held.Take(2).ToArray());
            string text = System.Text.Encoding.Unicode.GetString(held, 2, held.Length - 2);
            Assert.DoesNotContain("\r\r\n", text);
            Assert.Contains("\r\n", text);
            Assert.Equal(held, Member(place.Read(Target(name)).Value, "xml"));

            Assert.True(place.Write(Target(name), null), place.LastRefusal);
            Assert.True(place.Write(Target(name), value), place.LastRefusal);
            Assert.Equal(held, Member(place.Read(Target(name)).Value, "xml"));
        }
        finally
        {
            TaskScheduling.RemoveByName(name);
            TaskScheduling.SchtasksForTests = fake;
            TaskScheduling.RealSchtasksGuardForTests = guard;
            TaskScheduling.ForgetTheList();
        }
    }

    /// <summary>(3) Task Scheduler's COM interface not there: the schtasks route and its guard answer as before.</summary>
    [Fact]
    public void WithNoComTheSchtasksRouteAndItsGuardAnswer()
    {
        TaskScheduling.ComDefinitionForTests = _ => null;
        try
        {
            string there = ScheduleOne(DateTime.Now.AddDays(2));
            var read = new UndoScheduledDeployPlaces().Read(Target(there));
            Assert.False(read.CannotTell);
            byte[] expected = System.Text.Encoding.Unicode.GetPreamble().Concat(System.Text.Encoding.Unicode.GetBytes(_scheduler.Definitions[there])).ToArray();
            Assert.Equal(expected, Member(read.Value, "xml"));

            TaskScheduling.RunnerExecutableForTests = Path.Combine(_root, "Lukasz", "Plantoir.exe");
            string gone = ScheduleOne(DateTime.Now.AddDays(3));
            Assert.True(new UndoScheduledDeployPlaces().Read(Target(gone)).CannotTell);
        }
        finally
        {
            TaskScheduling.ComDefinitionForTests = null;
        }
    }

    /// <summary>(4) A task that is not Plantoir's own is never asked of COM; one of Plantoir's own is, and its text is held as COM gives it.</summary>
    [Fact]
    public void OnlyPlantoirsOwnTasksAreAskedOfCom()
    {
        var asked = new List<string>();
        string name = ScheduleOne(DateTime.Now.AddDays(2));
        string fromCom = "<Task><Actions><Exec><Command>" + Path.Combine(_root, "Not there", "Plantoir.exe") + "</Command></Exec></Actions></Task>";
        TaskScheduling.ComDefinitionForTests = taskName =>
        {
            asked.Add(taskName);
            return fromCom;
        };
        try
        {
            TaskScheduling.DefinitionOf("Backup every night");
            Assert.True(new UndoScheduledDeployPlaces().Read(Target("Backup every night")).CannotTell);
            Assert.Empty(asked);

            var reading = new UndoScheduledDeployPlaces().Read(Target(name));
            Assert.Equal(new[] { name }, asked);
            byte[] expected = System.Text.Encoding.Unicode.GetPreamble().Concat(System.Text.Encoding.Unicode.GetBytes(fromCom)).ToArray();
            Assert.Equal(expected, Member(reading.Value, "xml"));
        }
        finally
        {
            TaskScheduling.ComDefinitionForTests = null;
        }
    }

    /// <summary>
    /// (6) A step recorded while COM answered (CR LF line ends), then read at
    /// Undo when only schtasks answers (its pipe gives CR CR LF): the two
    /// routes read the same value, so the check Undo makes passes and Undo
    /// takes the task out, never refused as changed since.
    /// </summary>
    [Fact]
    public void RecordedThroughComReadThroughSchtasksIsTheSameValue()
    {
        string name = ScheduleOne(DateTime.Now.AddDays(2));
        string crLf = _scheduler.Definitions[name].Replace("\r\n", "\n").Replace("\n", "\r\n");
        _scheduler.Definitions[name] = crLf.Replace("\r\n", "\r\r\n");
        TaskScheduling.ComDefinitionForTests = _ => crLf;
        UndoJson recorded;
        try
        {
            recorded = new UndoScheduledDeployPlaces().Read(Target(name)).Value!;
        }
        finally
        {
            TaskScheduling.ComDefinitionForTests = null;
        }
        TaskScheduling.ComDefinitionForTests = _ => null;
        try
        {
            var place = new UndoScheduledDeployPlaces();
            var atUndo = place.Read(Target(name));
            Assert.False(atUndo.CannotTell);
            Assert.True(atUndo.Matches(recorded), "the schtasks route read the task COM recorded as changed since");
            Assert.True(place.Write(Target(name), null), place.LastRefusal);
            Assert.True(place.Read(Target(name)).NotSet);
        }
        finally
        {
            TaskScheduling.ComDefinitionForTests = null;
        }
    }

    [Fact]
    public void StandardErrorIsNotPartOfTheDefinition()
    {
        string name = ScheduleOne(DateTime.Now.AddDays(2));
        var inner = TaskScheduling.SchtasksForTests!;
        TaskScheduling.SchtasksApartForTests = arguments =>
        {
            var (code, output) = inner(arguments);
            bool definition = arguments.Contains("/Query") && arguments.Contains("/XML");
            return (code, output, definition ? "WARNING: a note on standard error." : "");
        };
        try
        {
            var reading = new UndoScheduledDeployPlaces().Read(Target(name));
            byte[] expected = System.Text.Encoding.Unicode.GetPreamble().Concat(System.Text.Encoding.Unicode.GetBytes(_scheduler.Definitions[name])).ToArray();
            Assert.Equal(expected, Member(reading.Value, "xml"));
        }
        finally
        {
            TaskScheduling.SchtasksApartForTests = null;
        }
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
