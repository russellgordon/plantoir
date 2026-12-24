using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// <c>shared-rules.json</c> → <c>siteFiles.marker</c> (the Windows half of the
/// mac's #901, carried by #936): the build's <c>PLANTOIR_SITE_FILES:</c> line
/// becomes one trail line when it is worth one, and a build stopped at the
/// follow limit is explained in its own sentence.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class SiteFilesReportTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("plantoir-site-files").FullName;

    private string TrailPath => Path.Combine(_folder, "activity.txt");

    public SiteFilesReportTests() => ActivityTrail.SetCustomLogPathForTesting(TrailPath);

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private static JsonNode Rule => ContractLoader.LoadJson("shared-rules.json")["siteFiles"]!;
    private static List<JsonNode> Cases => Rule["marker"]!["trailCases"]!.AsArray().Select(row => row!).ToList();

    private string[] TrailLines() => File.Exists(TrailPath) ? File.ReadAllLines(TrailPath) : Array.Empty<string>();

    [Fact]
    public void EveryTrailCaseIsWrittenInItsWordsOrNotAtAll()
    {
        Assert.Equal(Rule["marker"]!["prefix"]!.GetValue<string>(), SiteFilesReport.Marker);
        Assert.Contains(Cases, row => !row["written"]!.GetValue<bool>());
        int before = 0;
        foreach (JsonNode row in Cases)
        {
            string name = row["name"]!.GetValue<string>();
            Assert.True(BuildMachineLines.Record(row["line"]!.GetValue<string>()).WasMachineLine, name);
            string[] added = TrailLines().Skip(before).ToArray();
            before += added.Length;
            if (!row["written"]!.GetValue<bool>())
            {
                Assert.True(added.Length == 0, name + ": a build that changed nothing wrote a line");
                continue;
            }
            Assert.True(added.Length == 1, name);
            Assert.EndsWith(" · SCH3U/2 · " + row["sentence"]!.GetValue<string>(), added[0]);
        }
    }

    /// <summary>The event's <c>notZero</c> parts, both at once and in the contract's order; what was taken out is never said as kept.</summary>
    [Fact]
    public void WhatWasKeptIsWhatWasNotTakenOut()
    {
        var both = new SiteFilesReport("SCH3U", 2, LeftOff: 12, PutBack: 0, PutBackFailed: 2, TakenOut: 3, Unreferenced: 4,
                                       FirstTime: false, Changed: false, AssetsEmitter: "plantoir");
        Assert.Equal("the website leaves off 12 files no published page uses (0 put back, 3 taken out, "
                     + "2 could not be put back, 1 kept because the website mentions them)", both.TrailSentence);
        Assert.DoesNotContain("kept because", (both with { Unreferenced = 3 }).TrailSentence);
    }

    /// <summary>
    /// <c>writtenWhen</c>'s last clause alone: the builder's settings had
    /// changed shape, and nothing else happened. The contract's own case for
    /// it also takes files out, so it cannot tell.
    /// </summary>
    [Fact]
    public void QuartzsOwnEmitterIsAlwaysWorthALine()
    {
        var quiet = new SiteFilesReport("SCH3U", 2, LeftOff: 12, PutBack: 0, PutBackFailed: 0, TakenOut: 0, Unreferenced: 0,
                                        FirstTime: false, Changed: false, AssetsEmitter: "plantoir");
        Assert.False(quiet.IsWorthWriting);
        Assert.True((quiet with { AssetsEmitter = SiteFilesReport.QuartzsOwnEmitter }).IsWorthWriting);
    }

    [Theory]
    [InlineData(" not json")]
    [InlineData(" {\"course\":\"SCH3U\",\"section\":2}")]
    [InlineData(" {\"course\":\"SCH3U\",\"section\":2,\"stopped\":\"somethingNewer\"}")]
    public void ALineThatIsNotAReportWritesNothing(string payload)
    {
        Assert.Null(SiteFilesReport.Parse(SiteFilesReport.Marker + payload));
        Assert.True(BuildMachineLines.Record(SiteFilesReport.Marker + payload).WasMachineLine);
        Assert.Empty(TrailLines());
    }

    /// <summary>The build nobody watched: its stop is on the trail under the night it happened.</summary>
    [Fact]
    public void AScheduledDeploysRecordWritesTheStop()
    {
        JsonNode stopped = Cases.Single(row => row["stopped"] is not null);
        string record = Path.Combine(_folder, TaskScheduling.OldHealthRecordName("SCH3U", 2));
        File.WriteAllLines(record, new[] { stopped["line"]!.GetValue<string>() });
        File.SetLastWriteTime(record, new DateTime(2026, 3, 4, 2, 5, 6));

        ScheduledHealthFindings.TakeFrom(_folder, "SCH3U", 2);

        string line = Assert.Single(TrailLines());
        Assert.StartsWith("2026-03-04 02:05", line);
        Assert.EndsWith("SCH3U/2 · " + stopped["sentence"]!.GetValue<string>(), line);
        Assert.Contains(SiteFilesReport.Marker, BuildMachineLines.ScheduledRecordMarkers);
    }

    /// <summary>Both forms of the stop's sentence are lifted whole; the website builder's own error line is not the stop.</summary>
    [Fact]
    public void TheStopAtTheFollowLimitIsExplainedInItsOwnSentence()
    {
        JsonNode words = Rule["words"]!;
        foreach (string key in new[] { "followLimitStopped", "followLimitStoppedPreview" })
        {
            string sentence = words[key]!.GetValue<string>().Replace("{section}", "2").Replace("{limit}", "50,000");
            Assert.Contains(FailureExplainer.FollowLimitStopMarker, sentence);
            Assert.Equal(sentence, FailureExplainer.Explanation("Failed to emit\r\n❌ " + sentence + "\r\nexit status 1\r\n"));
        }
        Assert.DoesNotContain(FailureExplainer.FollowLimitStopMarker, Rule["followed"]!["limitReached"]!.GetValue<string>());
    }
}
