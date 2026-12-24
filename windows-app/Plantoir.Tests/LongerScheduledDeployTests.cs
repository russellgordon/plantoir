using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// The first scheduled deploy after an update takes longer, and the teacher is
/// told afterwards (#836, ruling 218.5): <c>shared-rules.json</c> →
/// <c>firstScheduledDeployAfterAnUpdate</c>, the same words and time cases the
/// mac's <c>LongerScheduledDeployTests</c> reads. How an update is told from
/// what every pass changes is <see cref="ToolchainFingerprintTests"/>.
/// </summary>
[Collection(SharedActivityState.Name)]
public class LongerScheduledDeployTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-longer").FullName;
    private readonly FakeScheduler _scheduler;
    private string Outcomes => Path.Combine(_root, "outcomes");

    public LongerScheduledDeployTests()
    {
        _scheduler = new FakeScheduler(_root);
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_root, "activity.txt"));
        ToolchainReadiness.Reset();
    }

    public void Dispose()
    {
        ToolchainReadiness.Reset();
        _scheduler.Dispose();
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static JsonNode Rule => ContractLoader.LoadJson("shared-rules.json")["firstScheduledDeployAfterAnUpdate"]!;

    // ---- The words and the time ------------------------------------------------

    /// <summary>Of the contract's words, Windows says one sentence, and every other is named as the mac's alone.</summary>
    [Fact]
    public void WindowsSaysTheSentenceAfterwardsAndNoOther()
    {
        Assert.Contains("windows", Rule["appliesOn"]!.AsArray().Select(platform => platform!.ToString()));
        var macAlone = Rule["onlyOnTheMac"]!.AsArray().Select(name => name!.ToString()).ToHashSet();
        var ours = Rule["wording"]!.AsObject().Where(entry => !macAlone.Contains("wording." + entry.Key)).ToList();

        var word = Assert.Single(ours);
        Assert.Equal("afterwards", word.Key);
        Assert.Equal(word.Value!.ToString(), LongerScheduledDeploy.Afterwards);
    }

    [Fact]
    public void TheTimeIsRoundedDownAndAShortOneIsNotMentioned()
    {
        var cases = Rule["theTime"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 7, $"only {cases.Count} cases");
        foreach (var c in cases)
        {
            double seconds = c!["seconds"]!.GetValue<double>();
            string? expected = c["expect"]?.ToString();
            string? said = LongerScheduledDeploy.TimeWords(seconds);
            Assert.True(expected == said, $"{seconds} s: \"{said}\", not \"{expected}\"");
        }
    }

    // ---- The record --------------------------------------------------------------

    private void Record(ScheduledPublishOutcome.Kind kind) =>
        ScheduledPublishOutcome.Record(Outcomes, "ICS3U", 1, kind, "Netlify|Cloudflare Pages");

    private ScheduledPublishOutcome.Result Read() => ScheduledPublishOutcome.ReadFrom(Outcomes, "ICS3U", 1)!;

    private bool Add(double seconds, DateTime since) =>
        ScheduledPublishOutcome.AddSecondsLonger(Outcomes, "ICS3U", 1, seconds, since);

    private string RecordFile => ScheduledPublishOutcome.RecordPath(Outcomes, "ICS3U", 1, null);

    [Fact]
    public void TheTimeJoinsTheRecordAndTheNoticeAndKeepsTheRecordsMoment()
    {
        Record(ScheduledPublishOutcome.Kind.Succeeded);
        var lastNight = DateTime.Now.AddHours(-9);
        File.SetLastWriteTime(RecordFile, lastNight);
        var before = Read();

        Assert.False(Add(14.9, DateTime.Now), "an earlier run's record is not this run's");
        Assert.True(Add(14.9, lastNight.AddSeconds(-30)));

        var after = Read();
        Assert.Equal(before with { SecondsLonger = 14 }, after);   // the moment, the places and the course among them
        Assert.Equal(ScheduledPublishOutcome.Sentence("ICS3U", 1, before) + " "
                     + Rule["wording"]!["afterwards"]!.ToString().Replace("{time}", "14 seconds"),
                     ScheduledPublishOutcome.NoticeMessage("ICS3U", 1, after));
        // The system notification's words are the sentence alone.
        Assert.Equal(ScheduledPublishOutcome.Sentence("ICS3U", 1, before), ScheduledPublishOutcome.Sentence("ICS3U", 1, after));
    }

    /// <summary>The added line is not another run: its trail line is written once.</summary>
    [Fact]
    public void TheAddedTimeDoesNotMakeTheDeployNewsTwice()
    {
        string trail = Path.Combine(_root, "activity.txt");
        Record(ScheduledPublishOutcome.Kind.Succeeded);
        ScheduledPublishOutcome.NoteFinishedRunsOnTrailIn(Outcomes);
        Assert.True(Add(14, DateTime.Now.AddMinutes(-1)));
        ScheduledPublishOutcome.NoteFinishedRunsOnTrailIn(Outcomes);

        Assert.Single(File.ReadAllLines(trail), line => line.Contains("went out to Netlify and Cloudflare Pages"));
    }

    [Fact]
    public void AShortTimeAFailedRunAndADismissedOneAddNothing()
    {
        var since = DateTime.Now.AddMinutes(-1);
        Record(ScheduledPublishOutcome.Kind.Succeeded);
        Assert.False(Add(9.9, since));
        Assert.Null(Read().SecondsLonger);

        Record(ScheduledPublishOutcome.Kind.DidNotFinish);
        Assert.False(Add(70, since));
        Assert.Null(Read().SecondsLonger);

        ScheduledPublishOutcome.Clear(Outcomes, "ICS3U", 1);
        Assert.False(Add(70, since), "a record dismissed meanwhile does not come back");
        Assert.False(File.Exists(RecordFile));
    }

    [Theory]
    [InlineData("")]
    [InlineData("longer")]
    [InlineData("longer x")]
    [InlineData("longer -14")]
    [InlineData("longer 9")]
    public void ALineThatCannotBeReadOrIsTooShortLeavesTodaysWords(string fifth)
    {
        var result = ScheduledPublishOutcome.Parse(
            string.Join("\r\n", "succeeded", "Netlify", "ICS3U", "1", fifth) + "\r\n", DateTime.Now, "ICS3U", 1)!;

        Assert.Equal(ScheduledPublishOutcome.Sentence("ICS3U", 1, result),
                     ScheduledPublishOutcome.NoticeMessage("ICS3U", 1, result));
    }

    /// <summary>The section's bar takes the notice's words; nothing else in the app does.</summary>
    [Fact]
    public void TheSectionsBarSaysIt()
    {
        string view = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views",
                                                    "SectionDetailView.xaml.cs"));
        Assert.Contains("ScheduledPublishOutcome.NoticeMessage(_course.Code, _sectionNumber, outcome)", view);
    }

    // ---- The run -------------------------------------------------------------------

    /// <summary>
    /// A run whose copy of the tools ended with this result, and whose deploy
    /// went out; answers the notification's words and the section's own.
    /// </summary>
    private (string Notification, string Notice) Run(ToolchainMirror.CopyResult copy)
    {
        string folder = FakeScheduler.WorkingFolderWith(_root, "work", "ICS3U",
            """{ "course_code": "ICS3U", "section_numbers": [1], "deploy_target": "netlify" }""");
        Directory.CreateDirectory(Path.Combine(folder, "courses", "ICS3U", ".netlify_sites"));
        File.WriteAllText(Path.Combine(folder, "courses", "ICS3U", ".netlify_sites", "section1.json"), "{}");
        string bundle = Path.Combine(_root, "bundle");
        Directory.CreateDirectory(bundle);
        File.WriteAllText(Path.Combine(bundle, "Dockerfile"), "FROM new");
        ToolchainReadiness.Copier = (_, _) => copy;
        var now = DateTimeOffset.Now;
        string name = _scheduler.AddNew(folder, "ICS3U", 1, now, "Netlify");
        var toasts = new Toasts();

        var ending = ScheduledRunAnnouncement.RunAndAnnounce(TaskScheduling.JobPath(name), toasts, new ScheduledRun.World
        {
            Now = () => now,
            Sleep = _ => { },
            CloudflareAccountID = () => "",
            Installing = () => null,
            CopyingTheFolder = _ => null,
            BundledToolchainRoot = bundle,
            OutcomeDirectory = Outcomes,
            RunWrapper = _ =>
            {
                ScheduledPublishOutcome.Record(Outcomes, "ICS3U", 1, ScheduledPublishOutcome.Kind.Succeeded, "Netlify", folder);
                return 0;
            },
        });

        Assert.Equal(ScheduledRun.Ending.Deployed, ending);
        var record = ScheduledPublishOutcome.ReadFrom(Outcomes, "ICS3U", 1, folder)!;
        return (Assert.Single(toasts.Sentences), ScheduledPublishOutcome.NoticeMessage("ICS3U", 1, record));
    }

    private sealed class Toasts : ScheduledRunAnnouncement.IPoster
    {
        public List<string> Sentences { get; } = new();
        public ScheduledRunAnnouncement.Permission Permission => ScheduledRunAnnouncement.Permission.Allowed;
        public bool Post(string tag, string launchArgument, string sentence) { Sentences.Add(sentence); return true; }
        public void Withdraw(string tag) { }
    }

    [Fact]
    public void AnUpdatedAndSlowRunSaysSoInTheSectionAndNotInTheNotification()
    {
        var (notification, notice) = Run(new ToolchainMirror.CopyResult(359, 0) { SecondsForAnUpdate = 14.4 });

        Assert.Equal(notification + " It took 14 seconds longer because Plantoir had been updated.", notice);
        Assert.DoesNotContain("longer", notification);
    }

    /// <summary>Under ten seconds, or files changed with no update: today's words in both.</summary>
    [Theory]
    [InlineData(359, 9.9)]
    [InlineData(27, 0)]
    public void ARunNoUpdateMadeMuchLongerSaysTodaysWords(int filesChanged, double secondsForAnUpdate)
    {
        var (notification, notice) = Run(new ToolchainMirror.CopyResult(filesChanged, 0) { SecondsForAnUpdate = secondsForAnUpdate });

        Assert.Equal(notification, notice);
    }
}
