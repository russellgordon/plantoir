using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #899 W8b-19a2 (the mac's U4b2-6): while a Rename folder holds a course,
/// every act on that course is refused at its click, before anything is asked
/// or written, with <c>undo.wording.renameFolderUnderWay</c>, through ONE
/// refusal function (<see cref="CourseActivity.FolderRenameRefusal"/>); and
/// the contract row <c>backups.restoreWholeCourse.refusalCases</c> "a Rename
/// folder of the course is under way…" is replayed by name.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class FolderRenameRefusalTests : IDisposable
{
    // MARK: - Stored properties

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-folder-rename-refusal-");

    private const string RowName = "a Rename folder of the course is under way in a window, planning or swapping";

    /// <summary>
    /// Every entry point whose refusal is decided in a view: the file, the
    /// method's opening, the call it must make, and the first thing the act
    /// asks or writes, which the call must come before.
    /// </summary>
    private static readonly (string File, string Method, string Call, string Before)[] EntryPoints =
    [
        ("Plantoir/Views/CourseSettingsView.xaml.cs", "private async void Save_Click(", One, "SaveCourseSettings("),
        ("Plantoir/Views/SidebarPane.xaml.cs", "public async Task OpenRenameCourseDialog(", One, "IsPreviewingOrPublishing("),
        ("Plantoir/Views/SidebarPane.xaml.cs", "public async Task OpenAddSectionDialog(", One, "IsPreviewingOrPublishing("),
        ("Plantoir/Views/SidebarPane.xaml.cs", "private async Task ConfirmRemove(", One, "new ContentDialog"),
        ("Plantoir/Views/SidebarPane.xaml.cs", "AskWhichRestore(BackupItem item)", "CourseRestorer.WholeCourseRefusalFactsNow(", "new ContentDialog"),
        ("Plantoir/Views/SidebarPane.xaml.cs", "private async Task RestoreOneSection(", One, "IsPreviewingOrPublishing("),
        ("Plantoir/Views/SidebarPane.xaml.cs", "public async void ConfirmRestore(ArchivedItem item)", One, "new ContentDialog"),
        ("Plantoir/Views/SidebarPane.xaml.cs", "private async void AskWhenToDeploy(", One, "new CalendarDatePicker"),
        ("Plantoir/Views/SectionDetailView.xaml.cs", "private async Task PressPreviewAsync(", One, "AnotherProgramStandsInTheWay("),
        ("Plantoir/Views/SectionDetailView.xaml.cs", "private async Task<string?> DeployAsync(", One, "AnotherProgramStandsInTheWay("),
        ("Plantoir/Views/SectionDetailView.xaml.cs", "public async Task<string?> RebuildPreviewAsync(", One, "StopPreviewIfRunningAsync("),
        ("Plantoir/Views/SectionDetailView.xaml.cs", "private async void RunTheAutomatedStart(", One, "StopPreview();"),
        ("Plantoir/Views/SectionDetailView.xaml.cs", "private SiteHealthRepair.Outcome? WhyTheRepairCannotBePreviewedNow(", One, "WorkLease.InTheWay("),
        ("Plantoir/Views/SectionDetailView.xaml.cs", "private async Task PreviewAgainAfterRepairAsync(", "WhyTheRepairCannotBePreviewedNow(", "PreviewAgainPresses.CarryOutAsync("),
        ("Plantoir/Views/SectionDetailView.xaml.cs", "private void StartPreviewAgainAfterTheStop(", "WhyTheRepairCannotBePreviewedNow(", "StartAutomatedPreview("),
        ("Plantoir/Views/CourseSettingsView.xaml.cs", "private async void PreviewAgain_Click(", One, "StopPreviewForAsync("),
        // W8b-19a4b (Russell, 2026-12-06, #899 ruling 1): Copy a Page INTO the
        // course refuses at its press, before the plan, and again just before
        // the write (a rename may have begun in another window meanwhile);
        // Rename Unit Word at its sheet's Rename press, before the deploy check.
        ("Plantoir/Views/CopyAPageDialog.cs", "private async Task PrimaryPressed(", One, "CoursePageCopy.MakePlan("),
        ("Plantoir/Views/CopyAPageDialog.cs", "private async Task CopyNow(", One, "Task.Run("),
        ("Plantoir/Views/CopyAPageDialog.cs", "private async Task CopyNow(", One, "CourseActivity.IsPublishing("),
        ("Plantoir/Views/CourseSettingsView.xaml.cs", "private async Task OpenRenameUnitWordDialog(", One, "CourseActivity.IsPreviewing("),
        // W8b-19a4c (the same ruling): the Links checklist offer before the
        // dialog (nothing offered or noted) and again after the answer
        // (EachDeployQuestionHasItsOwnRenameQuestionJustBeforeIt); Get
        // Ready's Go before the deploy check and the write; Get Ready's Undo
        // before the deploy check and again after the sheet's answer
        // (GetReadysUndoAsksTheRenameAgainAfterTheSheetsAnswer).
        (LinksFile, LinksOffer, One, "CourseActivity.IsPublishing("),
        (LinksFile, LinksOffer, One, "AssistWorkspace.NoteOffered("),
        (LinksFile, LinksOffer, One, "await show("),
        // #1079: Publish runs in its own press with the sheet up; the rename is asked
        // again there, before the deploy check and the publish.
        (LinksFile, LinksPress, One, "CourseActivity.IsPublishing("),
        (LinksFile, LinksPress, One, ".PublishAndRemember("),
        (GetReadyFile, GetReadysGo, One, "CourseActivity.IsPublishing("),
        (GetReadyFile, GetReadysGo, One, "workspace.PrepareForStartOfYear("),
        (GetReadyFile, GetReadysUndo, One, "CourseActivity.IsPublishing("),
        (GetReadyFile, GetReadysUndo, One, "AssistWorkspace.UndoStartOfYear("),
    ];

    private const string LinksFile = "Plantoir/Views/LinksChecklistDialog.cs";
    private const string LinksOffer = "public static async Task<string?> OfferAsync(";
    private const string LinksPress = "private static async Task<string> PressPublish(";
    private const string GetReadyFile = "Plantoir/Views/StartOfYearDialog.cs";
    private const string GetReadysGo = "private static string? Go(";
    private const string GetReadysUndo = "public static async Task<string?> UndoAsync(";

    /// <summary>
    /// Methods that ask whether a course is busy (or reach a preview or a
    /// deploy through #473's check) but are not an entry point above: each
    /// says where its refusal is decided instead, so a new method that asks
    /// is listed on purpose or goes red. Keyed by file name and method name.
    /// </summary>
    private static readonly (string File, string Method, string Why)[] NotEntryPoints =
    [
        ("MainWindow.Menus.cs", "SituationFor", "greys the menus (19b), refuses nothing"),
        ("MainWindow.Verbs.cs", "MenuRunner", "wires the runner's delegates; the start refuses in RebuildPreviewAsync"),
        ("MainWindow.Verbs.cs", "RebuildPreviewFor", "reaches RebuildPreviewAsync, which refuses before its stop"),
        ("MainWindow.xaml.cs", "ShowPreviewFor", "reaches StartPreviewIfIdle, then RunTheAutomatedStart, which refuses"),
        ("MainWindow.xaml.cs", "DeployFor", "reaches Deploy_Click, then DeployAsync, which refuses"),
        ("MainWindow.xaml.cs", "DeployForAsync", "reaches DeployAsync, which refuses"),
        ("MainWindow.xaml.cs", "RefusedWhileTheFolderIsGettingReady", "#473's check itself"),
        ("SectionDetailView.xaml.cs", "RefusedWhileThisSectionDeploys", "#386's check itself"),
        ("SectionDetailView.xaml.cs", "RaiseTheProblemsAlertIfDueAsync", "decides whether Preview Again is offered; the press refuses"),
        ("SectionDetailView.xaml.cs", "RepairFromTheProblemsTabAsync", "decides whether Preview Again is offered; the press refuses"),
        ("AssistWindow.xaml.cs", "Begin", "the assistant's (19a3)"),
        ("StartOfYearDialog.cs", "OfferAsync", "Restore Course's press refuses in StartOfYearRestoreOffer"),
    ];

    private const string One = "CourseActivity.FolderRenameRefusal(";

    /// <summary>
    /// A member's opening line, and its own name: the name is the last word
    /// before the declaration's first <c>(</c> or <c>=&gt;</c>, so an
    /// expression-bodied member such as <c>private bool X =&gt; Foo(</c> is
    /// named X, never Foo (19a2 review 2, LOW 2). A tuple return type's
    /// parentheses are stepped over as a whole.
    /// </summary>
    private static readonly Regex MemberHeader = new(@"^    (?:private|public|internal|protected)(?:[^\n(=]|\([^)\n]*\))*?\s(?<name>\w+)(?:<[^>\n]*>)?\s*(?:\(|=>)", RegexOptions.Multiline);

    // MARK: - Computed properties

    private string Folder => Path.Combine(_root, "wf");
    private string CourseFolder => Path.Combine(Folder, "courses", "ICS3U");

    private static string WindowsApp => Path.Combine(ContractLoader.RepositoryRoot, "windows-app");

    private static string Sentence(string course) =>
        ContractLoader.LoadJson("shared-rules.json")["undo"]!["wording"]!["renameFolderUnderWay"]!.ToString().Replace("{course}", course);

    // MARK: - Initializer

    public FolderRenameRefusalTests()
    {
        CourseActivity.Reset();
        CourseRestorer.WhileRestoringTheWholeCourse = null;
        Directory.CreateDirectory(CourseFolder);
        File.WriteAllText(Path.Combine(Folder, Workspace.MarkerLauncher), "");
        File.WriteAllText(Path.Combine(CourseFolder, "course_config.json"), "{\"course_code\":\"ICS3U\",\"section_numbers\":[1]}");
    }

    // MARK: - Functions

    public void Dispose()
    {
        CourseActivity.Reset();
        CourseRestorer.WhileRestoringTheWholeCourse = null;
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private SortedDictionary<string, string?> Tree()
    {
        var tree = new SortedDictionary<string, string?>(StringComparer.Ordinal);
        foreach (string entry in Directory.EnumerateFileSystemEntries(Folder, "*", SearchOption.AllDirectories))
            tree[Path.GetRelativePath(Folder, entry)] = Directory.Exists(entry) ? null : Convert.ToBase64String(File.ReadAllBytes(entry));
        return tree;
    }

    // 1. The one refusal function.

    [Fact]
    public void TheOneRefusalSaysTheContractsSentenceWhileAClaimHoldsAndNothingOnceItEnds()
    {
        Assert.Null(CourseActivity.FolderRenameRefusal(Folder, "ICS3U"));
        var claim = CourseActivity.BeginFolderRename(Folder, "ICS3U")!;

        Assert.Equal(Sentence("ICS3U"), CourseActivity.FolderRenameRefusal(Folder, "ICS3U"));
        Assert.Null(CourseActivity.FolderRenameRefusal(Folder, "MPM2D"));
        Assert.Null(CourseActivity.FolderRenameRefusal(Path.Combine(_root, "other"), "ICS3U"));

        claim.Dispose();
        Assert.Null(CourseActivity.FolderRenameRefusal(Folder, "ICS3U"));
    }

    public static TheoryData<string> Endings => new() { "finished", "refused", "cancelled", "unexpected" };

    [Theory]
    [MemberData(nameof(Endings))]
    public async Task TheOneRefusalIsNullAfterEachOfTheRenamesEndings(string ending)
    {
        string? during = null;
        try
        {
            await SpecialFolderRenamer.RenameHoldingTheCourse(Folder, "ICS3U", _ =>
            {
                during = CourseActivity.FolderRenameRefusal(Folder, "ICS3U");
                return ending switch
                {
                    "finished" => Task.FromResult<RenameOutcome>(null!),
                    "refused" => throw new SpecialFolderRenamer.RenameException("refused"),
                    "cancelled" => throw new OperationCanceledException(),
                    _ => throw new InvalidOperationException("unexpected"),
                };
            });
        }
        catch (Exception) when (ending != "finished") { }

        Assert.Equal(Sentence("ICS3U"), during);
        Assert.Null(CourseActivity.FolderRenameRefusal(Folder, "ICS3U"));
    }

    // 2. The whole-course restore: the contract row replayed by name, and the run refused, writing nothing.

    [Fact]
    public void TheRefusalCasesRowForARenameUnderWayIsReplayedByName()
    {
        var rows = ContractLoader.LoadJson("course-management.json")["backups"]!["restoreWholeCourse"]!["refusalCases"]!.AsArray();
        var matching = new List<JsonNode>();
        foreach (var row in rows)
            if (row!["name"]!.ToString().StartsWith(RowName, StringComparison.Ordinal)) matching.Add(row);
        var only = Assert.Single(matching);
        var facts = only["facts"]!;

        var replayed = new CourseRestorer.WholeCourseRefusalFacts(
            FolderRenameUnderWay: facts["folderRenameUnderWay"]?.GetValue<bool>() ?? false,
            BusyHere: facts["busyHere"]?.GetValue<bool>() ?? false,
            RevisingAssistant: facts["revisingAssistant"] is not null);

        Assert.Equal(only["refusal"]!.ToString(), CourseRestorer.ContractNameOf(CourseRestorer.FirstWholeCourseRefusal(replayed)));
    }

    [Fact]
    public void WhileAClaimHoldsTheWholeCourseRestoresFirstRefusalIsTheRenameSaidWithItsSentence()
    {
        Assert.False(CourseRestorer.WholeCourseRefusalFactsNow(Folder, "ICS3U").FolderRenameUnderWay);
        using var claim = CourseActivity.BeginFolderRename(Folder, "ICS3U")!;

        var facts = CourseRestorer.WholeCourseRefusalFactsNow(Folder, "ICS3U");
        Assert.True(facts.FolderRenameUnderWay);
        Assert.Equal(CourseRestorer.WholeCourseRefusal.FolderRenameUnderWay, CourseRestorer.FirstWholeCourseRefusal(facts));
    }

    [Fact]
    public void TheWholeCourseRestoreRunIsRefusedWithTheSentenceAndWritesNothingWhileARenameHolds()
    {
        // The restore takes its build lease first (sequence 1, 873-6a): the lease folder is the working folder's own.
        Directory.CreateDirectory(Path.Combine(Folder, "courses", ".internal", "activity"));
        var before = Tree();
        using var claim = CourseActivity.BeginFolderRename(Folder, "ICS3U")!;
        var missing = new BackupItem("ICS3U", DateTime.Now, Path.Combine(_root, "no such backup.zip"));

        var refused = Assert.Throws<CourseRestorer.RestoreException>(
            () => CourseRestorer.RestoreWholeCourse(missing, null, Workspace.CoursesDirectory(Folder)).GetAwaiter().GetResult());

        Assert.Equal(Sentence("ICS3U"), refused.Message);
        Assert.Equal(before, Tree());
        Assert.False(CourseActivity.CourseIsBeingRestored(Folder, "ICS3U"), "the restore's own claim is given back");
    }

    // 3. Get Ready's Restore Course: refused in the press's own turn, the offer staying open.

    [Fact]
    public void RestoreCoursesPressIsHeldBackWhileARenameHoldsAndTheOfferStaysOpen()
    {
        var backup = new BackupItem("ICS3U", DateTime.Now, Path.Combine(_root, "ICS3U.zip"));
        var offer = new StartOfYearRestoreOffer(new StartOfYearStoppedPartWay(1, "ICS3U", backup, 0), () => false, Folder);
        var claim = CourseActivity.BeginFolderRename(Folder, "ICS3U")!;

        Assert.Equal(RestoreCoursePress.HeldBackByARename, offer.RestoreCourseIsPressed());
        Assert.Equal(Sentence("ICS3U"), offer.HeldBackSentence);

        claim.Dispose();
        Assert.Equal(RestoreCoursePress.Closes, offer.RestoreCourseIsPressed());
    }

    // 4. The acts whose refusal is decided in a view: each asks the one function first.

    [Fact]
    public void EveryEntryPointAsksTheOneRefusalBeforeItAsksOrWrites()
    {
        foreach (var (file, method, call, before) in EntryPoints)
        {
            string body = MethodBody(File.ReadAllText(Path.Combine(WindowsApp, file)), method, file);
            int asked = body.IndexOf(call, StringComparison.Ordinal);
            int acts = body.IndexOf(before, StringComparison.Ordinal);
            Assert.True(asked >= 0, $"{method} in {file} does not call {call}");
            Assert.True(acts >= 0, $"{method} in {file} no longer holds {before}: update this table");
            Assert.True(asked < acts, $"{method} in {file} calls {call} only after {before}");
        }
    }

    [Fact]
    public void EveryViewMethodThatRefusesForABusyCourseIsAnEntryPointAbove()
    {
        // Widened after review 1 (LOW 1): every busy check a view or the main
        // window makes, #473's and #386's included, since every way into a
        // preview or a deploy asks #473's; and the owner is matched by its
        // method NAME (the old test compared header text, and a header with
        // a tuple return type never matched its entry).
        var busyCall = new Regex(@"(?<![A-Za-z])(?:CourseActivity\.(?:IsPreviewingOrPublishing|AssistHoldRefusal|IsPublishing|IsPublishingSection)|RefusedWhileThisSectionDeploys|RefusedWhileTheFolderIsGettingReady|WhyTheRepairCannotBePreviewedNow)\(");
        var header = MemberHeader;
        var paths = new List<string>();
        paths.AddRange(Directory.EnumerateFiles(Path.Combine(WindowsApp, "Plantoir", "Views"), "*.cs"));
        paths.AddRange(Directory.EnumerateFiles(Path.Combine(WindowsApp, "Plantoir"), "*.cs"));
        int found = 0;
        foreach (string path in paths)
        {
            string text = File.ReadAllText(path);
            string fileName = Path.GetFileName(path);
            foreach (Match call in busyCall.Matches(text))
            {
                Match? owner = null;
                foreach (Match candidate in header.Matches(text))
                    if (candidate.Index < call.Index) owner = candidate;
                Assert.NotNull(owner);
                string name = owner!.Groups["name"].Value;
                bool listed = false;
                foreach (var entry in EntryPoints)
                    if (fileName == Path.GetFileName(entry.File) && NameOf(entry.Method) == name) listed = true;
                foreach (var other in NotEntryPoints)
                    if (fileName == other.File && other.Method == name) listed = true;
                Assert.True(listed, $"{fileName}: {name} refuses for a busy course but is neither an entry point here nor listed as not one");
                found++;
            }
        }
        Assert.True(found >= 30, $"only {found} busy checks found: the scan has lost its files");
    }

    // 5. Review 1's MEDIUM 1: the three preview starts that still went ahead.

    [Theory]
    [InlineData("Plantoir/Views/SectionDetailView.xaml.cs", "public async Task<string?> RebuildPreviewAsync(", One, "StopPreviewIfRunningAsync(", "StartAutomatedPreview(")]
    [InlineData("Plantoir/Views/CourseSettingsView.xaml.cs", "private async void PreviewAgain_Click(", One, "StopPreviewForAsync(", "ShowPreviewFor(")]
    [InlineData("Plantoir/Views/SectionDetailView.xaml.cs", "private async Task PreviewAgainAfterRepairAsync(", "WhyTheRepairCannotBePreviewedNow(", "PreviewAgainPresses.CarryOutAsync(", "PreviewAgainPresses.CarryOutAsync(")]
    public void APreviewStartAsksTheOneRefusalBeforeAnythingIsStoppedOrStarted(string file, string method, string call, string stop, string start)
    {
        string body = MethodBody(File.ReadAllText(Path.Combine(WindowsApp, file)), method, file);
        int asked = body.IndexOf(call, StringComparison.Ordinal);
        int stopped = body.IndexOf(stop, StringComparison.Ordinal);
        int started = body.IndexOf(start, StringComparison.Ordinal);
        Assert.True(asked >= 0, $"{method} does not ask {call}");
        Assert.True(stopped > asked, $"{method} stops a preview before it asks {call}");
        Assert.True(started > asked, $"{method} starts a preview before it asks {call}");
        if (call != One)
        {
            // The repair's question asks the one function first of all.
            string why = MethodBody(File.ReadAllText(Path.Combine(WindowsApp, file)), "private SiteHealthRepair.Outcome? " + call, file);
            int renaming = why.IndexOf(One, StringComparison.Ordinal);
            Assert.True(renaming >= 0, $"{call} does not ask {One}");
            Assert.True(renaming < why.IndexOf("WorkLease.InTheWay(", StringComparison.Ordinal), $"{call} asks {One} after another program's build");
        }
    }

    // 6. 19a2 review 2, LOW 2: the guard names a member by its own name.

    [Theory]
    [InlineData("    private bool X => Foo(", "X")]
    [InlineData("    private static string? Why(string a) => Bar(a);", "Why")]
    [InlineData("    private async Task<(RestoreChoice Choice, int Section)> AskWhichRestore(BackupItem item)", "AskWhichRestore")]
    [InlineData("    public async Task<string?> RebuildPreviewAsync(", "RebuildPreviewAsync")]
    public void TheGuardNamesAMemberByItsOwnName(string line, string name)
    {
        Match header = MemberHeader.Match(line + "\n");
        Assert.True(header.Success, $"no member header found in {line}");
        Assert.Equal(name, header.Groups["name"].Value);
    }

    // 7. 19a2 review 1, LOW 3: Restore from Backup's whole-course refusal says
    // the sentence the one function returned, never a second spelling of it.

    [Fact]
    public void AskWhichRestoreSaysTheRenameSentenceTheOneFunctionReturned()
    {
        const string file = "Plantoir/Views/SidebarPane.xaml.cs";
        string body = MethodBody(File.ReadAllText(Path.Combine(WindowsApp, file)), "AskWhichRestore(BackupItem item)", file);
        Assert.DoesNotContain("CourseActivity.FolderRenameIsUnderWay(", body);
        // Since 7b (08ba8eb9c) the refusal is a switch expression: the rename's arm names the refusal, asks the one
        // function in its guard, and says exactly what it returned (renaming), before the busy arm begins.
        int renameCase = body.IndexOf("CourseRestorer.WholeCourseRefusal.FolderRenameUnderWay", StringComparison.Ordinal);
        Assert.True(renameCase >= 0, "AskWhichRestore no longer has the rename case: update this test");
        int nextCase = body.IndexOf("CourseRestorer.WholeCourseRefusal.Busy =>", renameCase, StringComparison.Ordinal);
        Assert.True(nextCase > renameCase, "AskWhichRestore no longer has the busy arm after the rename's: update this test");
        string renameArm = body.Substring(renameCase, nextCase - renameCase);
        Assert.Matches(@"when " + System.Text.RegularExpressions.Regex.Escape(One) + @"folder, item\.CourseCode\) is \{ \} renaming =>\s*\(CourseRestorer\.BusyTitle\(item\.CourseCode\), renaming\),\s*$", renameArm);
    }

    // 6. W8b-19a4c: the Links checklist offer, Get Ready's Go and Undo.

    [Theory]
    [InlineData(LinksFile, LinksOffer)]
    [InlineData(LinksFile, LinksPress)]
    [InlineData(GetReadyFile, GetReadysGo)]
    [InlineData(GetReadyFile, GetReadysUndo)]
    public void EachDeployQuestionHasItsOwnRenameQuestionJustBeforeIt(string file, string method)
    {
        // Every place the act asks whether a deploy is under way, the rename
        // is asked first, at that place: the Links offer asks before the
        // dialog, and its press (#1079) asks again before it publishes.
        string body = MethodBody(File.ReadAllText(Path.Combine(WindowsApp, file)), method, file);
        int previous = 0;
        int deploy = body.IndexOf("CourseActivity.IsPublishing(", StringComparison.Ordinal);
        Assert.True(deploy >= 0, $"{method} in {file} no longer asks about a deploy: update this test");
        while (deploy >= 0)
        {
            int asked = body.IndexOf(One, previous, StringComparison.Ordinal);
            Assert.True(asked >= 0 && asked < deploy, $"{method} in {file} asks about a deploy at {deploy} with no rename question since {previous}");
            previous = deploy + 1;
            deploy = body.IndexOf("CourseActivity.IsPublishing(", previous, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void GetReadysUndoAsksTheRenameAgainAfterTheSheetsAnswer()
    {
        // A rename may have begun in another window while the sheet was up:
        // asked again between the answer and the put-back, and a refusal
        // ends nothing (the session undo stays).
        string body = MethodBody(File.ReadAllText(Path.Combine(WindowsApp, GetReadyFile)), GetReadysUndo, GetReadyFile);
        int answered = body.IndexOf("await show(", StringComparison.Ordinal);
        int putBack = body.IndexOf("AssistWorkspace.UndoStartOfYear(", StringComparison.Ordinal);
        Assert.True(answered >= 0 && putBack > answered, "the undo sheet's answer or put-back moved: update this test");
        int askedAgain = body.IndexOf(One, answered, StringComparison.Ordinal);
        Assert.True(askedAgain > answered && askedAgain < putBack, "Undo does not ask the rename again between the sheet's answer and the put-back");
        Assert.DoesNotContain("StartOfYearSessionUndo.End(", body.Substring(askedAgain, putBack - askedAgain));
    }

    [Fact]
    public void GetReadysGoRefusedForARenameWritesTheTrailLineWithItsReasonBeforeAnythingIsWritten()
    {
        string body = MethodBody(File.ReadAllText(Path.Combine(WindowsApp, GetReadyFile)), GetReadysGo, GetReadyFile);
        int asked = body.IndexOf(One, StringComparison.Ordinal);
        int line = body.IndexOf("nothing was changed (folderRenameUnderWay)", StringComparison.Ordinal);
        int written = body.IndexOf("workspace.PrepareForStartOfYear(", StringComparison.Ordinal);
        Assert.True(asked >= 0 && line > asked && line < written, "Go's rename refusal does not write its trail line before the write");
        Assert.Contains("ActivityTrail.Event.StartOfYearNotDone", body.Substring(asked, line - asked));
        string reasons = ContractLoader.LoadJson("shared-rules.json")["activityTrail"]!["mustRecord"]!.AsArray()
            .First(row => row!["event"]!.ToString() == "start of the year not done")!["carries"]!.ToString();
        Assert.Contains("folderRenameUnderWay", reasons);
    }

    // 7. 19a2 review 2 LOW 1: the rebuild answers as soon as it is refused.

    [Fact]
    public void RebuildPreviewAnswersTheRenameBeforeTheAlertIsAwaited()
    {
        const string file = "Plantoir/Views/SectionDetailView.xaml.cs";
        string body = MethodBody(File.ReadAllText(Path.Combine(WindowsApp, file)), "public async Task<string?> RebuildPreviewAsync(", file);
        int answered = body.IndexOf("return renaming;", StringComparison.Ordinal);
        Assert.True(answered >= 0, "RebuildPreviewAsync no longer returns the rename sentence");
        Assert.DoesNotContain("await ShowPreviewRefusal(", body.Substring(0, answered));
        Assert.Contains("ShowPreviewRefusal(renaming)", body.Substring(0, answered));
    }

    private static string NameOf(string method)
    {
        string beforeParenthesis = method.Substring(0, method.IndexOf('('));
        int space = beforeParenthesis.LastIndexOf(' ');
        return beforeParenthesis.Substring(space + 1);
    }

    private static string MethodBody(string text, string method, string file)
    {
        int start = text.IndexOf(method, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{method} is not in {file}");
        int end = text.IndexOf("\n    }\n", start, StringComparison.Ordinal);
        if (end < 0) end = text.IndexOf("\n    }\r\n", start, StringComparison.Ordinal);
        Assert.True(end > start, $"{method} in {file} has no end");
        return text.Substring(start, end - start);
    }
}
