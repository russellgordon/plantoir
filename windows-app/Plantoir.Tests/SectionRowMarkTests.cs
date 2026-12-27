using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #1089 (the mac's <c>SectionRowMarkTests</c>): the one mark on a section's
/// row, by <c>app-rules.json → sidebarRowMarks</c>, and the facts it is worked
/// out from, read from the work's own records.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class SectionRowMarkTests : IDisposable
{
    private const string Course = "ICS3U";

    private readonly string _folder = RunOwnedTempFolders.Create("plantoir-row-marks-");
    private readonly List<Process> _others = new();

    private string CourseDirectory => Path.Combine(_folder, "courses", Course);
    private string Activity => Path.Combine(_folder, "courses", ".internal", "activity");
    private string VisitsFile => Path.Combine(_folder, "section-visits.json");

    public SectionRowMarkTests()
    {
        CourseActivity.Reset();
        PreviewLeases.Reset();
        Directory.CreateDirectory(CourseDirectory);
    }

    public void Dispose()
    {
        foreach (Process other in _others)
        {
            try { other.Kill(entireProcessTree: true); } catch { }
            other.Dispose();
        }
        CourseActivity.Reset();
        PreviewLeases.Reset();
    }

    // ---- The contract ----------------------------------------------------------------

    private static JsonNode Rules => ContractLoader.LoadJson("app-rules.json")["sidebarRowMarks"]!;

    private static DateTime Moment(string text) =>
        DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);

    private static string Named(SectionRowMark mark) => JsonNamingPolicy.CamelCase.ConvertName(mark.ToString());

    private static SectionRowMark Named(string name) =>
        Enum.GetValues<SectionRowMark>().Single(mark => Named(mark) == name);

    [Fact]
    public void EveryCaseShowsTheContractsMark()
    {
        JsonArray cases = Rules["cases"]!.AsArray();
        Assert.True(cases.Count >= 27, $"only {cases.Count} cases were read");
        var known = new HashSet<string>
        {
            "keptForReference", "deploying", "buildingThePreview", "previewOpen", "deployedAt", "seenDeployAt", "deployStoppedAt", "problems", "setForLater",
        };
        var wrong = new List<string>();
        foreach (JsonNode? one in cases)
        {
            JsonObject given = one!["facts"]!.AsObject();
            foreach (var (name, _) in given) Assert.True(known.Contains(name), $"a fact this test does not read: {name}");
            bool Is(string name) => given[name]?.GetValue<bool>() ?? false;
            DateTime? At(string name) => given[name] is { } text ? Moment(text.ToString()) : null;
            var facts = new SectionRowFacts
            {
                KeptForReference = Is("keptForReference"),
                Deploying = Is("deploying"),
                BuildingThePreview = Is("buildingThePreview"),
                PreviewOpen = Is("previewOpen"),
                DeployedAt = At("deployedAt"),
                SeenDeployAt = At("seenDeployAt"),
                DeployStoppedAt = At("deployStoppedAt"),
                Problems = Is("problems"),
                SetForLater = At("setForLater"),
            };
            string shown = Named(SectionRowMarks.For(facts));
            if (shown != one["expect"]!.ToString()) wrong.Add($"\"{one["name"]}\": {shown}");
        }
        Assert.True(wrong.Count == 0, string.Join("; ", wrong));
    }

    [Fact]
    public void EveryCourseRowCaseShowsTheContractsRing()
    {
        JsonArray cases = Rules["courseRow"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 4, $"only {cases.Count} cases were read");
        foreach (JsonNode? one in cases)
        {
            var sections = new List<SectionRowMark>();
            foreach (JsonNode? section in one!["sections"]!.AsArray()) sections.Add(Named(section!.ToString()));
            Assert.True(Named(SectionRowMarks.ForTheCourse(one["folded"]!.GetValue<bool>(), sections)) == one["expect"]!.ToString(),
                        one["name"]!.ToString());
        }
    }

    [Fact]
    public void TheWordsAreTheContracts()
    {
        JsonNode words = Rules["words"]!;
        Assert.Equal(words["deploying"]!.ToString(), SectionRowMarkWording.Work(SectionRowMark.Deploying));
        Assert.Equal(words["buildingThePreview"]!.ToString(), SectionRowMarkWording.Work(SectionRowMark.BuildingThePreview));
        Assert.Equal(words["previewOpen"]!.ToString(), SectionRowMarkWording.PreviewOpen);
        Assert.Equal(words["deployFailed"]!.ToString(), SectionRowMarkWording.Stopped(failed: true));
        Assert.Equal(words["deployNotStarted"]!.ToString(), SectionRowMarkWording.Stopped(failed: false));
        JsonArray cases = words["deployedCases"]!.AsArray();
        Assert.True(cases.Count >= 3, $"only {cases.Count} cases were read");
        var english = CultureInfo.GetCultureInfo("en-US");
        foreach (JsonNode? one in cases)
        {
            DateTime Local(string name) => DateTime.Parse(one![name]!.ToString(), CultureInfo.InvariantCulture);
            // Some versions of the language data put a narrow space before PM.
            Assert.Equal(one!["inEnglish"]!.ToString(),
                         SectionRowMarkWording.Deployed(Local("deployed"), Local("now"), english).Replace('\u202F', ' '));
        }
    }

    // ---- What has been seen ----------------------------------------------------------

    private void ADeployFinishes(DateTime at) =>
        Assert.True(SectionPublishState.RecordPublish(CourseDirectory, 1, "f", new[] { "Netlify" }, at));

    private bool TheCheckmarkShows(SectionVisits visits) =>
        SectionRowMarks.For(SectionRowFactsReader.WithItsDeploy(_folder, Course, CourseDirectory, 1,
                                                                SectionRowFactsReader.Elsewhere(_folder), visits,
                                                                keptForReference: false)) == SectionRowMark.Deployed;

    [Fact]
    public void EverySequenceOfVisitsShowsTheCheckmarkAsTheContractSays()
    {
        JsonArray sequences = Rules["seen"]!["sequences"]!.AsArray();
        Assert.True(sequences.Count >= 6, $"only {sequences.Count} sequences were read");
        DateTime before = Moment("2026-12-01T00:00:00Z");
        foreach (JsonNode? sequence in sequences)
        {
            File.Delete(VisitsFile);
            // The first sequence has had no deploy, so the stamp's own folder is not there yet.
            string stamp = SectionPublishState.StampPath(CourseDirectory, 1);
            if (File.Exists(stamp)) File.Delete(stamp);
            var visits = new SectionVisits(VisitsFile, before);
            int step = 0;
            foreach (JsonNode? one in sequence!["steps"]!.AsArray())
            {
                step++;
                switch (one!["do"]!.ToString())
                {
                    case "goTo" or "leave": visits.NoteSeen(_folder, Course, CourseDirectory, 1); break;
                    case "deployFinishes": ADeployFinishes(Moment(one["at"]!.ToString())); break;
                    case "deployFails": break;
                    // The file's own time is read, never this later one.
                    case "relaunch": visits = new SectionVisits(VisitsFile, Moment("2027-01-01T00:00:00Z")); break;
                    case var other: throw new InvalidOperationException($"unknown step {other}");
                }
                Assert.True(TheCheckmarkShows(visits) == one["checkmark"]!.GetValue<bool>(), $"{sequence["name"]}, step {step}");
            }
        }
    }

    [Fact]
    public void ADeployFromBeforeTheTimesWereKeptIsNotNews()
    {
        ADeployFinishes(Moment("2026-11-30T12:00:00Z"));
        Assert.False(TheCheckmarkShows(new SectionVisits(VisitsFile, Moment("2026-12-01T00:00:00Z"))));
    }

    /// <summary>The copy carries the original's stamp; its preview still shows (the review's M1).</summary>
    [Fact]
    public void ACourseKeptForReferenceWearsNoCheckmarkAndStillShowsItsPreview()
    {
        ADeployFinishes(Moment("2026-12-22T14:14:00Z"));
        var visits = new SectionVisits(VisitsFile, Moment("2026-12-01T00:00:00Z"));
        SectionRowMark Shown() => SectionRowMarks.For(SectionRowFactsReader.WithItsDeploy(
            _folder, Course, CourseDirectory, 1, SectionRowFactsReader.Elsewhere(_folder), visits, keptForReference: true));
        Assert.Equal(SectionRowMark.None, Shown());
        PreviewStarts.Outcome start = PreviewStarts.Begin(_folder, Course, 1, new object());
        Assert.Equal(SectionRowMark.BuildingThePreview, Shown());
        start.Record!.Dispose();
        Assert.Equal(SectionRowMark.PreviewOpen, Shown());
        Assert.Contains("ReferenceCourse.IsKeptForReference(course)", Source("Plantoir", "Views", "SidebarPane.RowMarks.cs"));
    }

    [Fact]
    public void ARenamedCourseKeepsWhatWasSeen()
    {
        var visits = new SectionVisits(VisitsFile, Moment("2026-12-01T00:00:00Z"));
        DateTime deployed = Moment("2026-12-22T14:14:00Z");
        ADeployFinishes(deployed);
        visits.NoteSeen(_folder, Course, CourseDirectory, 1);
        visits.FollowRename(_folder, Course, "ICS4U", new[] { 1, 2 });
        Assert.Equal(deployed, visits.SeenDeploy(_folder, "ICS4U", 1));
        Assert.Equal(visits.KeptSince, visits.SeenDeploy(_folder, "ICS4U", 2));
        Assert.Equal(deployed, new SectionVisits(VisitsFile, DateTime.UtcNow).SeenDeploy(_folder, "ICS4U", 1));
    }

    [Fact]
    public void AVisitIsToldOnlyWhenItSawSomething()
    {
        var visits = new SectionVisits(VisitsFile, Moment("2026-12-01T00:00:00Z"));
        int told = 0;
        visits.Changed += () => told++;
        visits.NoteSeen(_folder, Course, CourseDirectory, 1);
        Assert.Equal(0, told);
        ADeployFinishes(Moment("2026-12-22T14:14:00Z"));
        visits.NoteSeen(_folder, Course, CourseDirectory, 1);
        visits.NoteSeen(_folder, Course, CourseDirectory, 1);
        Assert.Equal(1, told);
    }

    // ---- This app's own work ---------------------------------------------------------

    private SectionRowMark MarkOf(int section) =>
        SectionRowMarks.For(SectionRowFactsReader.Activity(_folder, Course, section, SectionRowFactsReader.Elsewhere(_folder)));

    [Fact]
    public void ADeployIsItsSectionsUntilItEndsHoweverItEnds()
    {
        IDisposable deploy = CourseActivity.BeginPublish(_folder, Course, 1);
        Assert.Equal(SectionRowMark.Deploying, MarkOf(1));
        Assert.Equal(SectionRowMark.None, MarkOf(2));
        deploy.Dispose();
        Assert.Equal(SectionRowMark.None, MarkOf(1));
    }

    [Fact]
    public void APreviewIsBuildingThenOpenThenNothing()
    {
        PreviewStarts.Outcome start = PreviewStarts.Begin(_folder, Course, 1, new object());
        Assert.Equal(SectionRowMark.BuildingThePreview, MarkOf(1));
        start.Record!.Dispose();   // its page answered
        Assert.Equal(SectionRowMark.PreviewOpen, MarkOf(1));
        Assert.Equal(SectionRowMark.None, MarkOf(2));
        PreviewLeases.Release(start.Lease!);   // Stop
        Assert.Equal(SectionRowMark.None, MarkOf(1));
    }

    [Fact]
    public void APreviewThatFailsAsItBuildsLeavesNoMark()
    {
        PreviewStarts.Outcome start = PreviewStarts.Begin(_folder, Course, 1, new object());
        start.Record!.Dispose();
        PreviewLeases.Release(start.Lease!);
        Assert.Equal(SectionRowMark.None, MarkOf(1));
    }

    // ---- Another program's work ------------------------------------------------------

    private Process AnotherProgram()
    {
        Process other = StrangerProcess.Start();
        _others.Add(other);
        return other;
    }

    private string ALeaseOf(Process other, string kind, string? sixthLine)
    {
        Directory.CreateDirectory(Activity);
        string path = Path.Combine(Activity, $"{Course}.{kind}.{other.Id}.lease");
        string body = $"{other.Id}\n{other.ProcessName}\n2026-12-22T14:14:00.0000000Z\n";
        File.WriteAllText(path, sixthLine is null ? body : body + $"{WorkLease.StartMoment(other.StartTime)}\n\n{sixthLine}\n");
        return path;
    }

    private const string SectionOne = "sections 1=2026-12-22T14:14:00.0000000Z";

    [Fact]
    public void AnotherProgramsDeployIsTheSectionsItNames()
    {
        Process other = AnotherProgram();
        string build = ALeaseOf(other, WorkLease.Building, SectionOne);
        Assert.Equal(SectionRowMark.BuildingThePreview, MarkOf(1));
        string publish = ALeaseOf(other, WorkLease.Publishing, SectionOne);
        Assert.Equal(SectionRowMark.Deploying, MarkOf(1));
        Assert.False(SectionRowFactsReader.Activity(_folder, Course, 1, SectionRowFactsReader.Elsewhere(_folder)).BuildingThePreview);
        Assert.Equal(SectionRowMark.None, MarkOf(2));
        File.Delete(publish);
        File.Delete(build);
        Assert.Equal(SectionRowMark.None, MarkOf(1));
    }

    [Fact]
    public void AnotherProgramsPreviewShowsTheGlasses()
    {
        ALeaseOf(AnotherProgram(), WorkLease.Previewing, SectionOne + "@8081");
        Assert.Equal(SectionRowMark.PreviewOpen, MarkOf(1));
    }

    [Fact]
    public void WorkOnTheWholeCourseIsNoSectionsMark()
    {
        ALeaseOf(AnotherProgram(), WorkLease.Building, null);
        Assert.Equal(SectionRowMark.None, MarkOf(1));
    }

    [Fact]
    public void AProgramThatWasEndedLeavesNoMark()
    {
        Process other = AnotherProgram();
        ALeaseOf(other, WorkLease.Publishing, SectionOne);
        Assert.Equal(SectionRowMark.Deploying, MarkOf(1));
        other.Kill(entireProcessTree: true);
        other.WaitForExit();
        Assert.Equal(SectionRowMark.None, MarkOf(1));
    }

    // ---- The sections a lease of ours names ------------------------------------------

    [Fact]
    public void EveryBodyCasesSectionsAreRead()
    {
        int named = 0;
        foreach (JsonNode? one in ContractLoader.LoadJson("file-formats.json")["workLease"]!["bodyCases"]!.AsArray())
        {
            // A lease of another kind names no section, whatever its sixth line: WorkLease reads it for these three alone.
            if (one!["kind"]?.ToString() is { } kind && kind is not (WorkLease.Building or WorkLease.Previewing or WorkLease.Publishing)) continue;
            List<WorkLease.SectionEntry>? expected = null;
            if (one["expect"]!["sections"] is JsonArray sections)
            {
                named++;
                expected = new List<WorkLease.SectionEntry>();
                foreach (JsonNode? section in sections)
                    expected.Add(new WorkLease.SectionEntry(section!["section"]!.GetValue<int>(), section["moment"]!.ToString(), section["port"]?.GetValue<int>()));
            }
            IReadOnlyList<WorkLease.SectionEntry>? read = WorkLease.ReadSections(one["body"]!.ToString());
            Assert.True(expected is null ? read is null : read is not null && expected.SequenceEqual(read), one["name"]!.ToString());
        }
        Assert.True(named >= 5, $"only {named} cases name a section");
    }

    private IEnumerable<int> SectionsNamed() => WorkLease.ReadSections(OwnBody(WorkLease.Building))!.Select(entry => entry.Section);

    private string OwnBody(string kind) => File.ReadAllText(Path.Combine(Activity, $"{Course}.{kind}.{Environment.ProcessId}.lease"));

    [Fact]
    public void ALeaseNamesTheSectionsHeldNowAndKeepsItsFirstMoment()
    {
        using WorkLease.Held first = WorkLease.Take(_folder, Course, WorkLease.Building, 1);
        string[] lines = OwnBody(WorkLease.Building).Split('\n');
        Assert.Equal(new[] { first.Claim.Moment, "", $"sections 1={first.Claim.Moment}", "" }, new[] { lines[2], lines[4], lines[5], lines[6] });
        Assert.Matches(@"^\d+\.\d{6}$", lines[3]);

        WorkLease.Held second = WorkLease.Take(_folder, Course, WorkLease.Building, 2);
        Assert.Equal(new[] { 1, 2 }, SectionsNamed());
        Assert.Equal(first.Claim.Moment, OwnBody(WorkLease.Building).Split('\n')[2]);
        second.Dispose();
        Assert.Equal(new[] { 1 }, SectionsNamed());

        // Work on the whole course beside it: no section is named while it lasts.
        using (WorkLease.Take(_folder, Course, WorkLease.Building))
        {
            string[] whole = OwnBody(WorkLease.Building).Split('\n');
            Assert.Equal(5, whole.Length);   // four lines, each ended
            Assert.Equal(lines[..4], whole[..4]);
        }
        Assert.Equal(new[] { 1 }, SectionsNamed());
        Assert.Empty(Directory.GetFiles(Activity, "*.writing"));
    }

    [Fact]
    public void APreviewsLeaseNamesItsAddress()
    {
        using WorkLease.Held preview = WorkLease.Take(_folder, Course, WorkLease.Previewing, 2, 8082);
        Assert.EndsWith($"\nsections 2={preview.Claim.Moment}@8082\n", OwnBody(WorkLease.Previewing));
    }

    // ---- The row -----------------------------------------------------------------------

    private static string Source(params string[] parts) =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", Path.Combine(parts))).Replace("\r\n", "\n");

    [Fact]
    public void EveryWorkOnOneSectionNamesIt()
    {
        string page = Source("Plantoir", "Views", "SectionDetailView.xaml.cs");
        Assert.Contains("_buildWork = WorkLease.Take(workspacePath, _course.Code, WorkLease.Building, _sectionNumber);", page);
        Assert.Contains("_previewWork = WorkLease.Take(workspacePath, _course.Code, WorkLease.Previewing, _sectionNumber, ownLease.Port);", page);
        Assert.Contains("deployBuild = WorkLease.Take(workspacePath, _course.Code, WorkLease.Building, _sectionNumber);", page);
        Assert.Contains("deployPublish = WorkLease.Take(workspacePath, _course.Code, WorkLease.Publishing, _sectionNumber);", page);
        string scheduled = Source("Plantoir.Core", "Assist", "ScheduledRun.cs");
        Assert.Contains("WorkLease.Take(job.WorkingFolder, job.CourseCode, WorkLease.Building, job.Section)", scheduled);
        Assert.Contains("WorkLease.Take(job.WorkingFolder, job.CourseCode, WorkLease.Publishing, job.Section)", scheduled);
        string assistant = Source("Plantoir.Core", "Assist", "AssistWorkspace.cs");
        Assert.Contains("WorkLease.Take(_folder, course.Code, WorkLease.Building, section)", assistant);
        Assert.Contains("WorkLease.Take(_folder, course.Code, WorkLease.Publishing, section)", assistant);
    }

    [Fact]
    public void ASectionsRowHasOneMarkInAPlaceThatIsAlwaysKept()
    {
        string template = Source("Plantoir", "Views", "SidebarPane.xaml");
        Assert.Contains("Width=\"20\" Height=\"20\" Background=\"Transparent\"\n                                      Visibility=\"{x:Bind MarkPlaceVisibility}\"", template);
        Assert.Contains("Glyph=\"{x:Bind MarkGlyph, Mode=OneWay}\"", template);
        Assert.Contains("IsActive=\"{x:Bind MarkIsARing, Mode=OneWay}\"", template);
        Assert.DoesNotContain("BadgeGlyph", template);
        // Drawn, not a glyph: Windows 10's icon font has no glasses (the review's M2).
        Assert.Matches(@"<PathIcon Width=""12"" Height=""12""[^>]*Data=""F1 M[^>]*MarkGlassesVisibility[^>]*x:Bind MarkWords", template);
        Assert.DoesNotContain("uEB25", Source("Plantoir", "Views", "Glyphs.cs"));
        string pane = Source("Plantoir", "Views", "SidebarPane.xaml.cs");
        Assert.Contains("public Visibility MarkPlaceVisibility => SectionNumber > 0 ? Visibility.Visible : Visibility.Collapsed;", pane);
        Assert.Contains("public SectionRowMark Mark => SectionRowMarks.For(Happening with", pane);
        Assert.Contains("new[] { MarkWords, WarningTooltip, WorkUnderWayName }", pane);
        Assert.Contains("public bool RingTurns => WindowsSettings.AnimationsEnabled;", pane);
        Assert.Equal(2, template.Split("IsIndeterminate=\"{x:Bind RingTurns, Mode=OneWay}\"").Length - 1);
    }

    [Theory]
    [InlineData("CourseActivity.PublishChanged")]
    [InlineData("CourseActivity.PreviewChanged")]
    [InlineData("CourseActivity.UndoHoldsChanged")]
    [InlineData("Plantoir.Core.Assist.LeaseWatcher.Changed")]
    [InlineData("SectionVisits.Shared.Changed")]
    public void EveryWindowReadsItsRowsAgainAtEachChangeAndLetsGo(string notice)
    {
        string window = Source("Plantoir", "MainWindow.xaml.cs");
        Assert.Contains(notice + " += RowMarksChanged;", window);
        Assert.Contains(notice + " -= RowMarksChanged;", window);
    }

    /// <summary>Animation effects turned off stops a ring that is turning now, not at its next change (the review's LOW 6).</summary>
    [Fact]
    public void ARingFollowsWindowsAnimationSettingAtOnce()
    {
        string window = Source("Plantoir", "MainWindow.xaml.cs");
        Assert.Contains("WindowsSettings.AnimationsEnabledChanged += AnimationsChanged;", window);
        Assert.Contains("WindowsSettings.AnimationsEnabledChanged -= AnimationsChanged;", window);
        // On the notice, and as the window comes to the front: Windows 10 before 2004 has no notice.
        Assert.Equal(3, window.Split("Sidebar.RefreshRings();").Length);
        int activated = window.IndexOf("Activated += (_, args) =>", StringComparison.Ordinal);
        Assert.InRange(window.IndexOf("Sidebar.RefreshRings();", StringComparison.Ordinal), activated, window.IndexOf("ReadTheProblems(throttled: true);", activated, StringComparison.Ordinal));
        Assert.Contains("internal void RaiseTheRing() => Raise(nameof(RingTurns));", Source("Plantoir", "Views", "SidebarPane.xaml.cs"));
    }

    [Fact]
    public void GoingToASectionAndEveryWayOfLeavingItAreVisits()
    {
        string model = Source("Plantoir", "ViewModels", "WorkspaceViewModel.cs");
        Assert.Contains("NoteTheSectionSeen(left);\n                NoteTheSectionSeen(value);", model);
        Assert.Matches(@"NoteTheSectionSeen\(_state\.Selection\);[^\n]*\n        string\? leftBehind = _state\.PointAt\(path\);", model);
        Assert.Matches(@"public void UnregisterWindow\(\)\n    \{\n        NoteTheSectionSeen\(_state\.Selection\);", model);
        Assert.Contains("SectionVisits.Shared.FollowRename(askedIn, course.Code, outcome.NewCode, course.SectionNumbers);",
                        Source("Plantoir", "Views", "SidebarPane.xaml.cs"));
    }
}
