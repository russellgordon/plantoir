using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Mcp;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// A course kept for reference is never deployed — every door Windows has
/// (#241; <c>shared-rules.json → referenceCourses.refusal.doors</c>, fifteen).
/// Every chokepoint here is met with an UNLOCKED marked course: the refusal is
/// gated on the marker alone (<c>doesNotDependOnTheLock</c>), and a test that
/// locked the course first could not tell the two apart. The launcher doors
/// (deploy.ps1, every row of markerAgreement) are
/// <see cref="ReferenceMarkerAgreementTests"/>.
/// </summary>
[Collection(SharedActivityState.Name)]
public class ReferenceRefusalTests : IDisposable
{
    private readonly string _folder;
    private readonly FakeScheduler _scheduler;

    public ReferenceRefusalTests()
    {
        _folder = Directory.CreateTempSubdirectory("plantoir-refusal").FullName;
        _scheduler = new FakeScheduler(_folder);
        File.WriteAllText(Path.Combine(_folder, Workspace.MarkerLauncher), "");
        Make("ICS3U", """{"course_code":"ICS3U","section_numbers":[1],"num_sections":1,"deploy_target":"local_folder","deploy_folder_path":"C:\\sites"}""");
        Make("ICS3U-2025", """{"course_code":"ICS3U","kept_for_reference":true,"reference_school_year":2025,"section_numbers":[1],"num_sections":1,"deploy_target":"netlify"}""");
    }

    public void Dispose()
    {
        _scheduler.Dispose();
        ReferenceFixtures.Remove(_folder);
    }

    private void Make(string folder, string config)
    {
        string course = Path.Combine(_folder, "courses", folder);
        Directory.CreateDirectory(Path.Combine(course, "section1"));
        File.WriteAllText(Path.Combine(course, "course_config.json"), config);
        File.WriteAllText(Path.Combine(course, "section1", "index.md"), "# Section 1\n");
        Directory.CreateDirectory(Path.Combine(course, ".netlify_sites"));
        File.WriteAllText(Path.Combine(course, ".netlify_sites", "section1.json"), "{}");
    }

    private Course Kept => Workspace.DiscoverCourses(_folder).Single(c => c.Code == "ICS3U-2025");

    private static string Refusal => ReferenceCourse.RefusalSentence("ICS3U");

    [Fact]
    public void TheCourseIsNotLockedSoNoRefusalBelowCanBeTheLocksDoing()
    {
        Assert.False(ReferenceLock.IsLocked(Path.Combine(Kept.DirectoryPath, "section1", "index.md")));
        Assert.True(ReferenceCourse.IsKeptForReference(Kept));
    }

    // ---- Door 1: the section window's Deploy, and the runner behind it -----

    [Fact]
    public void TheDeployButtonsFlowRefusesFirst()
    {
        // The window cannot be built in a unit test; its flow's FIRST check is
        // asserted in the source, before anything else is asked or stopped.
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SectionDetailView.xaml.cs"));
        int start = source.IndexOf("private async Task<string?> DeployAsync(", StringComparison.Ordinal);
        int refusal = source.IndexOf("ReferenceCourse.KeptOnDisk(_course.DirectoryPath)", start, StringComparison.Ordinal);
        int firstOther = source.IndexOf("AnotherProgramStandsInTheWay", start, StringComparison.Ordinal);
        int stop = source.IndexOf("StopPreview", start, StringComparison.Ordinal);
        Assert.True(start > 0 && refusal > start && refusal < firstOther && refusal < stop,
            "SectionDetailView.DeployAsync must refuse a reference course before anything else");
        Assert.Equal("ICS3U", ReferenceCourse.KeptOnDisk(Kept.DirectoryPath));
    }

    [Fact]
    public async Task TheMultiDestinationRunnerRefusesBeforeTheFirstDestination()
    {
        var runner = new MultiDestinationDeployRunner();
        var refused = await Assert.ThrowsAsync<ReferenceCourse.Refused>(() => runner.RunAsync(Kept, 1,
            Kept.Configuration.AllDeployDestinations, "", _folder, buildReason: BuildFreshness.ReasonPages));
        Assert.Equal(Refusal, refused.Message);
        Assert.False(runner.IsRunning);
    }

    // ---- Doors 2-4: the local assistant's hand-back and the card's Go ------

    private sealed class NoModel : IChatModel
    {
        public Task<ModelReply?> Ask(JsonArray messages, JsonArray tools, CancellationToken cancellation) =>
            Task.FromResult<ModelReply?>(null);
    }

    private sealed class NoTools : IToolServer
    {
        public List<string> Calls { get; } = new();
        public Task<AssistToolAnswer> CallTool(string name, JsonObject arguments, Action<string>? progress = null,
            CancellationToken cancellation = default)
        {
            Calls.Add(name);
            return Task.FromResult(name.StartsWith("plan_", StringComparison.Ordinal)
                ? new AssistToolAnswer("Deploy it.", "Deploy it.", IsPlan: true)
                : AssistToolAnswer.Same("Done."));
        }
    }

    private (AssistAgent Agent, List<string> Acts, NoTools Tools) Rig(bool confirming)
    {
        var acts = new List<string>();
        var tools = new NoTools();
        var agent = new AssistAgent(new NoModel(), tools, new JsonArray(), "ICS3U", 1)
        { CourseNoun = Plantoir.Core.Models.ClassNoun.Class,
            StopPreviewInApp = () => acts.Add("stop preview"),
            StartDeployInApp = () => acts.Add("deploy"),
            StartDeployInAppAsync = () => { acts.Add("deploy"); return Task.FromResult<string?>("Deployed."); },
            PreviewIsShowing = () => true,
            ConfirmationMode = () => confirming,
            CourseIsKeptForReference = () => true,
        };
        return (agent, acts, tools);
    }

    [Fact]
    public async Task TheLocalAssistantsDeployIsRefusedBeforeThePreviewIsStopped()
    {
        var (agent, acts, _) = Rig(confirming: false);
        var lines = await agent.Say("deploy now", CancellationToken.None);
        Assert.Empty(acts);   // no preview stopped, nothing started
        Assert.Contains(lines, line => line.Text == AssistWording.DeployRefusedForAReferenceCourse("ICS3U"));
    }

    [Fact]
    public async Task TheApprovalCardsGoIsRefusedToo()
    {
        // The card is not shown for such a course; and a card already up when
        // the course was marked (in another window) is refused at Go.
        bool kept = false;
        var acts = new List<string>();
        var agent = new AssistAgent(new NoModel(), new NoTools(), new JsonArray(), "ICS3U", 1)
        { CourseNoun = Plantoir.Core.Models.ClassNoun.Class,
            StopPreviewInApp = () => acts.Add("stop preview"),
            StartDeployInAppAsync = () => { acts.Add("deploy"); return Task.FromResult<string?>("Deployed."); },
            PreviewIsShowing = () => true,
            ConfirmationMode = () => true,
            CourseIsKeptForReference = () => kept,
        };
        await agent.Say("deploy now", CancellationToken.None);
        Assert.True(agent.IsAwaitingApproval);
        kept = true;
        var lines = await agent.Approve(CancellationToken.None);
        Assert.Empty(acts);
        Assert.Contains(lines, line => line.Text == AssistWording.DeployRefusedForAReferenceCourse("ICS3U"));
    }

    // ---- Door 3: the headless deploy ---------------------------------------

    [Fact]
    public async Task TheHeadlessDeployRefusesFirst()
    {
        var launcher = new FakeLauncher();
        var workspace = new AssistWorkspace(_folder, launcher);
        var refused = await Assert.ThrowsAsync<AssistRefusal>(() => workspace.Deploy("ICS3U-2025", 1));
        Assert.Equal(AssistWording.DeployRefusedForAReferenceCourse("ICS3U"), refused.Message);
        Assert.Empty(launcher.Runs);
    }

    // ---- Doors 5 and 7: the MCP write gate ----------------------------------

    private static IReadOnlyDictionary<string, JsonElement> Arguments(string json) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!;

    [Fact]
    public void TheWriteGateRefusesEveryWriteAndSaysWhichKind()
    {
        var workspace = new AssistWorkspace(_folder, new FakeLauncher());
        Assert.Equal(AssistWording.DeployRefusedForAReferenceCourse("ICS3U"),
            ReferenceWriteGate.Refusal("deploy_section", Arguments("""{"course":"ICS3U-2025","section":1}"""), workspace));
        Assert.Equal(AssistWording.DeployRefusedForAReferenceCourse("ICS3U"),
            ReferenceWriteGate.Refusal("schedule_deploy", Arguments("""{"course":"ics3u-2025","section":1,"when":"x"}"""), workspace));
        Assert.Equal(ReferenceCourse.StaysAsItIs("ICS3U"),
            ReferenceWriteGate.Refusal("publish_pages", Arguments("""{"course":"ICS3U-2025","section":1,"pages":"x"}"""), workspace));
        // The live course of the same code is untouched by any of it.
        Assert.Null(ReferenceWriteGate.Refusal("deploy_section", Arguments("""{"course":"ICS3U","section":1}"""), workspace));
        // Reading, previewing, backing up and CANCELLING are never refused.
        foreach (string allowed in new[] { "read_page", "list_pages", "rebuild_preview", "back_up_course", "cancel_scheduled_deploy" })
            Assert.Null(ReferenceWriteGate.Refusal(allowed, Arguments("""{"course":"ICS3U-2025","section":1}"""), workspace));
    }

    /// <summary>Ruling 4: a settings file that is there and cannot be read is REFUSED (fail safe), never let through.</summary>
    [Fact]
    public void TheGateRefusesWhenTheSettingsCannotBeRead()
    {
        var workspace = new AssistWorkspace(_folder, new FakeLauncher());
        string settings = Path.Combine(_folder, "courses", "ICS3U-2025", "course_config.json");
        var me = System.Security.Principal.WindowsIdentity.GetCurrent().User!;
        var deny = new System.Security.AccessControl.FileSystemAccessRule(me,
            System.Security.AccessControl.FileSystemRights.ReadData, System.Security.AccessControl.AccessControlType.Deny);
        var security = new FileInfo(settings).GetAccessControl();
        security.AddAccessRule(deny);
        new FileInfo(settings).SetAccessControl(security);
        try
        {
            Assert.Equal("Plantoir could not read ICS3U-2025’s settings, so it could not tell whether the course is kept for reference. Open Course Settings and check them.",
                ReferenceWriteGate.Refusal("publish_pages", Arguments("""{"course":"ICS3U-2025","section":1}"""), workspace));
            Assert.Null(ReferenceWriteGate.Refusal("read_page", Arguments("""{"course":"ICS3U-2025","section":1}"""), workspace));
        }
        finally
        {
            var undo = new FileInfo(settings).GetAccessControl();
            undo.RemoveAccessRuleSpecific(deny);
            new FileInfo(settings).SetAccessControl(undo);
        }
        Assert.Null(ReferenceWriteGate.Refusal("publish_pages", Arguments("""{"course":"NOSUCH","section":1}"""), workspace));
    }

    [Fact]
    public void TheGateIsChosenByEachToolsOwnReadOnlyFlag()
    {
        var served = ReferenceWriteGate.ServedTools();
        Assert.True(served.Count >= 37, $"only {served.Count} tools found");
        var notReadOnly = served.Where(t => !t.Value).Select(t => t.Key).ToHashSet();
        var expected = notReadOnly.Except(ReferenceWriteGate.StillAllowed).ToHashSet();
        Assert.Equal(expected.OrderBy(x => x), ReferenceWriteGate.Gated().OrderBy(x => x));
        Assert.Contains("deploy_section", expected);
        Assert.Contains("schedule_deploy", expected);

        // The exemptions are the contract's, not decided here again.
        var contract = ContractLoader.LoadJson("shared-rules.json")["referenceCourses"]!["refusal"]!["toolsStillAllowed"]!
            .AsArray().Select(t => t!["tool"]!.ToString()).OrderBy(x => x);
        Assert.Equal(contract, ReferenceWriteGate.StillAllowed.OrderBy(x => x));

        // A new write tool is gated by default (must-fail (c): a gate keyed
        // on a list of names would not know it).
        Assert.Contains("some_new_write", ReferenceWriteGate.Gated(typeof(ToolsWithOneMore)));
    }

    [Fact]
    public void OnlyUndoAndThePDFNameNoCourseAndUndoIsGatedByItsPendingChange()
    {
        var withoutCourse = typeof(PlantoirTools).GetMethods()
            .Select(m => (Method: m, Attribute: m.GetCustomAttributes(typeof(ModelContextProtocol.Server.McpServerToolAttribute), false)
                .Cast<ModelContextProtocol.Server.McpServerToolAttribute>().FirstOrDefault()))
            .Where(p => p.Attribute is { ReadOnly: false })
            .Where(p => !p.Method.GetParameters().Any(parameter => parameter.Name == "course"))
            .Select(p => p.Attribute!.Name).ToList();
        // The PDF is written outside every course, and is refused inside one by
        // the tool itself (AssistMaterialsTests).
        Assert.Equal(new[] { "typeset_pdf", "undo_last_change" }, withoutCourse.OrderBy(name => name, StringComparer.Ordinal));

        var history = new UndoHistory();
        var workspace = new AssistWorkspace(_folder, new FakeLauncher(), undo: history);
        string page = Path.Combine(Kept.DirectoryPath, "section1", "index.md");
        using (var recording = UndoHistory.Record(history, "changed a page"))
        {
            history.Touch(page, File.ReadAllText(page));
            history.Wrote(page, "x");
            recording.Done();
        }
        Assert.Equal(ReferenceCourse.StaysAsItIs("ICS3U"), ReferenceWriteGate.Refusal("undo_last_change", null, workspace));
    }

    [Fact]
    public void TheServerAsksTheGateBeforeAnyToolRuns()
    {
        string program = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Mcp", "Program.cs"));
        Assert.Contains("AddCallToolFilter", program);
        // Since #885 the filter asks MissingArguments.InFrontOfTheTool, which
        // runs this gate (and OutsideChangeGate) before its own refusal;
        // MissingSectionTests pins that order by behaviour and by source.
        Assert.Contains("MissingArguments.InFrontOfTheTool(", program);
        string front = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Mcp", "MissingArguments.cs"));
        Assert.Contains("ReferenceWriteGate.Refusal(", front);
    }

    /// <summary>A stand-in tool type with one write tool nobody listed.</summary>
    private sealed class ToolsWithOneMore
    {
        [ModelContextProtocol.Server.McpServerTool(Name = "some_new_write")]
        public string SomeNewWrite(string course) => course;

        [ModelContextProtocol.Server.McpServerTool(Name = "some_read", ReadOnly = true)]
        public string SomeRead(string course) => course;
    }

    // ---- Doors 6, 8 and 10: scheduling, from every route -------------------

    [Fact]
    public void TheScheduleSheetRefusesWhateverTimeWasAsked()
    {
        Assert.Equal(Refusal, ScheduledDeploy.Problem(Kept, 1, DateTime.Now.AddDays(-1), DateTime.Now));
        Assert.Equal(Refusal, ScheduledDeploy.Problem(Kept, 1, DateTime.Now.AddDays(1), DateTime.Now));
    }

    [Fact]
    public void PlanningAScheduledDeployRefusesToo()
    {
        var workspace = new AssistWorkspace(_folder, new FakeLauncher());
        var refused = Assert.Throws<AssistRefusal>(() => workspace.PlanScheduledDeploy("ICS3U-2025", 1, DateTime.Now.AddDays(1)));
        Assert.Equal(Refusal, refused.Message);
        var tools = new PlantoirTools(workspace);
        Assert.Contains(Refusal, tools.PlanScheduledDeploy("ICS3U-2025", 1, "2099-01-01 06:30").Detail());
        Assert.Contains(Refusal, tools.ScheduleDeploy("ICS3U-2025", 1, "2099-01-01 06:30").Detail());
        Assert.Empty(_scheduler.Created);
    }

    [Fact]
    public void ARunThatFiresRefusesAndCancellingIsAlwaysAllowed()
    {
        Assert.Equal("keptForReference", ScheduledDeploy.RefusalOf(Kept, 1, "")!.Key);
        string task = _scheduler.AddNew(_folder, "ICS3U-2025", 1);
        // The cancel is one step since #949 S6, and reads the task's definition
        // first, as Task Scheduler always gives one: its program must be there.
        _scheduler.Definitions[task] = "<Task><Actions><Exec><Command>" + Environment.ProcessPath + "</Command></Exec></Actions></Task>";
        var tools = new PlantoirTools(new AssistWorkspace(_folder, new FakeLauncher()));
        tools.CancelScheduledDeploy("ICS3U-2025", 1);
        Assert.Contains(task, _scheduler.Deleted);
    }

    // ---- What the teacher reads ---------------------------------------------

    [Fact]
    public void ABareCodeNamesTheLiveCourseAndOnlyReferenceCoursesAreNamedNotGuessed()
    {
        var workspace = new AssistWorkspace(_folder, new FakeLauncher());
        Assert.Equal("ICS3U", workspace.Course("ics3u").Code);
        Directory.Delete(Path.Combine(_folder, "courses", "ICS3U"), recursive: true);
        var refused = Assert.Throws<AssistRefusal>(() => workspace.Course("ICS3U"));
        Assert.Equal("No course you are teaching is called ICS3U. ICS3U-2025 is kept for reference and shows that code \u2014 name it as ICS3U-2025.", refused.Message);
    }

    private const string SecondCopyOfMcv4u =
        """{"course_code":"MCV4U","kept_for_reference":true,"reference_school_year":2025,"reference_copy_number":2,"section_numbers":[1],"num_sections":1}""";

    /// <summary>#1002 d: the bare code names every copy, and the shown name only its own.</summary>
    [Fact]
    public void ABareCodeNamesBothCopiesAndTheShownNameOnlyItsOwn()
    {
        Make("MCV4U-2025", """{"course_code":"MCV4U","kept_for_reference":true,"reference_school_year":2025,"section_numbers":[1],"num_sections":1}""");
        Make("MCV4U-2025-2", SecondCopyOfMcv4u);
        var workspace = new AssistWorkspace(_folder, new FakeLauncher());
        var byCode = Assert.Throws<AssistRefusal>(() => workspace.Course("MCV4U"));
        Assert.Contains("show that code: MCV4U-2025, MCV4U-2025-2.", byCode.Message);
        var byName = Assert.Throws<AssistRefusal>(() => workspace.Course("mcv4u 2"));
        Assert.Contains("name it as MCV4U-2025-2.", byName.Message);
        Assert.DoesNotContain("MCV4U-2025,", byName.Message);
        Assert.Equal("MCV4U-2025-2", workspace.Course("MCV4U-2025-2").Code);
    }

    /// <summary>#1002 d: an assistant is given the real code as the course code, and the shown name on a line of its own, for a second copy only.</summary>
    [Fact]
    public void ListCoursesGivesTheRealCodeOfASecondCopyAndTheNameTheTeacherReads()
    {
        Make("MCV4U-2025-2", SecondCopyOfMcv4u);
        string said = new PlantoirTools(new AssistWorkspace(_folder, new FakeLauncher())).ListCourses().ReplaceLineEndings("\n");
        Assert.Contains("  course code: MCV4U\n  shown to the teacher as: MCV4U 2\n", said);
        Assert.DoesNotContain("course code: MCV4U 2", said);
        Assert.Equal(2, said.Split("shown to the teacher").Length);
    }

    // ---- The session briefing: interface.theMCPSurface ---------------------

    private static readonly DateOnly BriefingDay = new(2026, 9, 20);

    /// <summary>
    /// The MCP <c>instructions</c> name each course kept for reference, as the
    /// mac's do: folder, REAL code, year, and for a second copy the name the
    /// teacher reads. Straight after the first paragraph, and nothing else moves.
    /// </summary>
    [Fact]
    public void TheSessionBriefingNamesEachReferenceCourse()
    {
        Make("ICS3U-2025-2", """{"course_code":"ICS3U","kept_for_reference":true,"reference_school_year":2025,"reference_copy_number":2,"section_numbers":[1],"num_sections":1}""");
        Make("MCV4U-REF", """{"course_code":"MCV4U","kept_for_reference":true,"section_numbers":[1],"num_sections":1}""");

        string said = McpInstructions.For(new AssistWorkspace(_folder, new FakeLauncher()), BriefingDay);

        const string paragraph =
            "Some courses in this folder are kept for reference: they are read-only sources, and Plantoir never deploys them.\n\n" +
            "  ICS3U-2025 \u2014 ICS3U, 2025\u201326\n" +
            "  ICS3U-2025-2 \u2014 ICS3U, 2025\u201326, shown to the teacher as ICS3U 2\n" +
            "  MCV4U-REF \u2014 MCV4U, Other\n\n" +
            "Address one by the name on the left. Reading them works as it does anywhere else; anything that would change or deploy one is refused.";
        Assert.StartsWith(McpInstructions.EditingPagesAndBackingUp + "\n\n" + paragraph + "\n\n", said, StringComparison.Ordinal);
        Assert.Equal(McpInstructions.Text, said.Replace("\n\n" + paragraph, "", StringComparison.Ordinal));
    }

    /// <summary>Every row of <c>copyNumber.shownCases</c>, as the briefing says it: the real code always, the shown name only where it differs, and a course being taught not at all.</summary>
    [Fact]
    public void TheSessionBriefingSaysEveryShownCaseOfTheContract()
    {
        JsonNode rules = ContractLoader.LoadJson("shared-rules.json")["referenceCourses"]!;
        Assert.Contains("The session briefing (initialize.instructions) names each one", rules["interface"]!["theMCPSurface"]!.ToString());
        JsonArray cases = rules["copyNumber"]!["shownCases"]!.AsArray();
        Assert.Equal(9, cases.Count);
        foreach (JsonNode? testCase in cases)
        {
            bool isKept = testCase!["keptForReference"]!.GetValue<bool>();
            string code = testCase["code"]!.ToString(), shown = testCase["expect"]!.ToString(), name = testCase["name"]!.ToString();
            string stored = testCase["stored"] is { } value ? $", \"reference_copy_number\": {value.ToJsonString()}" : "";
            Make("ICS3U-2025", $"{{\"course_code\": \"{code}\", \"kept_for_reference\": {(isKept ? "true" : "false")}, \"reference_school_year\": 2025, \"section_numbers\": [1]{stored}}}");

            List<string> lines = McpInstructions.ReferenceCourseLines(new AssistWorkspace(_folder, new FakeLauncher()).Courses(), BriefingDay);

            if (!isKept)
            {
                Assert.True(lines.Count == 0, name);
                continue;
            }
            string expected = $"  ICS3U-2025 \u2014 {code}, 2025\u201326" + (shown == code ? "" : $", shown to the teacher as {shown}");
            Assert.True(lines.Count == 1 && lines[0] == expected, $"{name}: {string.Join(" | ", lines)}");
        }
    }

    /// <summary>With no reference course the instructions are as they were; Plantoir's own window is told nothing of one (#241); and the server sends this text.</summary>
    [Fact]
    public void TheBriefingIsUnchangedWithNoReferenceCourseAndInPlantoirsOwnWindow()
    {
        var local = new AssistWorkspace(_folder, new FakeLauncher()) { Surface = AssistSurface.LocalWindow };
        Assert.Equal(McpInstructions.Text, McpInstructions.For(local, BriefingDay));
        Directory.Delete(Path.Combine(_folder, "courses", "ICS3U-2025"), recursive: true);
        Assert.Equal(McpInstructions.Text, McpInstructions.For(new AssistWorkspace(_folder, new FakeLauncher()), BriefingDay));
        string program = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Mcp", "Program.cs"));
        Assert.Contains("options.ServerInstructions = McpInstructions.For(workspace, ", program);
    }

    /// <summary>#1002 d: every refusal names a second copy with its number, the deploy's own among them.</summary>
    [Fact]
    public void ARefusalNamesASecondCopyWithItsNumber()
    {
        Make("MCV4U-2025-2", SecondCopyOfMcv4u);
        Course second = Workspace.DiscoverCourses(_folder).Single(c => c.Code == "MCV4U-2025-2");
        Assert.Equal(ReferenceCourse.RefusalSentence("MCV4U 2"), ScheduledDeploy.Problem(second, 1, DateTime.Now.AddDays(1), DateTime.Now));
        var refused = Assert.Throws<InvalidOperationException>(() =>
            CourseArchiver.ArchiveAndRemoveSection(second, 1, Path.Combine(_folder, "courses")));
        Assert.Equal(ReferenceCourse.StaysAsItIs("MCV4U 2"), refused.Message);
    }

    /// <summary>#1002 d: a second copy archived and restored is still "MCV4U 2".</summary>
    [Fact]
    public void ARestoredSecondCopyKeepsItsNumber()
    {
        Make("MCV4U-2025-2", SecondCopyOfMcv4u);
        string courses = Path.Combine(_folder, "courses");
        Course second = Workspace.DiscoverCourses(_folder).Single(c => c.Code == "MCV4U-2025-2");
        string archive = CourseArchiver.ArchiveAndRemoveCourse(second, courses);
        Assert.False(Directory.Exists(second.DirectoryPath));
        CourseRestorer.Restore(ArchivedItem.From(archive, "MCV4U-2025-2")!, courses, Workspace.DiscoverCourses(_folder));
        Course restored = Workspace.DiscoverCourses(_folder).Single(c => c.Code == "MCV4U-2025-2");
        Assert.Equal("MCV4U 2", ReferenceCourse.ShownCode(restored));
    }

    [Fact]
    public void ListCoursesTellsAnOutsideSessionAndNotTheLocalWindow()
    {
        var outside = new PlantoirTools(new AssistWorkspace(_folder, new FakeLauncher())).ListCourses();
        Assert.Contains("ICS3U-2025 \u2014", outside);
        Assert.Contains("kept for reference \u2014 never deployed", outside);
        Assert.Contains("school year: 2025\u201326", outside);
        var local = new PlantoirTools(new AssistWorkspace(_folder, new FakeLauncher()) { Surface = AssistSurface.LocalWindow }).ListCourses();
        Assert.DoesNotContain("ICS3U-2025", local);
        Assert.Contains("ICS3U \u2014", local);
    }

    /// <summary>
    /// #157 review F2: a folder whose only courses are kept for reference gets
    /// noCoursesYet in the local window \u2014 never an empty answer \u2014 while an
    /// outside session is still told about the reference course.
    /// </summary>
    [Fact]
    public void ListCoursesInTheLocalWindowWithOnlyReferenceCoursesSaysNoCoursesYet()
    {
        Directory.Delete(Path.Combine(_folder, "courses", "ICS3U"), recursive: true);
        var local = new PlantoirTools(new AssistWorkspace(_folder, new FakeLauncher()) { Surface = AssistSurface.LocalWindow }).ListCourses();
        Assert.Equal(AssistWording.NoCoursesYet, local);
        var outside = new PlantoirTools(new AssistWorkspace(_folder, new FakeLauncher())).ListCourses();
        Assert.Contains("ICS3U-2025 \u2014", outside);
    }

    [Fact]
    public void RemovingASectionOfAReferenceCourseStaysAsItIs()
    {
        var refused = Assert.Throws<InvalidOperationException>(() =>
            CourseArchiver.ArchiveAndRemoveSection(Kept, 1, Path.Combine(_folder, "courses")));
        Assert.Equal(ReferenceCourse.StaysAsItIs("ICS3U"), refused.Message);
        Assert.True(Directory.Exists(Path.Combine(Kept.DirectoryPath, "section1")));
    }

    /// <summary>Must-fail (e): without the Unlock, the archive or the delete meets a locked tree.</summary>
    [Fact]
    public void ARemovedReferenceCourseLeavesNothingLocked()
    {
        ReferenceLock.Lock(Kept.DirectoryPath);
        CourseArchiver.ArchiveAndRemoveCourse(Kept, Path.Combine(_folder, "courses"));
        Assert.False(Directory.Exists(Path.Combine(_folder, "courses", "ICS3U-2025")));
    }

    /// <summary>
    /// <c>scheduledDeployCancellation</c>: "a course kept for reference is met
    /// when the working folder is read" — its alarm is turned off by the read,
    /// and the trail says so once (<c>activityTrail.mustRecord</c> →
    /// <c>scheduled deploy turned off</c>, carrying the course, the section and
    /// why). A second read finds nothing to turn off and writes nothing more.
    /// </summary>
    [Fact]
    public void ReadingTheFolderTurnsOffAReferenceCoursesDeploy()
    {
        string trail = Path.Combine(_folder + "-trail", "activity.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(trail)!);
        ActivityTrail.SetCustomLogPathForTesting(trail);
        try
        {
            string task = _scheduler.AddNew(_folder, "ICS3U-2025", 1);
            string live = _scheduler.AddNew(_folder, "ICS3U", 1);
            ReferenceCourseUpkeep.BringUpToDate(_folder, Workspace.DiscoverCourses(_folder));
            Assert.Contains(task, _scheduler.Deleted);
            Assert.DoesNotContain(live, _scheduler.Deleted);
            Assert.True(ReferenceLock.IsLocked(Path.Combine(Kept.DirectoryPath, "section1", "index.md")));

            Assert.Equal("scheduled deploy turned off", ActivityTrail.KeyFor(ActivityTrail.Event.ScheduledDeployTurnedOff));
            string turnedOff = $"ICS3U-2025/1 · turned off: {ReferenceCourseUpkeep.TurnedOffBecause}";
            Assert.Single(File.ReadAllLines(trail), line => line.EndsWith(turnedOff, StringComparison.Ordinal));
            Assert.DoesNotContain(File.ReadAllLines(trail), line => line.Contains("ICS3U/1 ·", StringComparison.Ordinal));

            ReferenceCourseUpkeep.BringUpToDate(_folder, Workspace.DiscoverCourses(_folder));
            Assert.Single(File.ReadAllLines(trail), line => line.Contains("turned off:", StringComparison.Ordinal));
        }
        finally
        {
            ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
            try { Directory.Delete(Path.GetDirectoryName(trail)!, recursive: true); } catch { }
        }
    }

    /// <summary>
    /// #890: a reference course's deploy that Task Scheduler would not let go
    /// is said on the trail, one line for each section still set
    /// (<c>activityTrail.mustRecord</c> → <c>scheduled deploy could not be
    /// turned off</c>), and never as one that was turned off. The reading goes
    /// on: the pages are locked all the same.
    /// </summary>
    [Fact]
    public void AReferenceCoursesDeployThatCannotBeTurnedOffIsSaidOnTheTrail()
    {
        string trail = Path.Combine(_folder + "-trail", "activity.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(trail)!);
        ActivityTrail.SetCustomLogPathForTesting(trail);
        try
        {
            string task = _scheduler.AddNew(_folder, "ICS3U-2025", 1);
            _scheduler.DeletingFails = true;
            ReferenceCourseUpkeep.BringUpToDate(_folder, Workspace.DiscoverCourses(_folder));

            Assert.DoesNotContain(task, _scheduler.Deleted.Where(name => !_scheduler.Tasks.ContainsKey(name)));
            string[] lines = File.Exists(trail) ? File.ReadAllLines(trail) : [];
            string couldNot = $"ICS3U-2025/1 · could not turn off: {ReferenceCourseUpkeep.TurnedOffBecause}";
            Assert.Single(lines, line => line.EndsWith(couldNot, StringComparison.Ordinal));
            Assert.DoesNotContain(lines, line => line.Contains(" · turned off:", StringComparison.Ordinal));
            Assert.True(ReferenceLock.IsLocked(Path.Combine(Kept.DirectoryPath, "section1", "index.md")));
        }
        finally
        {
            ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
            try { Directory.Delete(Path.GetDirectoryName(trail)!, recursive: true); } catch { }
        }
    }

    /// <summary>
    /// #890: the line is written once per launch for each working folder,
    /// course and section, and forgotten once that section is no longer set.
    /// Every case of the contract's <c>oncePerLaunch</c> is played as data.
    /// </summary>
    [Fact]
    public void ADeployThatCannotBeTurnedOffIsSaidOncePerLaunch()
    {
        var entry = ContractLoader.LoadJson("shared-rules.json")["activityTrail"]!["mustRecord"]!.AsArray()
            .Single(item => (string?)item!["event"] == "scheduled deploy could not be turned off")!;
        var cases = entry["oncePerLaunch"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 9, $"only {cases.Count} cases found");

        foreach (var played in cases)
        {
            var folders = new Dictionary<string, string>
            {
                ["A"] = FolderKeepingTwoCoursesForReference(),
                ["B"] = FolderKeepingTwoCoursesForReference(),
            };
            try
            {
                ReferenceCourseUpkeep.ForgetWhatWasSaid();
                int number = 0;
                foreach (var reading in played!["readings"]!.AsArray())
                {
                    number++;
                    if ((bool?)reading!["afterRelaunch"] == true) ReferenceCourseUpkeep.ForgetWhatWasSaid();
                    string folder = folders[(string)reading["folder"]!];
                    string course = (string)reading["course"]!;
                    int[] refused = Sections(reading["refused"]);
                    var (said, turnedOff) = Read(folder, course, Sections(reading["set"]), refused);

                    string which = $"{(string?)played["name"]}, reading {number}";
                    Assert.True(Sections(reading["said"]).SequenceEqual(said), $"{which}: said {string.Join(", ", said)}");
                    Assert.True(Sections(reading["set"]).Except(refused).SequenceEqual(turnedOff),
                        $"{which}: turned off {string.Join(", ", turnedOff)}");
                }
            }
            finally
            {
                foreach (string folder in folders.Values) ReferenceFixtures.Remove(folder);
            }
        }
    }

    /// <summary>
    /// #890: each section is turned off on its own, so one Task Scheduler will
    /// not let go neither keeps the next one set nor has it said wrongly.
    /// </summary>
    [Fact]
    public void ARefusedSectionDoesNotKeepTheNextOneSet()
    {
        ReferenceCourseUpkeep.ForgetWhatWasSaid();
        string folder = FolderKeepingTwoCoursesForReference();
        try
        {
            var (said, turnedOff) = Read(folder, "ICS3U", set: [1, 2], refused: [1]);
            Assert.Equal([1], said);
            Assert.Equal([2], turnedOff);
        }
        finally { ReferenceFixtures.Remove(folder); }
    }

    /// <summary>
    /// Two windows reading one folder at the same moment (#890): the other one
    /// deletes the task first, so this one's removal fails with nothing left
    /// set, and it is not said to have stayed.
    /// </summary>
    [Fact]
    public void ADeployAnotherWindowTurnedOffFirstIsNotSaidToBeStillSet()
    {
        ReferenceCourseUpkeep.ForgetWhatWasSaid();
        string folder = FolderKeepingTwoCoursesForReference();
        var scheduler = TaskScheduling.SchtasksForTests!;
        try
        {
            TaskScheduling.SchtasksForTests = arguments =>
            {
                var answer = scheduler(arguments);
                return arguments.Contains("/Delete") ? (1, "ERROR: The system cannot find the file specified.") : answer;
            };
            var (said, turnedOff) = Read(folder, "ICS3U", set: [1], refused: []);
            Assert.Empty(said);
            Assert.Empty(turnedOff);
        }
        finally
        {
            TaskScheduling.SchtasksForTests = scheduler;
            ReferenceFixtures.Remove(folder);
        }
    }

    private static int[] Sections(JsonNode? list) => list!.AsArray().Select(number => (int)number!).ToArray();

    /// <summary>A working folder of its own whose ICS3U and ICS4U are both kept for reference.</summary>
    private static string FolderKeepingTwoCoursesForReference()
    {
        string folder = Directory.CreateTempSubdirectory("plantoir-once").FullName;
        File.WriteAllText(Path.Combine(folder, Workspace.MarkerLauncher), "");
        foreach (string code in new[] { "ICS3U", "ICS4U" })
        {
            string course = Path.Combine(folder, "courses", code);
            Directory.CreateDirectory(course);
            File.WriteAllText(Path.Combine(course, "course_config.json"),
                "{\"course_code\":\"" + code + "\",\"kept_for_reference\":true,\"section_numbers\":[1,2],\"num_sections\":2}");
        }
        return folder;
    }

    /// <summary>
    /// One reading of this course of the folder, with these sections of the course set and
    /// these refused: the sections said not to have turned off, and those said
    /// to have, in the order of their lines. Checks that every refused task,
    /// and no other, is still set afterwards.
    /// </summary>
    private (int[] Said, int[] TurnedOff) Read(string folder, string course, int[] set, int[] refused)
    {
        _scheduler.Tasks.Clear();
        _scheduler.RefusesToDelete.Clear();
        var refusedTasks = new List<string>();
        foreach (int section in set)
        {
            string task = _scheduler.AddNew(folder, course, section);
            if (!refused.Contains(section)) continue;
            _scheduler.RefusesToDelete.Add(task);
            refusedTasks.Add(task);
        }
        TaskScheduling.ForgetTheList();   // remembered for two seconds, and the tasks were set behind its back

        string trail = Path.Combine(folder + "-trail", "activity.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(trail)!);
        ActivityTrail.SetCustomLogPathForTesting(trail);
        try
        {
            var read = Workspace.DiscoverCourses(folder).Where(found => found.Code == course).ToList();
            Assert.Single(read);
            ReferenceCourseUpkeep.BringUpToDate(folder, read);
            string[] lines = File.Exists(trail) ? File.ReadAllLines(trail) : [];
            Assert.Equal(refusedTasks.Order(), _scheduler.Tasks.Keys.Order());
            return (SectionsOn(lines, course, "could not turn off"), SectionsOn(lines, course, "turned off"));
        }
        finally
        {
            ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
            try { Directory.Delete(Path.GetDirectoryName(trail)!, recursive: true); } catch { }
        }
    }

    /// <summary>The sections of this course the trail holds this line for.</summary>
    private static int[] SectionsOn(string[] lines, string course, string words)
    {
        var sections = new List<int>();
        foreach (string line in lines)
        {
            var match = System.Text.RegularExpressions.Regex.Match(line,
                $@"{course}/(\d+) · {words}: {System.Text.RegularExpressions.Regex.Escape(ReferenceCourseUpkeep.TurnedOffBecause)}$");
            if (match.Success) sections.Add(int.Parse(match.Groups[1].Value));
        }
        return sections.ToArray();
    }

    /// <summary>The refusal output, read back as the teacher's sentence (<c>app-rules.json → failureExplanations</c> cases 0-2).</summary>
    [Fact]
    public void TheLauncherRefusalIsExplainedInTheTeachersWords()
    {
        // deploy.ps1's own shape: no cross, a plain hyphen, the reason on the next line.
        Assert.Equal(Refusal, FailureExplainer.Explanation("\nICS3U " + ReferenceCourse.RefusalSentenceTemplate["{course} ".Length..] + "\n"));
        string unreadable = ReferenceCourse.Wording["cannotTellBecauseUnreadable"].Replace("{course}", "ICS3U-2025");
        Assert.Equal(unreadable, FailureExplainer.Explanation("\n" + unreadable + "\r\n"));
        Assert.Equal("Plantoir cannot tell whether ICS3U-2025 is kept for reference — its settings say something other than true or false. Nothing was deployed.",
            FailureExplainer.Explanation("\nPlantoir cannot tell whether ICS3U-2025 is kept for reference -\r\n   its settings say something other than true or false. Nothing was deployed.\r\n"));
    }
}
