using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// #901, Windows #1157 (the mac's <c>SiteFilesReportTests</c>): the build's
/// report of which course files its site leaves off, read onto the activity
/// trail, and the plain words for a build stopped at the follow limit. Every
/// value from <c>shared-rules.json</c> → <c>siteFiles</c> and the event's
/// <c>mustRecord</c> entry; <c>scripts/test_site_files.py</c> checks the
/// Python prints exactly each case's line.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class SiteFilesReportTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-site-files-");

    // ---- Computed properties -------------------------------------------------------

    private string TrailFile => Path.Combine(_root, "activity.txt");
    private static JsonNode SiteFiles => ContractLoader.LoadJson("shared-rules.json")["siteFiles"]!;
    private static JsonArray TrailCases => SiteFiles["marker"]!["trailCases"]!.AsArray();

    private static JsonNode Entry =>
        ContractLoader.LoadJson("shared-rules.json")["activityTrail"]!["mustRecord"]!.AsArray()
            .Single(entry => entry!["event"]!.ToString() == ActivityTrail.KeyFor(ActivityTrail.Event.SiteLeavesOffFilesNoPublishedPageUses))!;

    // ---- Initializer ---------------------------------------------------------------

    public SiteFilesReportTests() => ActivityTrail.SetCustomLogPathForTesting(TrailFile);

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private string[] TrailLines() => File.Exists(TrailFile) ? File.ReadAllLines(TrailFile) : [];

    private static string LineOf(JsonNode theCase) => theCase["line"]!.GetValue<string>();

    private static string FirstLine(bool written) =>
        LineOf(TrailCases.First(theCase => theCase!["written"]!.GetValue<bool>() == written)!);

    [Fact]
    public void ThePrefixIsTheContracts() =>
        Assert.Equal(SiteFiles["marker"]!["prefix"]!.ToString(), SiteFilesReport.Marker);

    /// <summary>Every trail case: read from the prefix onward, written or not, and the sentence word for word.</summary>
    [Fact]
    public void EveryTrailCaseIsReadAsTheContractSays()
    {
        Assert.True(TrailCases.Count >= 9);
        foreach (JsonNode? theCase in TrailCases)
        {
            string line = LineOf(theCase!);
            SiteFilesReport report = Assert.IsType<SiteFilesReport>(SiteFilesReport.Parse("step 4" + line));
            Assert.True(theCase!["written"]!.GetValue<bool>() == report.IsWorthWriting, line);
            if (theCase["sentence"] is { } sentence) Assert.Equal(sentence.ToString(), report.TrailSentence);
        }
    }

    /// <summary>The contract's lines with the counts filled in, each <c>notZero</c> part only when its count is above zero.</summary>
    [Fact]
    public void TheSentencesAreTheContractsLines()
    {
        string failed = Entry["notZero"]!["putBackFailed"]!.ToString().Replace("{putBackFailed}", "3");
        string kept = Entry["notZero"]!["kept"]!.ToString().Replace("{kept}", "2");
        string Filled(string key, string parts) => Entry[key]!.ToString()
            .Replace("{course}/{section} · ", "").Replace("{leftOff}", "7").Replace("{putBack}", "1")
            .Replace("{takenOut}", "2").Replace("{notZero}", parts);
        var plain = new SiteFilesReport { LeftOff = 7, PutBack = 1, TakenOut = 2, Changed = true };

        Assert.Equal(Filled("line", ""), plain.TrailSentence);
        // Four no page names, two of them taken out: two kept.
        Assert.Equal(Filled("line", failed + kept), (plain with { PutBackFailed = 3, Unreferenced = 4 }).TrailSentence);
        Assert.Equal(Filled("lineWhenSortedAfterTheBuild", kept),
                     (plain with { Unreferenced = 4, AssetsEmitter = SiteFilesReport.QuartzsOwnEmitter }).TrailSentence);
        // Every one taken out: nothing is kept, so nothing is said about it.
        Assert.Equal(Filled("line", ""), (plain with { Unreferenced = 2 }).TrailSentence);
    }

    [Fact]
    public void ABuildStoppedAtTheFollowLimitIsWrittenInTheContractsLine()
    {
        string line = LineOf(TrailCases.Single(theCase => theCase!["stopped"]?.GetValue<bool>() == true)!);
        SiteFilesReport report = SiteFilesReport.Parse(line)!;

        Assert.True(report.StoppedAtTheFollowLimit);
        Assert.True(BuildMachineLines.Record(line).WasMachineLine);

        string said = Entry["lineWhenStopped"]!.ToString()
            .Replace("{course}", report.Course).Replace("{section}", report.Section.ToString()).Replace("{limit}", report.FollowLimit.ToString());
        Assert.EndsWith(" · " + said, Assert.Single(TrailLines()));
    }

    /// <summary>A build that changed nothing, and a line with no count, leave nothing; both are still machinery.</summary>
    [Fact]
    public void AReportNotWorthWritingLeavesNothing()
    {
        const string noCount = SiteFilesReport.Marker + " {\"course\":\"SCH3U\"}";
        Assert.Null(SiteFilesReport.Parse(noCount));
        Assert.Null(SiteFilesReport.Parse(SiteFilesReport.Marker + " {not json"));
        Assert.Null(SiteFilesReport.Parse(SiteFilesReport.Marker + " {\"course\":\"SCH3U\",\"stopped\":\"somethingNewer\"}"));
        Assert.Null(SiteFilesReport.Parse("The website leaves off 12 files"));

        Assert.True(BuildMachineLines.Record(noCount).WasMachineLine);
        Assert.True(BuildMachineLines.Record(FirstLine(written: false)).WasMachineLine);

        Assert.Empty(TrailLines());
    }

    /// <summary><c>writtenWhen</c>'s Quartz clause alone: the contract's own case for it takes files out too, so it cannot tell.</summary>
    [Fact]
    public void QuartzsOwnEmitterIsAlwaysWorthALine()
    {
        var quiet = new SiteFilesReport { LeftOff = 12 };
        Assert.False(quiet.IsWorthWriting);
        Assert.True((quiet with { AssetsEmitter = SiteFilesReport.QuartzsOwnEmitter }).IsWorthWriting);
    }

    /// <summary>A scheduled deploy's record leaves the line in the morning, under its course and section.</summary>
    [Fact]
    public void AScheduledDeploysRecordLeavesTheTrailLine()
    {
        string line = FirstLine(written: true);
        SiteFilesReport report = SiteFilesReport.Parse(line)!;
        Assert.Contains(SiteFilesReport.Marker, BuildMachineLines.ScheduledRecordMarkers);
        string record = Path.Combine(_root, TaskScheduling.OldHealthRecordName(report.Course!, report.Section!.Value));
        File.WriteAllLines(record, new[] { line });
        File.SetLastWriteTime(record, new DateTime(2026, 3, 4, 2, 5, 6));

        Assert.Empty(ScheduledHealthFindings.TakeFrom(_root, report.Course!, report.Section!.Value));

        string written = Assert.Single(TrailLines());
        Assert.StartsWith("2026-03-04 02:05", written);   // the night it happened
        Assert.EndsWith($" · {report.Course}/{report.Section} · {report.TrailSentence}", written);
    }

    /// <summary>Counts and a course code only: the problem report's redactor takes nothing out.</summary>
    [Fact]
    public void TheTrailLinePassesTheRedactorUnchanged()
    {
        foreach (JsonNode? theCase in TrailCases)
        {
            if (theCase!["sentence"] is not { } sentence) continue;
            string line = "2026-11-14 09:00:00 · SCH3U/2 · " + sentence;
            Assert.Equal(line, LogRedactor.Redacting(line));
        }
    }

    /// <summary>
    /// The words the explanation looks for are in both of the contract's
    /// sentences and not in Quartz's own error line, so a reworded sentence
    /// cannot quietly leave the teacher reading the raw output. The sentences
    /// themselves: <c>ContractTests.AppRules_FailureExplanations_MatchesContract</c>.
    /// </summary>
    [Fact]
    public void TheFollowLimitStopsMarkerIsInBothOfTheContractsSentences()
    {
        string limitReached = SiteFiles["followed"]!["limitReached"]!.ToString();
        foreach (string key in new[] { "followLimitStopped", "followLimitStoppedPreview" })
        {
            string sentence = SiteFiles["words"]![key]!.ToString().Replace("{section}", "2").Replace("{limit}", "50,000");
            Assert.Contains(FailureExplainer.FollowLimitStopMarker, sentence);
            Assert.Equal(sentence, FailureExplainer.Explanation("Failed to emit\r\n❌ " + sentence + "\r\nexit status 1\r\n"));
        }
        Assert.DoesNotContain(FailureExplainer.FollowLimitStopMarker, limitReached);
        Assert.Null(FailureExplainer.Explanation("Failed to emit from plugin `PlantoirAssets`: " + limitReached));
    }
}
