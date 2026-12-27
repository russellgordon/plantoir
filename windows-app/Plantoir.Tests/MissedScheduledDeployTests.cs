using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Plantoir.Core.Assist;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// A deploy missed because the PC was off or nobody was signed in goes out at
/// the next sign-in, or when Plantoir opens, and once only
/// (<c>scheduledDeployCancellation.missedOnWindows</c>, #1179, ruling 257.3).
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class MissedScheduledDeployTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-missed").FullName;
    private readonly FakeScheduler _scheduler;
    private readonly string _trail;
    private readonly List<string> _ran = [];

    public MissedScheduledDeployTests()
    {
        _scheduler = new FakeScheduler(_root);
        _trail = Path.Combine(_root, "activity.txt");
        ActivityTrail.SetCustomLogPathForTesting(_trail);
    }

    public void Dispose()
    {
        _scheduler.Dispose();
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    // ---- Helpers -------------------------------------------------------------------

    private static JsonNode Missed =>
        ContractLoader.LoadJson("shared-rules.json")["scheduledDeployCancellation"]!["missedOnWindows"]!;

    private string Folder(string name = "work")
    {
        string folder = FakeScheduler.WorkingFolderWith(_root, name, "ICS3U",
            """{ "course_code": "ICS3U", "section_numbers": [1], "deploy_target": "netlify" }""");
        string sites = Path.Combine(folder, "courses", "ICS3U", ".netlify_sites");
        Directory.CreateDirectory(sites);
        File.WriteAllText(Path.Combine(sites, "section1.json"), "{}");
        return folder;
    }

    private ScheduledRun.World World(Action? whileDeploying = null, int? installer = null, Func<DateTimeOffset, bool>? wasBeingInstalledAt = null) => new()
    {
        Sleep = _ => { },
        CloudflareAccountID = () => "",
        Installing = () => installer,
        WasBeingInstalledAt = wasBeingInstalledAt ?? (_ => false),
        OutcomeDirectory = Path.Combine(_root, "outcomes"),
        RunWrapper = script =>
        {
            _ran.Add(script);
            whileDeploying?.Invoke();
            return 0;
        },
    };

    // ---- The task ------------------------------------------------------------------

    /// <summary>The start at the set time is kept, and tried again from then on with no end of its own.</summary>
    [Fact]
    public void TheTaskIsTriedAgainFromItsMomentOn()
    {
        string folder = Folder();
        DateTime when = DateTime.Today.AddDays(1).AddHours(6).AddMinutes(30);
        Assert.Null(TaskScheduling.Schedule(folder, "ICS3U", 1, when, [new("netlify", "")]));
        string xml = Assert.Single(_scheduler.CreatedXml);

        Match again = Regex.Match(xml, "<TimeTrigger><Repetition>(.*?)</Repetition><StartBoundary>([^<]+)</StartBoundary>");
        Assert.True(again.Success, xml);
        Assert.Contains($"<Interval>{Missed["tryAgainEvery"]}</Interval>", again.Groups[1].Value);
        Assert.DoesNotContain("<Duration>", again.Groups[1].Value);
        Assert.Equal(when.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture), again.Groups[2].Value);
        Assert.DoesNotContain("<LogonTrigger>", xml);
    }

    /// <summary>After the set time Windows' next run is the next try, which no row shows as the deploy's time.</summary>
    [Fact]
    public void TheNextTryIsNeverShownAsTheTimeItIsSetFor()
    {
        string folder = Folder();
        _scheduler.AddNew(folder, "ICS3U", 1, DateTimeOffset.Now.AddMinutes(-20));
        Assert.NotNull(TaskScheduling.For(folder, "ICS3U", 1));   // it still stands
        Assert.Null(TaskScheduling.NextRun(folder, "ICS3U", 1));

        _scheduler.AddNew(folder, "ICS3U", 1, DateTimeOffset.Now.AddMinutes(20));
        TaskScheduling.ForgetTheList();
        Assert.NotNull(TaskScheduling.NextRun(folder, "ICS3U", 1));
    }

    // ---- Once only -----------------------------------------------------------------

    /// <summary>Windows will not remove the task, and starts it again: nothing more is deployed.</summary>
    [Fact]
    public void ATaskThatCannotBeRemovedDeploysOnce()
    {
        string name = _scheduler.AddNew(Folder(), "ICS3U", 1, DateTimeOffset.Now.AddMinutes(-20), "Netlify");
        _scheduler.DeletingFails = true;

        Assert.Equal(ScheduledRun.Ending.Deployed, ScheduledRun.Execute(TaskScheduling.JobPath(name), World()));
        Assert.Contains(name, _scheduler.Tasks.Keys);
        Assert.Equal(ScheduledRun.Ending.JobUnreadable, ScheduledRun.Execute(TaskScheduling.JobPath(name), World()));

        Assert.Single(_ran);
    }

    /// <summary>A run cut short after it began to deploy is not begun again: the later start removes the task.</summary>
    [Fact]
    public void ARunCutShortWhileItDeployedIsNotRunAgain()
    {
        string name = _scheduler.AddNew(Folder(), "ICS3U", 1, DateTimeOffset.Now.AddMinutes(-20), "Netlify");

        Assert.Throws<OperationCanceledException>(() =>
            ScheduledRun.Execute(TaskScheduling.JobPath(name), World(() => throw new OperationCanceledException())));
        Assert.Contains(name, _scheduler.Tasks.Keys);

        Assert.Equal(ScheduledRun.Ending.NoLongerStands, ScheduledRun.Execute(TaskScheduling.JobPath(name), World()));
        Assert.Single(_ran);
        Assert.DoesNotContain(name, _scheduler.Tasks.Keys);
        Assert.False(File.Exists(TaskScheduling.BegunPath(name)));
    }

    /// <summary>The section set again after such a run is another deploy, and goes out.</summary>
    [Fact]
    public void ADeploySetAgainAfterARunBeganStillGoesOut()
    {
        string folder = Folder();
        string name = TaskScheduling.NameFor("ICS3U", 1, folder);
        Assert.Null(TaskScheduling.Schedule(folder, "ICS3U", 1, DateTime.Now, [new("netlify", "")]));
        TaskScheduling.SayItHasBegun(ScheduledRun.ReadJob(TaskScheduling.JobPath(name))!);

        Assert.Null(TaskScheduling.Schedule(folder, "ICS3U", 1, DateTime.Now, [new("netlify", "")]));
        Assert.Equal(ScheduledRun.Ending.Deployed, ScheduledRun.Execute(TaskScheduling.JobPath(name), World()));
        Assert.Single(_ran);
    }

    // ---- Due while a new version was being installed (#781, ruling 220.10) ----------

    /// <summary>The run that met the installer leaves the deploy; the next opening starts it, and only once.</summary>
    [Fact]
    public void ADeployDueDuringAnInstallGoesOutAtTheNextOpeningOnce()
    {
        string folder = Folder();
        string name = _scheduler.AddNew(folder, "ICS3U", 1, DateTimeOffset.Now.AddMinutes(-3), "Netlify");
        Assert.Equal(ScheduledRun.Ending.LeftForLater, ScheduledRun.Execute(TaskScheduling.JobPath(name), World(installer: 777)));
        Assert.Empty(_ran);

        TaskScheduling.StartWhatWasMissed(DateTimeOffset.Now);
        Assert.Equal(name, Assert.Single(_scheduler.Started));
        // What Windows then runs, the install over.
        Assert.Equal(ScheduledRun.Ending.Deployed, ScheduledRun.Execute(TaskScheduling.JobPath(name), World()));

        TaskScheduling.ForgetTheList();
        TaskScheduling.StartWhatWasMissed(DateTimeOffset.Now);
        Assert.Single(_scheduler.Started);
        Assert.Single(_ran);
        Assert.DoesNotContain(name, _scheduler.Tasks.Keys);
    }

    /// <summary>Too late by the time Plantoir runs it: cancelled as any missed deploy is, and the trail gives an install as the reason only when it was one.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ADeployTooLateAfterAnInstallSaysThatWasWhy(bool wasInstalling)
    {
        string folder = Folder();
        DateTimeOffset when = DateTimeOffset.Now.AddDays(-8);
        string name = _scheduler.AddNew(folder, "ICS3U", 1, when, "Netlify");
        var asked = new List<DateTimeOffset>();

        Assert.Equal(ScheduledRun.Ending.StoodDown, ScheduledRun.Execute(TaskScheduling.JobPath(name),
            World(wasBeingInstalledAt: moment => { asked.Add(moment); return wasInstalling; })));

        Assert.Empty(_ran);
        Assert.Equal(when.UtcDateTime, Assert.Single(asked).UtcDateTime);   // the time it was set for, not now
        Assert.DoesNotContain(name, _scheduler.Tasks.Keys);
        Assert.Equal(ScheduledPublishOutcome.Kind.TooLateToRun,
            ScheduledPublishOutcome.ReadFrom(Path.Combine(_root, "outcomes"), "ICS3U", 1, folder)!.Outcome);
        bool said = File.Exists(_trail) && File.ReadAllText(_trail).Contains(
            "did not run: a new version of Plantoir was being installed at that time, so the site was left as it was");
        Assert.Equal(wasInstalling, said);
    }

    // ---- When Plantoir opens -------------------------------------------------------

    [Fact]
    public void WhatStartsWhenPlantoirOpensIsTheContracts()
    {
        JsonArray cases = Missed["whenPlantoirOpens"]!["cases"]!.AsArray();
        Assert.Equal(4, cases.Count);
        var now = DateTimeOffset.Now;
        var expected = new List<string>();
        for (int i = 0; i < cases.Count; i++)
        {
            JsonNode c = cases[i]!;
            // Each in a working folder of its own: any folder's deploy is started.
            string name = _scheduler.AddNew(Folder("folder" + i), "ICS3U", 1, now.AddMinutes(-c["minutesPast"]!.GetValue<int>()));
            if (c["hasBegun"]!.GetValue<bool>()) TaskScheduling.SayItHasBegun(ScheduledRun.ReadJob(TaskScheduling.JobPath(name))!);
            if (c["expectStarted"]!.GetValue<bool>()) expected.Add(name);
        }

        TaskScheduling.StartWhatWasMissed(now);

        Assert.Equal(expected, _scheduler.Started);
        Assert.Empty(_ran);   // Windows runs the task; Plantoir's window does not
    }

    [Fact]
    public void AStartedDeployLeavesTheContractsLineOnTheTrail()
    {
        DateTime when = DateTime.Today.AddDays(-1).AddHours(6).AddMinutes(30);
        _scheduler.AddNew(Folder(), "ICS3U", 1, new DateTimeOffset(when));

        TaskScheduling.StartWhatWasMissed(DateTimeOffset.Now);

        JsonNode entry = ContractLoader.LoadJson("shared-rules.json")["activityTrail"]!["mustRecord"]!.AsArray()
            .Single(e => e!["event"]!.ToString() == ActivityTrail.KeyFor(ActivityTrail.Event.MissedScheduledDeployStarted))!;
        string line = entry["line"]!.ToString().Replace("{course}", "ICS3U").Replace("{section}", "1")
            .Replace("{when}", when.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
        Assert.Contains(line, File.ReadAllText(_trail));
    }

    /// <summary>A task with no job of its own (one set by a much older Plantoir) is left as it is, and nothing is said.</summary>
    [Fact]
    public void ATaskWithNoJobIsLeftAlone()
    {
        _scheduler.AddOld(Folder(), "ICS3U", 1);
        TaskScheduling.StartWhatWasMissed(DateTimeOffset.Now);
        Assert.Empty(_scheduler.Started);
        Assert.False(File.Exists(_trail) && File.ReadAllText(_trail).Contains("asked Windows to start"));
    }

    /// <summary>Read as source, since this suite cannot open the app: once as Plantoir opens, off the window's thread.</summary>
    [Fact]
    public void PlantoirStartsThemAsItOpens()
    {
        string app = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "App.xaml.cs"));
        Assert.Matches(@"Task\.Run\(\(\) =>\s*\{\s*try \{ Plantoir\.Core\.Assist\.TaskScheduling\.StartWhatWasMissed\(DateTimeOffset\.Now\); \}", app);
    }
}
