using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;
using Plantoir.Mcp;

namespace Plantoir.Tests;

/// <summary>
/// #949 S6 (the Windows copy of the mac's u7-9, <c>UndoDeployLaterStepTests</c>
/// by meaning; ruling 23): setting a deploy for later and cancelling one are
/// each ONE section step, actions <c>scheduleDeploy</c> and
/// <c>cancelScheduledDeploy</c>, whose ops are <c>external</c>
/// <c>scheduledDeploy:&lt;task name&gt;</c> only, and the step makes the
/// change. Through the fake scheduler: nothing is ever scheduled for real.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoDeployLaterStepTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-s6-");
    private readonly List<UndoTrailLine> _undoTrail = [];
    private readonly FakeScheduler _scheduler;

    private static readonly IReadOnlyList<CourseConfiguration.DeployDestination> Promised = [];

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string ListFolder => Path.Combine(_root, "state", "undo");
    private string TrailFile => Path.Combine(_root, "activity.txt");
    private string TaskName => TaskScheduling.NameFor("ICS3U", 1, Folder);
    private string Target => UndoScheduledDeployPlaces.Family + TaskName;
    private string JobFile => TaskScheduling.JobPath(TaskName);

    // ---- Initializer ---------------------------------------------------------------

    public UndoDeployLaterStepTests()
    {
        ActivityTrail.SetCustomLogPathForTesting(TrailFile);
        _scheduler = new FakeScheduler(_root);
        // The task's program must be there, or its definition is cannot tell (Win-25 fix round 2).
        string program = Path.Combine(_root, "Plantoir.exe");
        File.WriteAllText(program, "");
        TaskScheduling.RunnerExecutableForTests = program;
        TaskScheduling.ForgetTheList();
        string section = Path.Combine(Folder, "courses", "ICS3U", "section1");
        Directory.CreateDirectory(section);
        File.WriteAllText(Path.Combine(Folder, "courses", "ICS3U", "course_config.json"),
            "{\n  \"course_code\" : \"ICS3U\",\n  \"course_name\" : \"A course\",\n  \"num_sections\" : 1,\n" +
            "  \"deploy_target\" : \"local_folder\",\n  \"deploy_folder_path\" : \"" + _root.Replace("\\", "\\\\") + "\",\n" +
            "  \"per_section_folders\" : [\"All Classes\"],\n  \"per_section_files\" : []\n}\n");
        File.WriteAllText(Path.Combine(section, "index.md"), "# Section 1\n");
        File.WriteAllText(Path.Combine(Folder, Workspace.MarkerLauncher), "");
        File.WriteAllText(Path.Combine(Folder, "deploy.ps1"), "# stub");
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        _scheduler.Dispose();
        TaskScheduling.ForgetTheList();
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private UndoForThisProcess List() => new(ListFolder, _undoTrail.Add);

    private UndoActionStep Step(UndoForThisProcess list, string madeBy, string action) =>
        new(new UndoStepMaker(madeBy, action), Folder, "ICS3U", 1, undo: list);

    private string? Set(UndoForThisProcess list, DateTime when) =>
        TaskScheduling.ScheduleDeployAsAStep(Folder, "ICS3U", 1, when, Promised, Step(list, "sheet", "scheduleDeploy"));

    private string? Cancel(UndoForThisProcess list) =>
        TaskScheduling.CancelScheduledDeployAsAStep(Folder, "ICS3U", 1, Step(list, "menu", "cancelScheduledDeploy"));

    private List<JsonObject> Steps() => WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder);

    private static JsonObject TheOp(JsonObject begin)
    {
        JsonArray ops = begin["step"]!["ops"]!.AsArray();
        return Assert.Single(ops)!.AsObject();
    }

    private bool IsSet() => _scheduler.Tasks.ContainsKey(TaskName);

    private static DateTime Ahead(int days) => DateTime.Now.Date.AddDays(days).AddHours(6).AddMinutes(30);

    /// <summary>1. A set is one step from not set to the new task; Undo takes it away, Redo sets it again.</summary>
    [Fact]
    public void SettingADeployForLaterIsOneStepThatUndoCancelsAndRedoSetsAgain()
    {
        UndoForThisProcess list = List();

        Assert.Null(Set(list, Ahead(2)));

        JsonObject begin = Assert.Single(Steps());
        JsonObject step = begin["step"]!.AsObject();
        Assert.Equal("scheduleDeploy", (string?)step["action"]!["key"]);
        Assert.Equal("sheet", (string?)step["madeBy"]);
        Assert.Equal("section", (string?)step["holds"]);
        Assert.Equal(1, (int?)step["section"]);
        JsonObject op = TheOp(begin);
        Assert.Equal("external", (string?)op["kind"]);
        Assert.Equal(Target, (string?)op["target"]);
        Assert.Null(op["before"]);
        Assert.NotNull(op["after"]);
        Assert.True(IsSet());
        Assert.True(File.Exists(JobFile));

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.False(IsSet());
        Assert.False(File.Exists(JobFile));

        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        Assert.True(IsSet());
        Assert.True(File.Exists(JobFile));
    }

    /// <summary>2. A cancel is one step from the task to not set; Undo sets it again while its moment is ahead.</summary>
    [Fact]
    public void CancellingIsOneStepThatUndoSetsAgainWhileItsMomentIsAhead()
    {
        UndoForThisProcess list = List();
        Assert.Null(Set(list, Ahead(2)));
        string job = File.ReadAllText(JobFile);

        Assert.Null(Cancel(list));

        List<JsonObject> steps = Steps();
        Assert.Equal(2, steps.Count);
        Assert.Equal("cancelScheduledDeploy", (string?)steps[1]["step"]!["action"]!["key"]);
        Assert.Equal("menu", (string?)steps[1]["step"]!["madeBy"]);
        JsonObject op = TheOp(steps[1]);
        Assert.Equal(Target, (string?)op["target"]);
        Assert.NotNull(op["before"]);
        Assert.Null(op["after"]);
        Assert.False(IsSet());
        Assert.False(File.Exists(JobFile));

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.True(IsSet());
        Assert.Equal(job, File.ReadAllText(JobFile));
    }

    /// <summary>3. Setting the section again is ONE step from the earlier task; Undo brings the earlier task back.</summary>
    [Fact]
    public void UndoOfAReplaceRestoresTheEarlierTask()
    {
        UndoForThisProcess list = List();
        Assert.Null(Set(list, Ahead(2)));
        string earlier = File.ReadAllText(JobFile);

        Assert.Null(Set(list, Ahead(3)));

        List<JsonObject> steps = Steps();
        Assert.Equal(2, steps.Count);
        JsonObject op = TheOp(steps[1]);
        Assert.NotNull(op["before"]);
        Assert.NotNull(op["after"]);
        Assert.NotEqual(earlier, File.ReadAllText(JobFile));

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.True(IsSet());
        Assert.Equal(earlier, File.ReadAllText(JobFile));
    }

    /// <summary>4. Undo of a cancel after the moment leaves the task apart and names it; it is never set again.</summary>
    [Fact]
    public void UndoAfterTheMomentLeavesTheTaskApartAndSaysSo()
    {
        UndoForThisProcess list = List();
        string name = _scheduler.AddNew(Folder, "ICS3U", 1, DateTimeOffset.Now.AddMinutes(-5));
        _scheduler.Definitions[name] = "<Task><Actions><Exec><Command>" + TaskScheduling.RunnerExecutableForTests + "</Command></Exec></Actions></Task>";
        TaskScheduling.ForgetTheList();

        Assert.Null(Cancel(list));
        Assert.Single(Steps());
        Assert.False(IsSet());

        UndoOutcome undone = list.Door().Undo();
        Assert.Equal(UndoOutcomeKind.Undone, undone.Kind);
        Assert.Equal(new[] { Target }, undone.LeftApart);
        Assert.False(IsSet());
    }

    /// <summary>5. The assistant window's set and cancel (plantoir-mcp, the same tools the outside assistants use) are the same steps.</summary>
    [Fact]
    public void TheAssistantsSetAndCancelAreTheSameSteps()
    {
        UndoForThisProcess list = List();
        var tools = new PlantoirTools(new AssistWorkspace(Folder, new FakeLauncher()) { Surface = AssistSurface.LocalWindow, UndoList = list });

        string said = tools.ScheduleDeploy("ICS3U", 1, Ahead(2).ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture)).Summary();
        Assert.True(IsSet(), said);
        tools.CancelScheduledDeploy("ICS3U", 1);
        Assert.False(IsSet());

        List<JsonObject> steps = Steps();
        Assert.Equal(2, steps.Count);
        Assert.Equal("scheduleDeploy", (string?)steps[0]["step"]!["action"]!["key"]);
        Assert.Equal("cancelScheduledDeploy", (string?)steps[1]["step"]!["action"]!["key"]);
        Assert.StartsWith("builtInAssistant:", (string?)steps[0]["step"]!["madeBy"]);
        Assert.Equal(Target, (string?)TheOp(steps[0])["target"]);
        Assert.Equal(Target, (string?)TheOp(steps[1])["target"]);
    }

    /// <summary>
    /// 6. Task Scheduler accepting the reading, then refusing the real
    /// registration at the op's write: no step, no job file, no task (the
    /// reading one included), and Task Scheduler's words, as today.
    /// </summary>
    [Fact]
    public void ATaskSchedulerRefusalRecordsNothingAndChangesNothing()
    {
        UndoForThisProcess list = List();
        _scheduler.RefusesToCreate.Add(TaskName);

        string? problem = Set(list, Ahead(2));

        Assert.NotNull(problem);
        Assert.Contains("Windows would not accept the scheduled task: ERROR: Access is denied.", problem);
        Assert.Equal(2, _scheduler.Created.Count);   // the reading, then the real task: the refusal came at the op's write
        Assert.Empty(Steps());
        Assert.False(IsSet());
        Assert.Empty(_scheduler.Tasks);   // the reading task gone too
        Assert.False(File.Exists(JobFile));
        Assert.Empty(Directory.GetFiles(_scheduler.Directory));
    }

    /// <summary>6b. Task Scheduler refusing the reading itself: nothing written, the same words.</summary>
    [Fact]
    public void ATaskSchedulerRefusalAtTheReadingRecordsNothing()
    {
        UndoForThisProcess list = List();
        _scheduler.CreatingFails = true;

        string? problem = Set(list, Ahead(2));

        Assert.NotNull(problem);
        Assert.Contains("Windows would not accept the scheduled task: ERROR: Access is denied.", problem);
        Assert.Single(_scheduler.Created);
        Assert.Empty(Steps());
        Assert.Empty(_scheduler.Tasks);
        Assert.False(File.Exists(JobFile));
    }

    /// <summary>7. The sidebar and the tools set and cancel only as a step (source text, the mac's must-fail row 9).</summary>
    [Fact]
    public void TheSidebarAndTheToolsSetAndCancelOnlyAsAStep()
    {
        string app = Path.Combine(ContractLoader.RepositoryRoot, "windows-app");
        foreach (string file in new[] { Path.Combine(app, "Plantoir", "Views", "SidebarPane.xaml.cs"), Path.Combine(app, "Plantoir.Mcp", "PlantoirTools.cs") })
        {
            string source = File.ReadAllText(file);
            Assert.DoesNotContain("TaskScheduling.Schedule(", source);
            Assert.DoesNotContain("TaskScheduling.Cancel(", source);
            Assert.Contains("ScheduleDeployAsAStep(", source);
            Assert.Contains("CancelScheduledDeployAsAStep(", source);
        }
    }

    /// <summary>
    /// #525, ruling 143: moved by Change Deploy Time… the step is that
    /// action's, one Undo puts the earlier job back, and only the dialog
    /// opened by that command says so (source text): an assistant's set stays
    /// Schedule Deploy, replacing or not.
    /// </summary>
    [Fact]
    public void ADeployMovedByChangeDeployTimeIsThatStep()
    {
        Assert.Equal("scheduleDeploy", TaskScheduling.SetActionKey);
        Assert.Equal("changeDeployTime", TaskScheduling.ChangeActionKey);
        string app = Path.Combine(ContractLoader.RepositoryRoot, "windows-app");
        string sidebar = File.ReadAllText(Path.Combine(app, "Plantoir", "Views", "SidebarPane.xaml.cs"));
        Assert.Contains("actionKey: existing is null ? TaskScheduling.SetActionKey : TaskScheduling.ChangeActionKey)", sidebar);
        Assert.Contains("AskWhenToDeploy(course, number, existing: when)", sidebar);
        Assert.Contains("AskWhenToDeploy(course, changing, existing: setFor)", File.ReadAllText(Path.Combine(app, "Plantoir", "Views", "SidebarPane.Menus.cs")));
        Assert.Contains("NewUndoStep(\"scheduleDeploy\", courseCode, section)", File.ReadAllText(Path.Combine(app, "Plantoir.Core", "Assist", "AssistWorkspace.cs")));
    }

    /// <summary>8. The task's own tidy after it runs is not a step (its step is D6's): source text.</summary>
    [Fact]
    public void TheTidyAfterARunIsNotAStep()
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Core", "Assist", "ScheduledRun.cs"));
        Assert.Contains("TaskScheduling.Cancel(new TaskScheduling.ScheduledTask(", source);
        Assert.DoesNotContain("AsAStep(", source);
    }

    /// <summary>
    /// Task Scheduler's own form of a definition (#949 S6b), as VM A gave it
    /// back on 2026-12-18: its RegistrationInfo naming the task first, the
    /// rest re-laid. A fixed point: what it gives back, registered again, is
    /// given back unchanged.
    /// </summary>
    internal static string AsTaskSchedulerGivesItBack(string name, string written)
    {
        string body = System.Text.RegularExpressions.Regex.Replace(written, "\r\n  <RegistrationInfo>.*?</RegistrationInfo>", "",
            System.Text.RegularExpressions.RegexOptions.Singleline);
        int open = body.IndexOf("<Task ", StringComparison.Ordinal);
        int close = body.IndexOf('>', open) + 1;
        return body[..close] + "\r\n  <RegistrationInfo><URI>\\" + name + "</URI></RegistrationInfo>" + body[close..];
    }

    /// <summary>9. Task Scheduler gives back its own form of the definition: Undo of a set, and Redo, still go ahead (not changed since).</summary>
    [Fact]
    public void ASetThatTaskSchedulerRewritesIsStillUndoneAndRedone()
    {
        _scheduler.Normalises = AsTaskSchedulerGivesItBack;
        UndoForThisProcess list = List();

        Assert.Null(Set(list, Ahead(2)));
        Assert.True(IsSet());

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.False(IsSet());
        Assert.False(File.Exists(JobFile));

        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        Assert.True(IsSet());
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.False(IsSet());
        Assert.Empty(_scheduler.Tasks);   // nothing else left registered along the way
    }

    private static string TokenIn(string definition)
    {
        var token = System.Text.RegularExpressions.Regex.Match(definition, TaskScheduling.TokenArgument + " ([0-9a-f]{32})");
        Assert.True(token.Success, "the definition carries a token");
        return token.Groups[1].Value;
    }

    /// <summary>
    /// 10. The reading task carries a throwaway token of its own, never the
    /// job's (ruling 8): left behind, its run is refused at the token check.
    /// The recorded after, and the task the op's write registers, carry the
    /// job's token.
    /// </summary>
    [Fact]
    public void TheReadingTaskCarriesATokenThatCannotDeploy()
    {
        _scheduler.Normalises = AsTaskSchedulerGivesItBack;
        UndoForThisProcess list = List();

        Assert.Null(Set(list, Ahead(2)));

        string jobToken = ScheduledRun.ReadJob(JobFile)!.Token;
        Assert.Equal(2, _scheduler.CreatedXml.Count);
        Assert.NotEqual(jobToken, TokenIn(_scheduler.CreatedXml[0]));   // the reading's
        Assert.Equal(jobToken, TokenIn(_scheduler.CreatedXml[1]));      // the real task's
        Assert.Equal(jobToken, TokenIn(_scheduler.Definitions[TaskName]));
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);   // the after is still what stands
    }

    /// <summary>
    /// 11. A reading task that will not be removed: the set goes on (its
    /// throwaway token cannot deploy) and the support log says it is left.
    /// </summary>
    [Fact]
    public void AReadingTaskThatCannotBeRemovedIsSaidInTheSupportLog()
    {
        _scheduler.RefusesToDeleteStartingWith = TaskScheduling.NamePrefix + "reading ";
        UndoForThisProcess list = List();

        Assert.Null(Set(list, Ahead(2)));
        Assert.True(IsSet());

        string left = Assert.Single(_scheduler.Tasks.Keys, name => name != TaskName);
        Assert.StartsWith(TaskScheduling.NamePrefix + "reading ", left);
        Assert.NotEqual(ScheduledRun.ReadJob(JobFile)!.Token, TokenIn(_scheduler.CreatedXml[0]));
        string trail = File.ReadAllText(TrailFile);
        Assert.Contains("met an error removing", trail);   // the general "action met an error" line (#1083)
        Assert.Contains(left, trail);
        Assert.Contains("ERROR: Access is denied.", trail);
        _scheduler.Tasks.Remove(left);
    }

    /// <summary>
    /// 12. Round 38 number 5 (2026-12-18): Task Scheduler turning the removal
    /// down says "Windows would not remove the scheduled task: …"; the task stays.
    /// </summary>
    [Fact]
    public void ARemovalTaskSchedulerRefusesSaysWindowsWouldNotRemoveIt()
    {
        UndoForThisProcess list = List();
        Assert.Null(Set(list, Ahead(2)));
        _scheduler.RefusesToDelete.Add(TaskName);

        string? problem = TaskScheduling.CancelScheduledDeployAsAStep(Folder, "ICS3U", 1,
            Step(list, "menu", "cancelScheduledDeploy"), out bool byTaskScheduler);

        Assert.NotNull(problem);
        Assert.True(byTaskScheduler, "Task Scheduler's refusal was not told as Task Scheduler's: " + problem);
        Assert.Equal("Windows would not remove the scheduled task: " + problem, TaskScheduling.RemovalRefusedSentence(problem!, byTaskScheduler));
        Assert.True(IsSet());
        _scheduler.RefusesToDelete.Remove(TaskName);
    }

    /// <summary>
    /// 13. Round 38 number 5: a removal Plantoir's own Undo list turns down
    /// (here its list cannot be written) opens with the Mac's words, "The
    /// scheduled deploy could not be removed: …", never blaming Windows.
    /// </summary>
    [Fact]
    public void ARemovalTheUndoListRefusesSaysTheMacsWords()
    {
        Assert.Null(Set(List(), Ahead(2)));
        string blocked = Path.Combine(_root, "blocked");
        File.WriteAllText(blocked, "not a folder");
        var unwritable = new UndoForThisProcess(Path.Combine(blocked, "undo"), _undoTrail.Add);

        string? problem = TaskScheduling.CancelScheduledDeployAsAStep(Folder, "ICS3U", 1,
            Step(unwritable, "menu", "cancelScheduledDeploy"), out bool byTaskScheduler);

        Assert.NotNull(problem);
        Assert.False(byTaskScheduler, "the Undo list's refusal was told as Task Scheduler's: " + problem);
        string said = TaskScheduling.RemovalRefusedSentence(problem!, byTaskScheduler);
        Assert.StartsWith("The scheduled deploy could not be removed: ", said);
        Assert.DoesNotContain("Windows would not remove", said);
    }

    /// <summary>14. The sidebar's alert says each refusal in its own words (source text).</summary>
    [Fact]
    public void TheSidebarSaysWhoseRefusalItWas()
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SidebarPane.xaml.cs"));
        Assert.Contains("TaskScheduling.RemovalRefusedSentence(problem, byTaskScheduler)", source);
        Assert.DoesNotContain("$\"Windows would not remove the scheduled task: {problem}\"", source);
    }
}
