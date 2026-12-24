using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// <c>shared-rules.json</c> → <c>keptDownloads</c> (#936, the mac's #674): the
/// build's <c>PLANTOIR_DOWNLOADED:</c> line becomes one trail line, from a run
/// the app starts and from a scheduled deploy's record alike; a build that
/// stopped without a simulation is explained in the contract's words; and
/// what was downloaded outlives the courses of its working folder.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class KeptDownloadsReportTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("plantoir-kept-downloads").FullName;

    private string TrailPath => Path.Combine(_folder, "activity.txt");

    public KeptDownloadsReportTests() => ActivityTrail.SetCustomLogPathForTesting(TrailPath);

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private static JsonNode Shared => ContractLoader.LoadJson("shared-rules.json");
    private static JsonNode Rule => Shared["keptDownloads"]!;

    private string[] TrailLines() => File.Exists(TrailPath) ? File.ReadAllLines(TrailPath) : Array.Empty<string>();

    // ---- The words --------------------------------------------------------

    [Fact]
    public void TheMarkerAndItsWordsAreTheContracts()
    {
        JsonNode marker = Rule["marker"]!;
        JsonNode words = marker["trailWords"]!;
        Assert.Equal(marker["prefix"]!.GetValue<string>(), KeptDownloadsReport.Marker);
        Assert.Equal(Rule["kinds"]!.AsObject().ToDictionary(kind => kind.Key, kind => (kind.Value!["one"]!.GetValue<string>(), kind.Value["several"]!.GetValue<string>())),
                     KeptDownloadsReport.KindWords.ToDictionary(kind => kind.Key, kind => (kind.Value.One, kind.Value.Several)));
        Assert.Equal((words["unknownKind"]!["one"]!.GetValue<string>(), words["unknownKind"]!["several"]!.GetValue<string>()),
                     KeptDownloadsReport.UnknownKindWords);
        Assert.Equal(words["why"]!.AsObject().ToDictionary(why => why.Key, why => why.Value!.GetValue<string>()),
                     KeptDownloadsReport.WhyWords.ToDictionary(why => why.Key, why => why.Value));
    }

    [Fact]
    public void EveryTrailCaseIsReadUnderItsEventAndInItsWords()
    {
        JsonArray cases = Rule["marker"]!["trailCases"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (JsonNode? row in cases)
        {
            KeptDownloadsReport report = KeptDownloadsReport.Parse(row!["line"]!.GetValue<string>())!;
            Assert.Equal(row["event"]!.GetValue<string>(), ActivityTrail.KeyFor(report.Event));
            Assert.Equal(row["sentence"]!.GetValue<string>(), report.TrailSentence);
        }
    }

    /// <summary>A stop that could name nothing says the kind's several, with no number.</summary>
    [Fact]
    public void ACountOfNoneIsSaidWithNoNumber()
    {
        KeptDownloadsReport report = KeptDownloadsReport.Parse(
            KeptDownloadsReport.Marker + " {\"kind\":\"phet\",\"course\":\"SPH3U\",\"section\":1,\"failed\":0,\"reason\":\"notReady\"}")!;
        Assert.StartsWith("could not download science simulations for the site, so it was not built: ", report.TrailSentence);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" not json")]
    [InlineData(" [1]")]
    [InlineData(" {\"course\":\"SPH3U\",\"section\":1,\"downloaded\":2}")]
    [InlineData(" {\"kind\":\"phet\",\"course\":\"SPH3U\",\"section\":1}")]
    [InlineData(" {\"kind\":\"phet\",\"course\":\"SPH3U\",\"section\":1,\"failed\":1}")]
    [InlineData(" {\"kind\":\"phet\",\"downloaded\":\"two\"}")]
    public void ALineThatIsNotAReportWritesNothingAndIsStillMachinery(string payload)
    {
        Assert.Null(KeptDownloadsReport.Parse(KeptDownloadsReport.Marker + payload));
        Assert.True(BuildMachineLines.Record(KeptDownloadsReport.Marker + payload).WasMachineLine);
        Assert.Empty(TrailLines());
    }

    // ---- The two places a line arrives ------------------------------------

    [Fact]
    public void ARunTheAppStartsWritesOneLineUnderItsCourseAndSection()
    {
        JsonNode row = Rule["marker"]!["trailCases"]![0]!;
        BuildMachineLines.Record("Building " + row["line"]!.GetValue<string>());   // glued to other output
        Assert.EndsWith(" · SPH3U/1 · " + row["sentence"]!.GetValue<string>(), Assert.Single(TrailLines()));
    }

    [Fact]
    public void ALineThatNamesNoSectionIsStillWritten()
    {
        BuildMachineLines.Record(KeptDownloadsReport.Marker + " {\"kind\":\"phet\",\"downloaded\":1,\"bytes\":3170537,\"seconds\":0.4}");
        Assert.EndsWith(" · downloaded a science simulation for the site (3.2 MB in 0.4 s), kept on this computer for later builds",
                        Assert.Single(TrailLines()));
    }

    /// <summary>A scheduled deploy that stopped at two in the morning says so in the morning, under the night it happened.</summary>
    [Fact]
    public void AScheduledDeploysRecordWritesItUnderTheNightItHappened()
    {
        JsonNode row = Rule["marker"]!["trailCases"]![2]!;
        string record = Path.Combine(_folder, TaskScheduling.OldHealthRecordName("SCH3U", 2));
        File.WriteAllLines(record, new[] { row["line"]!.GetValue<string>() });
        var lastNight = new DateTime(2026, 3, 4, 2, 5, 6);
        File.SetLastWriteTime(record, lastNight);

        Assert.Empty(ScheduledHealthFindings.TakeFrom(_folder, "SCH3U", 2));

        string line = Assert.Single(TrailLines());
        Assert.StartsWith("2026-03-04 02:05", line);
        Assert.EndsWith("SCH3U/2 · " + row["sentence"]!.GetValue<string>(), line);
        Assert.Contains(KeptDownloadsReport.Marker, BuildMachineLines.ScheduledRecordMarkers);
    }

    // ---- The stop, explained ----------------------------------------------

    /// <summary>Every <c>keptDownloads.stop</c> case, put through <c>explained</c> and compared with what a teacher reads.</summary>
    [Fact]
    public void EveryStopIsExplainedByItsFirstLineAndItsPlaces()
    {
        JsonNode stop = Rule["stop"]!;
        Assert.Equal(new[] { stop["markerWords"]!.GetValue<string>(), stop["markerWordsAlso"]!.GetValue<string>() },
                     FailureExplainer.KeptDownloadsStopMarkers);
        JsonArray cases = stop["cases"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (JsonNode? row in cases)
        {
            List<string> lines = row!["lines"]!.AsArray().Select(line => line!.GetValue<string>()).ToList();
            string first = lines[0].TrimStart('❌', ' ');
            // A stop that cannot say where has no places to list: its first line is all of it, as on the mac.
            string expected = lines.Count == 1 ? first : stop["explained"]!.GetValue<string>()
                .Replace("{items}", string.Join("; ", lines.Skip(1).Select(line => line.Trim())))
                .Replace("{first}", first);
            // As Windows prints it, line endings and all, between other output.
            string output = "Building step 3 of 7\r\n" + string.Join("\r\n", lines) + "\r\nPLANTOIR_DOWNLOADED: {}\r\nexit 1\r\n";
            Assert.Equal(expected, FailureExplainer.Explanation(output));
        }
    }

    /// <summary>The first line in each reason's words carries both markers, so none falls to the raw output.</summary>
    [Fact]
    public void EveryReasonsFirstLineCarriesTheMarkers()
    {
        foreach (var (reason, sentence) in Rule["stop"]!["first"]!.AsObject())
            foreach (string marker in FailureExplainer.KeptDownloadsStopMarkers)
                Assert.True(sentence!.GetValue<string>().Contains(marker, StringComparison.Ordinal), $"{reason}: {marker}");
    }

    // ---- What was downloaded stays ----------------------------------------

    /// <summary>
    /// <c>buildOutputLocation.keptDownloadsSurviveTheSweep</c>. Windows has no
    /// sweep for courses that are gone: a course's builds go when the course
    /// does. So each case is played with what Windows does have: every course
    /// not present is discarded, and the leftover report files are swept.
    /// </summary>
    [Fact]
    public void WhatWasDownloadedStaysWhenItsCoursesGo()
    {
        JsonNode rule = Shared["buildOutputLocation"]!["keptDownloadsSurviveTheSweep"]!;
        string kept = rule["folder"]!.GetValue<string>();
        int number = 0;
        foreach (JsonNode? row in rule["cases"]!.AsArray())
        {
            List<string> entries = Names(row!["entries"]);
            List<string> present = Names(row["coursesPresent"]);
            string builds = Path.Combine(_folder, "builds" + ++number);
            Directory.CreateDirectory(builds);
            foreach (string entry in entries)
            {
                string path = Path.Combine(builds, entry);
                if (entry.StartsWith(".preflight-changes-", StringComparison.Ordinal) || entry.EndsWith(".txt", StringComparison.Ordinal))
                {
                    File.WriteAllText(path, "{}");
                    continue;
                }
                Directory.CreateDirectory(Path.Combine(path, "phet"));
                File.WriteAllText(Path.Combine(path, "phet", "gas-properties.html"), "a simulation");
            }

            foreach (string course in entries.Where(entry => !entry.StartsWith('.') && !entry.EndsWith(".txt", StringComparison.Ordinal) && !present.Contains(entry)))
                BuildOutputLocation.DiscardBuildsFor(builds, course);
            BuildOutputLocation.DiscardLeftoverReportFiles(builds, Names(row["reportFilesInUse"]));

            Assert.Equal(Names(row["kept"]).OrderBy(name => name, StringComparer.Ordinal),
                         Directory.GetFileSystemEntries(builds).Select(path => Path.GetFileName(path)!).OrderBy(name => name, StringComparer.Ordinal));
            if (entries.Contains(kept))
                Assert.Equal("a simulation", File.ReadAllText(Path.Combine(builds, kept, "phet", "gas-properties.html")));
        }
        Assert.True(number > 0);
    }

    private static List<string> Names(JsonNode? list) =>
        list is JsonArray names ? names.Select(name => name!.GetValue<string>()).ToList() : new List<string>();

    // ---- Help -------------------------------------------------------------

    /// <summary>Help's name for the Problems tab's row is the label this app shows, and the contract's.</summary>
    [Fact]
    public void HelpNamesTheRowAsTheProblemsTabDoes()
    {
        JsonNode controls = JsonNode.Parse(File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "help", "controls.json")))!;
        JsonNode windows = controls["entries"]!["problemsTabKindScienceSimulation"]!["windows"]!;
        JsonArray kinds = Shared["sectionProblems"]!["kinds"]!.AsArray();
        int index = kinds.ToList().FindIndex(kind => kind!["kind"]!.GetValue<string>() == "phetSimulationsNotReady");
        Assert.Equal($"shared-rules#sectionProblems.kinds[{index}].label", windows["say"]!.GetValue<string>());
        Assert.Equal(SectionProblemsWording.KindLabels["phetSimulationsNotReady"], windows["label"]!.GetValue<string>());
    }
}
