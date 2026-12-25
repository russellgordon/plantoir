using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Assist;

/// <summary>
/// The Section menu's nine functions, run for ONE main window (#489, the
/// mac's <c>SectionVerbs</c>, #457 batch B): Publish Pages…, Hide Pages…,
/// Publish Class for a Date…, Rebuild Preview, Add Next
/// Class, Re-date Classes…, Make Room for Classes… — and Class Dates…, which
/// opens the class dates dialog and needs nothing here.
/// </summary>
/// <remarks>
/// <para><b>What runs is the tool's own code.</b> Each item's call is built
/// here, in code — never by a model — and handed to
/// <see cref="AssistToolRunner"/> with <see cref="AssistSurface.Menu"/>, the
/// one entry the in-app assistant's calls go through too. Behind it is a
/// <c>plantoir-mcp</c> started for this window on first use
/// (<c>McpClient.StartForTheMenu</c>), so the reference-course gate and the
/// outside-change hold are the server's request filter, met the same way by
/// every client. A teacher who declined the assistant's download can use
/// every item: nothing on this path asks whether a model exists.</para>
///
/// <para><b>One per window.</b> The server's undo list is this window's Undo
/// Last Change; opening another folder in the window makes a new one, and the
/// old folder's undo list goes with it (Russell's decision 4 on the mac).</para>
///
/// <para><b>Pages by folder and name.</b> <see cref="PageName"/> sends
/// <c>section1/All Classes/Unit 2, Day 3</c> as a JSON ARRAY: every shipped
/// course has five to nine <c>_DUPLICATE ME</c> pages, which a bare name
/// refuses as ambiguous, and a name holding a semicolon would be split in two
/// by a list read from a string.</para>
/// </remarks>
public sealed class SectionVerbs : IAsyncDisposable
{
    private readonly string _folder;
    private readonly Func<CancellationToken, Task<IToolServer?>> _startServer;
    private readonly Func<string, int, IToolServer, AssistToolRunner> _runnerFor;
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);
    private IToolServer? _server;
    private int _running;

    /// <param name="folder">The working folder this window has open.</param>
    /// <param name="startServer">Starts this window's server; null when it could not be started.</param>
    /// <param name="runnerFor">
    /// A runner for one section, its seams wired to the window (the preview,
    /// whether a copy is being saved). Made per call, because the section is.
    /// </param>
    public SectionVerbs(string folder, Func<CancellationToken, Task<IToolServer?>> startServer,
                        Func<string, int, IToolServer, AssistToolRunner> runnerFor)
    {
        _folder = folder;
        _startServer = startServer;
        _runnerFor = runnerFor;
    }

    /// <summary>The working folder this window's functions act on.</summary>
    public string Folder => _folder;

    /// <summary>Whether one of this window's functions is running right now.</summary>
    public bool IsRunning => Volatile.Read(ref _running) > 0;

    /// <summary>Raised when <see cref="IsRunning"/> changes, on whatever thread.</summary>
    public event Action? Changed;

    // ---- The calls, built in code ------------------------------------------------

    /// <summary>
    /// A page's name as the menu sends it: its place in the course, folders
    /// joined by "/", without ".md" — <c>section1/All Classes/Unit 2, Day 3</c>.
    /// </summary>
    public static string PageName(string courseDirectory, string pagePath)
    {
        string relative = Path.GetRelativePath(courseDirectory, pagePath).Replace('\\', '/');
        return relative.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? relative[..^3] : relative;
    }

    private static JsonObject Call(string name, JsonObject arguments) => new()
    {
        ["id"] = "menu-" + Guid.NewGuid().ToString("N"),
        ["type"] = "function",
        ["function"] = new JsonObject
        {
            ["name"] = name,
            ["arguments"] = arguments.ToJsonString(),
        },
    };

    private static JsonObject Place(string course, int section) => new() { ["course"] = course, ["section"] = section };

    private static JsonArray Pages(IEnumerable<string> pages)
    {
        var array = new JsonArray();
        foreach (string page in pages) array.Add(page);
        return array;
    }

    /// <summary><c>plan_publish_pages</c> / <c>publish_pages</c> with the ticked pages, each by folder and name.</summary>
    public static JsonObject PublishPages(string course, int section, IReadOnlyList<string> pages, bool plan)
    {
        var arguments = Place(course, section);
        arguments["pages"] = Pages(pages);
        return Call(plan ? "plan_publish_pages" : "publish_pages", arguments);
    }

    /// <summary><c>plan_unpublish_pages</c> / <c>unpublish_pages</c> with the ticked pages.</summary>
    public static JsonObject HidePages(string course, int section, IReadOnlyList<string> pages, bool plan)
    {
        var arguments = Place(course, section);
        arguments["pages"] = Pages(pages);
        return Call(plan ? "plan_unpublish_pages" : "unpublish_pages", arguments);
    }

    /// <summary><c>plan_publish_class_on</c> / <c>publish_class_on</c> for the chosen day.</summary>
    public static JsonObject PublishClassOn(string course, int section, DateOnly day, bool plan)
    {
        var arguments = Place(course, section);
        arguments["date"] = DateText.Iso(day);
        return Call(plan ? "plan_publish_class_on" : "publish_class_on", arguments);
    }

    /// <summary><c>rebuild_preview</c>: answered by the window, which stops and starts the preview.</summary>
    public static JsonObject RebuildPreview(string course, int section) => Call("rebuild_preview", Place(course, section));

    /// <summary>
    /// Add Class…, as the next class in this unit: <c>add_next_class</c> with
    /// the course and section only, exactly what Add Next Class sent until
    /// #927. The page arrives hidden.
    /// </summary>
    public static JsonObject AddNextClass(string course, int section) => Call("add_next_class", Place(course, section));

    /// <summary>
    /// Add Class…, in a new unit (#927): <c>unit: "next"</c>, the argument the
    /// built-in assistant's "Start a new unit for the next class" phrasing
    /// already sends, so nothing any model is shown moves.
    /// </summary>
    public static JsonObject AddNextClassInANewUnit(string course, int section)
    {
        var arguments = Place(course, section);
        arguments["unit"] = "next";
        return Call("add_next_class", arguments);
    }

    /// <summary>
    /// Add Class…, as a copy of a class (or its plan, #927): the source named
    /// by its FILE inside the course, <c>.md</c> included, in an argument only
    /// the menu's server reads (<see cref="AssistWorkspace.MenuDuplicateArgument"/>).
    /// Never <c>duplicate</c>, the window's title-named argument, which puts
    /// the copy after its source and moves later classes.
    /// </summary>
    public static JsonObject DuplicateAsNextClass(string course, int section, string sourcePath, bool plan)
    {
        var arguments = Place(course, section);
        arguments[AssistWorkspace.MenuDuplicateArgument] = sourcePath;
        return Call(plan ? "plan_add_next_class" : "add_next_class", arguments);
    }

    /// <summary>A page's place inside its course folder, forward slashes, <c>.md</c> kept: what the copy is named by.</summary>
    public static string CoursePath(string courseDirectory, string pagePath) =>
        Path.GetRelativePath(courseDirectory, pagePath).Replace('\\', '/');

    /// <summary>
    /// What Add Class…'s dialog decides its ways from, read when it OPENS
    /// (the mac's <c>SectionVerbs.addClassFacts</c>): the course's naming, the
    /// rename's own judgement made WITHOUT clearing a stale record, and
    /// whether the class folders hold any page but their landing pages.
    /// REJECTED: greying on the rename record FILE alone, which held two ways
    /// greyed for good behind a stale record.
    /// </summary>
    public static SubjectMenuRules.AddClassFacts AddClassFacts(Course course, int section) => new()
    {
        ClassPagesAreNumbered = course.Configuration.Naming.IsNumbered,
        UnitWordRenameUnfinished = UnitWordRenamer.InterruptedRenameTarget(UnitWordRenamer.Facts(course), clearingAStaleRecord: false) is not null,
        HasAClassPage = HasAClassPage(course, section),
    };

    private static bool HasAClassPage(Course course, int section)
    {
        foreach (string folder in ClassFolderRule.Names(course.Configuration.ClassFolder, course.Configuration.PerSectionFolders))
        {
            string root = Path.Combine(course.SectionDirectory(section), folder);
            if (!Directory.Exists(root)) continue;
            foreach (string page in PagePaths.MarkdownPages(root, section))
                if (!Path.GetFileName(page).Equals("index.md", StringComparison.OrdinalIgnoreCase)
                    && !PagePaths.IsKeptByUndo(course.DirectoryPath, page)) return true;
        }
        return false;
    }

    /// <summary>
    /// The course's word for a unit as a sentence says it ("module"): "unit"
    /// in a numbered course, whose word is the pages' whole name ("Week") and
    /// never a unit; a word in capitals (an acronym) is left as it is
    /// (<c>addClassSheet.labelRule</c>).
    /// </summary>
    public static string UnitWordInASentence(ClassPageNaming naming)
    {
        if (naming.IsNumbered) return "unit";
        if (naming.Word.Length > 1 && naming.Word == naming.Word.ToUpperInvariant()) return naming.Word;
        return naming.Word.ToLowerInvariant();
    }

    /// <summary>The trail line's counts for Add Class…: how it was added, never the class's title.</summary>
    /// <remarks>In the course's noun (#1027; <c>subjectMenus.layout.itemTitles.countsCases</c>): a club's is "the next meeting".</remarks>
    public static string AddClassCounts(SubjectMenuRules.AddClassWay way, ClassNoun noun) => way switch
    {
        SubjectMenuRules.AddClassWay.NextInThisUnit => AssistWording.AddClassCountsNext(noun),
        SubjectMenuRules.AddClassWay.InANewUnit => "in a new unit",
        _ => AssistWording.AddClassCountsAsACopy(noun),
    };

    /// <summary>
    /// <c>plan_re_date_classes</c> / <c>re_date_classes</c> onto the dates on
    /// file. Never a <c>website</c> key: that makes it a rollover.
    /// </summary>
    public static JsonObject ReDateClasses(string course, int section, bool plan) =>
        Call(plan ? "plan_re_date_classes" : "re_date_classes", Place(course, section));

    /// <summary>
    /// Classes ▸ Roll Over… (#954, the mac's
    /// <c>SectionVerbs.rollOver</c>): the same tool as Re-date Classes…, with
    /// <c>rollover: "yes"</c> and the website the dialog chose
    /// (<see cref="RollOverFromTheMenu.WebsiteSent"/>), always "new" or "same".
    /// <paramref name="domains"/> is what was chosen for each custom domain
    /// (#957), which only the menu's call carries.
    /// </summary>
    public static JsonObject RollOver(string course, int section, string website, bool plan, JsonObject? domains = null, string? word = null)
    {
        var arguments = Place(course, section);
        arguments["rollover"] = "yes";
        arguments["website"] = website;
        if (word is not null) arguments[RollOverAddressWord.Argument] = word;
        if (domains is not null) arguments[RollOverCustomDomain.MenuArgument] = domains;
        return Call(plan ? "plan_re_date_classes" : "re_date_classes", arguments);
    }

    /// <summary><c>plan_make_room_for_classes</c> / <c>make_room_for_classes</c> in front of a class.</summary>
    public static JsonObject MakeRoomForClasses(string course, int section, int unit, int atDay, int howMany, bool plan)
    {
        var arguments = Place(course, section);
        arguments["unit"] = unit;
        arguments["atDay"] = atDay;
        arguments["howMany"] = howMany;
        return Call(plan ? "plan_make_room_for_classes" : "make_room_for_classes", arguments);
    }

    // ---- Running one ------------------------------------------------------------

    /// <summary>The sentence a call that could not reach its tools ends with.</summary>
    public const string CouldNotBeDone = "That could not be done just now. Try again in a moment.";

    /// <summary>
    /// Run one call. A plan only reads; a change holds the section
    /// (<see cref="SectionMenuActivity"/>) while it runs and leaves a "ran from
    /// a menu" line naming <paramref name="item"/> and how it ended.
    /// </summary>
    /// <param name="item">Where the item is in the menus: "Section ▸ Publish Pages…".</param>
    /// <param name="counts">What the line adds after how it ended — "3 pages ticked" — never a page's title.</param>
    /// <param name="progress">
    /// What the server says it is doing while the call runs — "Saving a copy
    /// of ICS3U first…" while the menu's copy is made — on whatever thread.
    /// The dialog shows that line only while it is TRUE (2B's implementation
    /// review, M2): Undo never saves a copy, and a refusal comes before one.
    /// </param>
    /// <param name="previewFollows">
    /// False for the hide the question at Deploy makes (#475): no preview is
    /// stopped before it or started after it (<see cref="AssistToolRunner.PreviewFollowsAChange"/>).
    /// </param>
    /// <param name="untickedAtDeploy">True for that same hide: what could not be hidden is called the classes unticked (ruling 226.1).</param>
    /// <param name="menu">The menu the item is in (<see cref="SubjectMenuLayout.MenuContaining"/>),
    /// sent to the server so the copy it saves names it (#990). It has no
    /// default, so a caller that forgets it does not compile; null only for an
    /// item in neither menu, whose copy then names Section.</param>
    public async Task<AssistToolAnswer> Perform(JsonObject call, string item, string course, int section,
                                                SubjectMenuLayout.Menu? menu,
                                                string? counts = null, CancellationToken cancellation = default,
                                                Action<string>? progress = null, bool previewFollows = true,
                                                string? tryingAgain = null, bool untickedAtDeploy = false)
    {
        (AssistToolAnswer answer, bool wasCarriedOut) =
            await PerformIt(call, item, course, section, menu, counts, cancellation, progress, previewFollows, tryingAgain, untickedAtDeploy);
        // The folder may have gone since the press: what an empty folder made the
        // call say of the course is not said, nor is a plan read from it (#1068, ruling 225.5).
        if (wasCarriedOut || answer.SaysWhatStoppedIt) return answer;
        return await FolderThatIsAway.LookAsync(_folder) is { } away ? answer with { FolderAway = away } : answer;
    }

    /// <summary><see cref="Perform"/>'s call, and whether it changed something.</summary>
    private async Task<(AssistToolAnswer Answer, bool WasCarriedOut)> PerformIt(JsonObject call, string item, string course, int section,
                                                SubjectMenuLayout.Menu? menu, string? counts, CancellationToken cancellation,
                                                Action<string>? progress, bool previewFollows, string? tryingAgain, bool untickedAtDeploy)
    {
        string name = call["function"]?["name"]?.GetValue<string>() ?? "";
        bool writes = AssistToolRunner.IsWriteTool(name);
        await _oneAtATime.WaitAsync(cancellation);
        Interlocked.Increment(ref _running);
        Changed?.Invoke();
        IDisposable? claim = writes ? SectionMenuActivity.Begin(_folder, course, section) : null;
        try
        {
            int? before = _changesToUndo;
            AssistToolAnswer answer;
            try
            {
                // Rebuild Preview is answered by the window alone: no server
                // is started for it (half a second, measured, on a first use).
                bool needsTheServer = !name.Equals("rebuild_preview", StringComparison.OrdinalIgnoreCase);
                if (_server is null && needsTheServer)
                {
                    _server = await _startServer(cancellation);
                    // A fresh server's undo list is empty.
                    if (_server is not null) _changesToUndo = before = 0;
                }
                var server = _server ?? (needsTheServer ? null : NoServer.Instance);
                if (server is null) return (AssistToolAnswer.Same(CouldNotBeDone), false);
                var runner = _runnerFor(course, section, progress is null ? server : new Relaying(server, progress));
                runner.PreviewFollowsAChange = previewFollows;
                if (server is IHearsTheMenu hears)
                {
                    hears.MenuOfTheNextCalls = SubjectMenuLayout.ContractName(menu ?? SubjectMenuLayout.Menu.Section);
                    hears.CourseOfTheNextCalls = course;   // #1027
                    hears.TheNextCallsTryAgain = tryingAgain;   // #1068
                    hears.TheNextCallsHideWhatWasUnticked = untickedAtDeploy;
                    foreach (var ((refusedCourse, refusedSection), shown) in _refusedWithNoServer) hears.TheFrontPageWasRefused(refusedCourse, refusedSection, shown, isWrittenDown: false);
                    _refusedWithNoServer.Clear();
                    while (_leftAtDone.TryDequeue(out FrontPageStillShows? left)) hears.TheFrontPageWasRefused(left.CourseCode, left.Section, left.StillShows, isWrittenDown: true);
                }
                try { (answer, _) = await runner.Run(call, cancellation); }
                finally
                {
                    if (server is IHearsTheMenu heard)
                    {
                        heard.MenuOfTheNextCalls = null;
                        heard.CourseOfTheNextCalls = null;
                        heard.TheNextCallsTryAgain = null;
                        heard.TheNextCallsHideWhatWasUnticked = false;
                    }
                }
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                // The server went away under the call: forgotten, so the next
                // item starts a fresh one. Its undo list went with it.
                await ForgetTheServer();
                ActivityTrail.Note(ActivityTrail.Event.RanFromAMenu,
                    $"{item} — could not be done: {error.Message}", course, section);
                return (AssistToolAnswer.Same(CouldNotBeDone), false);
            }
            if (answer.ChangesToUndo is { } now) _changesToUndo = now;
            string ending = Ending(name, answer, before, _changesToUndo, course, section);
            if (writes)
                ActivityTrail.Note(ActivityTrail.Event.RanFromAMenu, TrailLine(item, ending, counts), course, section);
            return (answer, writes && ending is "carried out" or "rebuilt");
        }
        finally
        {
            claim?.Dispose();
            Interlocked.Decrement(ref _running);
            _oneAtATime.Release();
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Try Again on a front page that could not follow a change of the pages
    /// (#1175, the mac's <c>SectionVerbs.tryTheFrontPageAgain</c>), with the
    /// section held as <see cref="Perform"/> holds it. Nothing but the front
    /// page is written, and no server is needed.
    /// </summary>
    /// <param name="item">Where the item that moved the pages is in the menus.</param>
    /// <param name="previewFollows">False at Deploy, which builds the site itself straight after, as for the hide it follows.</param>
    public async Task<FrontPageTry> TryTheFrontPageAgain(FrontPageStillShows behind, string item, bool previewFollows = true)
    {
        await _oneAtATime.WaitAsync();
        Interlocked.Increment(ref _running);
        Changed?.Invoke();
        IDisposable claim = SectionMenuActivity.Begin(_folder, behind.CourseCode, behind.Section);
        try
        {
            var workspace = new AssistWorkspace(_folder, new NoLauncher()) { Surface = AssistSurface.Menu };
            FrontPageTry tried = await Task.Run(() => workspace.TryTheFrontPageAgain(behind));
            if (tried.StillBehind is null) ForgetTheRefusal(behind.CourseCode, behind.Section);
            if (tried.Written && previewFollows && !await Task.Run(() => MustWait(behind))) await _runnerFor(behind.CourseCode, behind.Section, NoServer.Instance).BringThePreviewUpToDate();
            NoteRan(item, tried.Written ? "carried out" : "changed nothing", behind.CourseCode, behind.Section, "the front page only");
            return tried;
        }
        finally
        {
            claim.Dispose();
            Interlocked.Decrement(ref _running);
            _oneAtATime.Release();
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Whether a running preview is left alone after Get Ready's Try Again: a
    /// folder is being renamed or the course deployed, by any program, as its
    /// Go asks, and a preview stopped now could not start again. The front page
    /// is written all the same. A menu's own command was held off by its menu item.
    /// </summary>
    private bool MustWait(FrontPageStillShows behind) =>
        behind.Change.Act == FrontPageStillShows.Act.MadeReady
        && (CourseActivity.FolderRenameRefusal(_folder, behind.CourseCode) is not null || CourseActivity.IsBeingDeployed(_folder, behind.CourseCode));

    /// <summary>The front pages refused while this window had no server, which is told of them when it starts. Read and changed only in turn (<see cref="_oneAtATime"/>).</summary>
    private readonly Dictionary<(string Course, int Section), string> _refusedWithNoServer = new();

    /// <summary>
    /// Get Ready's sheet, which needs no server, was refused the front page
    /// (#1175): this window's commands are one conversation, so its server
    /// remembers it as one of its own.
    /// </summary>
    public async Task TheFrontPageWasRefused(FrontPageStillShows behind)
    {
        await _oneAtATime.WaitAsync();
        try
        {
            if (_server is IHearsTheMenu hears) hears.TheFrontPageWasRefused(behind.CourseCode, behind.Section, behind.StillShows, isWrittenDown: false);
            else _refusedWithNoServer[(behind.CourseCode, behind.Section)] = behind.StillShows;
        }
        finally { _oneAtATime.Release(); }
    }

    /// <summary>The front pages left refused at Done, which the server is told of with its next call. Written from any thread.</summary>
    private readonly ConcurrentQueue<FrontPageStillShows> _leftAtDone = new();

    /// <summary>
    /// Done left the front page refused, and the course remembers it (#1175,
    /// ruling 227.5): from here the course's record decides for this window's
    /// commands too, so whatever puts the front page right later, a window, an
    /// assistant or a deploy with no window, they forget it. Waits for nothing:
    /// a command may be waiting for the preview that puts it right.
    /// </summary>
    public void TheFrontPageWasLeftAtDone(FrontPageStillShows behind) => _leftAtDone.Enqueue(behind);

    /// <summary>Get Ready itself put the front page right (#1175): an earlier refusal is forgotten, by this window and by its server.</summary>
    public async Task TheFrontPageWasPutRight(string courseCode, int section)
    {
        await _oneAtATime.WaitAsync();
        try { ForgetTheRefusal(courseCode, section); }
        finally { _oneAtATime.Release(); }
    }

    /// <summary>Called only in turn (<see cref="_oneAtATime"/>).</summary>
    private void ForgetTheRefusal(string courseCode, int section)
    {
        _refusedWithNoServer.Remove((courseCode, section));
        if (_server is IHearsTheMenu hears) hears.TheFrontPageWasPutRight(courseCode, section);
    }

    /// <summary>The front page before the classes unticked at Deploy are hidden (<see cref="AssistWorkspace.FrontPageBeforeTheHideAtDeploy"/>), off the caller's thread.</summary>
    public static Task<string?> TheFrontPageBeforeTheHide(string folder, string courseCode, int section) => Task.Run(() =>
    {
        try { return TheMenusOwn(folder).FrontPageBeforeTheHideAtDeploy(courseCode, section); }
        catch (Exception error) when (error is AssistRefusal or ArgumentException) { return null; }   // no working folder: the hide says so
    });

    /// <summary>Whether it followed them (<see cref="AssistWorkspace.FrontPageAfterTheHideAtDeploy"/>), after a Finish too, off the caller's thread.</summary>
    public static Task<FrontPageAtDeploy> TheFrontPageAfterTheHide(string folder, string courseCode, int section,
                                                                   int pagesHidden, string? before) => Task.Run(() =>
    {
        try { return TheMenusOwn(folder).FrontPageAfterTheHideAtDeploy(courseCode, section, pagesHidden, before); }
        catch (Exception error) when (error is AssistRefusal or ArgumentException or IOException or UnauthorizedAccessException) { return new FrontPageAtDeploy(null, CannotTell: true); }
    });

    /// <summary>
    /// Before a preview or a deploy somebody asked for, a scheduled one
    /// included: a front page left refused is changed
    /// (<see cref="AssistWorkspace.ChangeTheFrontPageLeftBehind"/>). On the
    /// caller's thread, which a page held by another program may keep a moment.
    /// </summary>
    public static void ChangeTheFrontPageLeftBehind(string folder, string courseCode, int section)
    {
        try { TheMenusOwn(folder).ChangeTheFrontPageLeftBehind(courseCode, section); }
        catch { }   // no working folder, or anything else: the run that follows goes on, and says what is so
    }

    private static AssistWorkspace TheMenusOwn(string folder) => new(folder, new NoLauncher()) { Surface = AssistSurface.Menu };

    /// <summary>Writing the front page runs no launcher.</summary>
    private sealed class NoLauncher : ILauncherRunner
    {
        public Task<LaunchOutcome> Run(string launcher, IReadOnlyList<string> arguments, string workingFolder,
                                       IProgress<string>? progress, CancellationToken cancellation) =>
            throw new InvalidOperationException("Writing a front page runs no launcher.");
    }

    private int? _changesToUndo;

    /// <summary>Hands the server's progress lines to the caller of one <see cref="Perform"/>, as well as to the runner's own.</summary>
    private sealed class Relaying(IToolServer inner, Action<string> progress) : IToolServer
    {
        public Task<AssistToolAnswer> CallTool(string name, JsonObject arguments, Action<string>? said = null,
                                               CancellationToken cancellation = default) =>
            inner.CallTool(name, arguments, note => { said?.Invoke(note); progress(note); }, cancellation);
    }

    /// <summary>Stands in for the server where the window answers on its own; a call reaching it is a fault.</summary>
    private sealed class NoServer : IToolServer
    {
        public static readonly NoServer Instance = new();
        public Task<AssistToolAnswer> CallTool(string name, JsonObject arguments, Action<string>? progress = null,
                                               CancellationToken cancellation = default) =>
            throw new InvalidOperationException($"{name} reached no server: the window answers it on its own.");
    }

    /// <summary>A "ran from a menu" line with the ending the caller knows — a plan twin that refused "changed nothing".</summary>
    public static void NoteRan(string item, string ending, string course, int section, string? counts = null) =>
        ActivityTrail.Note(ActivityTrail.Event.RanFromAMenu, TrailLine(item, ending, counts), course, section);

    /// <summary>A menu item that was cancelled at its plan: the line says so, and nothing ran.</summary>
    public static void NoteCancelled(string item, string course, int section, string? counts = null) =>
        ActivityTrail.Note(ActivityTrail.Event.RanFromAMenu, TrailLine(item, "cancelled at the plan", counts), course, section);

    /// <summary>A menu item with no tool behind it (Class Dates…, Help ▸ Publishing and Deploying…): it opened.</summary>
    public static void NoteOpened(string item, string course, int section) =>
        ActivityTrail.Note(ActivityTrail.Event.RanFromAMenu, TrailLine(item, "opened", null), course, section);

    /// <summary>"Section ▸ Publish Pages… — carried out, 3 pages ticked".</summary>
    public static string TrailLine(string item, string ending, string? counts) =>
        $"{item} — {ending}" + (string.IsNullOrWhiteSpace(counts) ? "" : ", " + counts);

    /// <summary>
    /// How a change ended, from what the server says and the undo list's
    /// depth — never from a sentence, except Rebuild Preview, whose ending
    /// compares the answer with the one sentence the window says when it
    /// rebuilds.
    /// </summary>
    /// <remarks>
    /// <para>The server says whether the call changed anything
    /// (<see cref="AssistToolAnswer.Changed"/>, the <c>plantoir.app/changed</c>
    /// key). It used to be read off the undo list's DEPTH alone, which was wrong
    /// for Make Room for Classes — it keeps no undo entry, on purpose — and for
    /// every change after the twentieth, when the list is full and its depth
    /// stops growing (2B's implementation review, M1). The depth is kept as the
    /// fallback for an answer that does not carry the key.</para>
    ///
    /// </remarks>
    internal static string Ending(string tool, AssistToolAnswer answer, int? before, int? after, string course, int section)
    {
        if (tool.Equals("rebuild_preview", StringComparison.OrdinalIgnoreCase))
            return answer.Summary == AssistWording.PreviewIsRebuilding(course, section.ToString()) ? "rebuilt" : "not rebuilt";
        bool? changed = answer.Changed;
        if (changed is null && before is { } earlier && after is { } later) changed = later > earlier;
        return changed == false ? "changed nothing" : "carried out";
    }

    private async Task ForgetTheServer()
    {
        var server = _server;
        _server = null;
        _changesToUndo = null;
        if (server is IAsyncDisposable disposable)
        {
            try { await disposable.DisposeAsync(); } catch { }
        }
    }

    /// <summary>Stops this window's server; its undo list goes with it.</summary>
    public async ValueTask DisposeAsync() => await ForgetTheServer();

    /// <summary>
    /// Stops this window's server once the call running now has finished — for
    /// a window closing, or opening another folder, part way through a change
    /// (2B's implementation review, L4). Stopping it at once would kill the
    /// server mid-write three seconds later and leave the change half made;
    /// waiting here, off the interface thread, lets it finish and keeps the
    /// window's thread free of the server's <c>WaitForExit</c>.
    /// </summary>
    public async Task DisposeWhenIdleAsync()
    {
        await _oneAtATime.WaitAsync();
        try { await ForgetTheServer(); }
        finally { _oneAtATime.Release(); }
    }
}
