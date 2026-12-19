using System.Reflection;
using System.Threading;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Mcp;

namespace Plantoir.Tests;

/// <summary>
/// Runs the scenarios in <c>contracts/assist-cases.json</c> — the same file the
/// macOS suite runs, case for case.
///
/// <para><b>The tools are REAL, and that is the whole point of this rewrite.</b>
/// Until 2026-09-09 this runner answered every tool call with "Done." and read
/// neither <c>given.saying</c> nor <c>expectTranscriptContains</c>. The three
/// rollover cases carry only those two keys, so each ran a single turn with
/// every assert block skipped: they passed having checked nothing at all
/// (GitHub issue #141). A fixture that invents its own answers cannot assert
/// the product's sentences, so it stopped inventing them. What runs now is
/// <see cref="PlantoirTools"/> against a course on disk, which is the shape the
/// mac's <c>AssistFixture.makeRunner</c> has always had.</para>
///
/// <para><b>The one seam is the launcher</b>, for the same reason the mac stubs
/// <c>AssistSiteWork</c>: a deploy would otherwise build a Docker image.
/// <see cref="FakeLauncher"/> records what it was asked to run and reports
/// success, so <c>AssistWorkspace.Deploy</c> — every refusal it checks, every
/// destination, and the real <c>AssistWording.Deployed</c> at the end of it —
/// runs above it for real. Nothing here writes a contract sentence down a
/// second time.</para>
///
/// <para>Serialized with the other process-wide-state classes because of
/// <see cref="TaskScheduling.SchtasksForTests"/>, a static: without that seam,
/// cutting a section loose from last year's website runs
/// <c>schtasks /Delete /F</c> against the real Task Scheduler.</para>
/// </summary>
[Collection(SharedActivityState.Name)]
public class AssistScenarioTests : IDisposable
{
    // The mac's fixture course is ICS3U; this side has always used VVH2O, and
    // the contract names neither — every sentence it pins carries {course} and
    // {section} placeholders that each platform fills in for itself.
    private const string Course = "VVH2O";
    private const int SectionNumber = 1;

    private readonly string _folder = Directory.CreateTempSubdirectory("plantoir-scenario").FullName;
    private readonly FakeLauncher _launcher = new();
    private readonly FakeSectionWindow _window = new();

    public AssistScenarioTests()
    {
        // A working folder is recognised by its launchers; a marker is enough,
        // and FakeLauncher means not one of them is ever run.
        File.WriteAllText(Path.Combine(_folder, "preview.ps1"), "# marker");
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), "# marker");

        string directory = Path.Combine(_folder, "courses", Course);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "course_config.json"),
            $$"""
            {
              "course_code": "{{Course}}",
              "course_name": "A course",
              "deploy_target": "netlify",
              "num_sections": 1,
              "per_section_folders": ["All Classes"],
              "per_section_files": ["Key Links.md"],
              "section_numbers": [{{SectionNumber}}]
            }
            """);

        // The marker deploy.py leaves the first time a section goes out.
        // Without it a deploy is REFUSED — the first one asks what to call the
        // website, which only Plantoir can answer — and a rollover needs a
        // website to be cut loose from. It names its site, as deploy.py
        // writes one and as the mac's fixture has it: since #949 S7b3a (the
        // mac's #899 U3b, round four) a record naming no site is not a
        // website, so a rollover has nothing to cut the section loose from.
        string sites = Path.Combine(directory, ".netlify_sites");
        Directory.CreateDirectory(sites);
        File.WriteAllText(Path.Combine(sites, $"section{SectionNumber}.json"),
            $$"""{"id": "last-year", "name": "{{Course}}-s1-2026-gordon"}""".ToLowerInvariant());

        // Every /Query answers "no such task", so nothing is scheduled and no
        // /Delete can reach the real Task Scheduler.
        TaskScheduling.SchtasksForTests = _ => (1, "ERROR: The system cannot find the file specified.");
    }

    public void Dispose()
    {
        TaskScheduling.SchtasksForTests = null;
        try { Directory.Delete(_folder, recursive: true); } catch { }
        GC.SuppressFinalize(this);
    }

    // ---- The contract's cases --------------------------------------------

    public static IEnumerable<object[]> GetScenarioCases()
    {
        foreach (var scenario in Cases())
            yield return new object[] { scenario!["name"]!.ToString(), scenario.ToJsonString() };
    }

    private static JsonArray Cases() =>
        ContractLoader.LoadJson("assist-cases.json")["scenarios"]!["cases"]!.AsArray();

    /// <summary>
    /// The contract still HAS its scenarios. A theory over an empty list is a
    /// suite that passes having run nothing — which is the thing this file was
    /// rewritten for being an example of.
    /// </summary>
    [Fact]
    public void TheContractHasNotLostItsScenarios()
    {
        Assert.True(Cases().Count >= 8, $"The contract has lost scenarios: {Cases().Count} left.");
    }

    [Theory]
    [MemberData(nameof(GetScenarioCases))]
    public async Task AssistCases_Scenario_MatchesContract(string scenarioName, string caseJson)
    {
        Assert.NotEmpty(scenarioName);

        // A scenario this app owes is held open by name: it must still FAIL,
        // and the day it passes this says to delete its ledger entry. (None
        // is held today: #690's "on a Mac without Obsidian" went with #720.)
        // Each case is its own test here, so the ledger's "it now passes"
        // direction is checked case by case rather than through GapsIn.
        if (NamedGapLedger.Holding(NamedGapLedger.AssistScenarios, scenarioName) is { } owed)
        {
            var failure = await Record.ExceptionAsync(() => Play(scenarioName, caseJson));
            Assert.True(failure is not null, NamedGapLedger.ClosedMessage(owed));
            return;
        }

        await Play(scenarioName, caseJson);
    }

    /// <summary>The ledger's other direction for scenarios: every one it holds open is still in the contract.</summary>
    [Fact]
    public void TheLedgeredScenariosAreStillInTheContract() =>
        NamedGapLedger.StillNamed(NamedGapLedger.AssistScenarios, Cases().Select(c => c!["name"]!.ToString()));

    private async Task Play(string scenarioName, string caseJson)
    {
        var scenario = JsonNode.Parse(caseJson)!.AsObject();
        var given = scenario["given"]?.AsObject();
        string when = scenario["when"]!.ToString();

        bool previewRunning = given?["previewRunning"]?.GetValue<bool>() ?? false;
        // Absent means NO window, as it does on the mac. The cases that need
        // one say so; a card scenario has none, so its deploy runs the launcher
        // rather than pressing a button that is not there.
        bool sectionWindowOpen = given?["sectionWindowOpen"]?.GetValue<bool>() ?? false;
        bool sectionBusy = given?["sectionBusy"]?.GetValue<bool>() ?? false;
        string? pending = given?["pending"]?.ToString();
        // #391: the launcher refuses a question with exit 3 under --non-interactive.
        if (given?["theDeployMeetsAQuestion"]?.GetValue<bool>() == true) _launcher.QuestionOn = "deploy";

        SetUpWhatThisCaseNeeds(when, pending);
        // #690: `given.obsidianPage` names the page a press opened (default
        // "Unit 1, Day 1"), and fills {page} in the expected sentences.
        string obsidianPage = given?["obsidianPage"]?.ToString() ?? "Unit 1, Day 1";
        PageInTheSentence.Value = obsidianPage;
        // `given.keptForReference`: the fixture's course is marked kept for
        // reference before the call, as ReferenceFixtures marks one.
        if (given?["keptForReference"]?.GetValue<bool>() == true)
        {
            string config = Path.Combine(_folder, "courses", Course, "course_config.json");
            var marked = File.Exists(config) ? CourseConfiguration.Load(config) : CourseConfiguration.FromDictionary(new Newtonsoft.Json.Linq.JObject());
            marked.MarkKeptForReference(null);
            marked.Write(config);
        }
        // #355: `given.visibleClasses` lays out those class pages, published,
        // in section 1 before the call (the first is the first class).
        if (given?["visibleClasses"] is JsonArray visibleClasses)
        {
            int day = 8;
            foreach (var title in visibleClasses)
                Class(title!.ToString(), $"2026-09-{day++:00}", published: true);
        }
        // `given.rememberedDates` (bundle A fix round 2): the section's class
        // dates, remembered as if the teacher had typed them in.
        if (given?["rememberedDates"] is JsonArray rememberedDates)
            TimetableMemory.Write(_folder, Course, SectionNumber,
                rememberedDates.Select(d => DateOnly.Parse(d!.ToString(), System.Globalization.CultureInfo.InvariantCulture)).ToList(),
                "typed in by hand", DateOnly.Parse(rememberedDates[0]!.ToString(), System.Globalization.CultureInfo.InvariantCulture));

        // ONE workspace and one tool server for the whole case, because that is
        // what the window holds for a conversation: the backup taken before the
        // first change is per-server, so a fresh one per call would back the
        // course up again on every turn.
        // The server's surface (#489, the plan review's H2): OUTSIDE unless a
        // case says otherwise — every scenario before #475's has run that way,
        // and flipping the default would change the asker, the sentences and
        // the lease rules under them. `surface: "mcp"` is named explicitly.
        var surface = given?["surface"]?.ToString() switch
        {
            "mcp" or null => AssistSurface.Outside,
            "menu" => AssistSurface.Menu,
            _ => AssistSurface.LocalWindow,
        };
        // #475: `given.classesDatedLater` lays out three published classes —
        // today's, the next class day's and one two days after that — around
        // a PINNED today, so the case cannot flake at midnight; the server is
        // handed the same day.
        bool classesDatedLater = given?["classesDatedLater"]?.GetValue<bool>() == true;
        if (classesDatedLater)
        {
            Class("Unit 2, Day 3", Iso(PinnedToday), published: true);
            Class("Unit 2, Day 4", Iso(PinnedToday.AddDays(1)), published: true);
            Class("Unit 2, Day 5", Iso(PinnedToday.AddDays(3)), published: true);
        }
        // `given.laterClassesKeptAll`: the question answered in the window
        // before, with every class left ticked (Deploy Ticked keeps them all).
        if (given?["laterClassesKeptAll"]?.GetValue<bool>() == true)
        {
            var course = Workspace.DiscoverCourses(_folder).Single(found => found.Code == Course);
            LaterClassesKept.KeepAtDeploy(_folder, course.Code, course.DirectoryPath, SectionNumber,
                                          ClassesDatedLater.FlaggedIn(course, SectionNumber, PinnedToday));
        }
        var tools = new RealTools(new AssistWorkspace(_folder, _launcher, undo: new UndoHistory())
            { Surface = surface, Today = () => PinnedToday });
        var model = new ScriptedModel(given?["modelReply"] as JsonObject, given?["modelReplyAnswers"]?.ToString());
        // The contract's LOCAL schemas, as the window's own narrowed surface
        // declares them (#440 scenario "an empty add_next_class from the model
        // runs"): with no schemas the agent's course gate binds nothing to an
        // EMPTY call, which production never sees, since the window always
        // hands its agent NarrowToLocal(served).
        var schemas = ContractLoader.LoadJson("assist-cases.json")["toolSchemas"]!["local"]!.DeepClone().AsArray();
        var agent = new AssistAgent(model, tools, schemas, Course, SectionNumber)
        { CourseNoun = Plantoir.Core.Models.ClassNoun.Class,
            PreviewIsShowing = () => previewRunning,
            SectionIsBusy = () => sectionBusy,
        };

        // `given.laterClassesAnswer`: what the section window's question
        // answers, noted as `askAboutClassesDatedLater` (#475). Absent, the
        // window has nothing to ask, and no such event is recorded.
        if (given?["laterClassesAnswer"]?.ToString() is { } laterAnswer)
        {
            agent.AskAboutClassesDatedLaterInApp = () =>
            {
                _window.Note("askAboutClassesDatedLater");
                return Task.FromResult<LaterClassesAtADeploy>(laterAnswer switch
                {
                    "goAhead" => LaterClassesAnswer.GoAhead,
                    "cancelled" => LaterClassesAnswer.Cancelled,
                    var other => throw new InvalidOperationException($"{scenarioName}: laterClassesAnswer {other}"),
                });
            };
        }

        // #690: `given.obsidianInstalled` (absent = installed). The press is
        // the APP's: with `surface: "mcp"` there is no window to press, the
        // seam is left unset and the server's own refusal answers (an outside
        // assistant). Otherwise a window that is open notes `openInObsidian`
        // and reports `given.obsidianPress`; none open is NoWindow, no event.
        agent.ObsidianIsInstalled = () => given?["obsidianInstalled"]?.GetValue<bool>() ?? true;
        if (given?["surface"]?.ToString() != "mcp")
        {
            agent.OpenInObsidianInApp = () =>
            {
                if (!sectionWindowOpen) return Task.FromResult<OpenInObsidianPress>(new OpenInObsidianPress.NoWindow());
                _window.Note("openInObsidian");
                string place = $"section{SectionNumber}/All Classes/{obsidianPage}";
                OpenInObsidianPress press = given?["obsidianPress"]?.ToString() switch
                {
                    "page" => new OpenInObsidianPress.Opened(new PreviewedPageSource.Page(PagePath(obsidianPage), place, false)),
                    "noPageShowing" => new OpenInObsidianPress.Opened(new PreviewedPageSource.FellBack(PreviewedPageSource.Fallback.NoPageShowing)),
                    "notInTheList" => new OpenInObsidianPress.Opened(new PreviewedPageSource.FellBack(PreviewedPageSource.Fallback.NotInTheList)),
                    "waitingForAnAnswer" => new OpenInObsidianPress.WaitingForAnAnswer(),
                    "alreadyOpening" => new OpenInObsidianPress.AlreadyOpening(),
                    // #720 (the mac's #698): the press went ahead and handed Obsidian nothing.
                    "didNotOpen" => new OpenInObsidianPress.DidNotOpen(),
                    var other => throw new InvalidOperationException($"{scenarioName}: obsidianPress {other}"),
                };
                return Task.FromResult(press);
            };
        }

        // What the window goes on to do by itself after a fire-and-forget seam
        // returns, awaited before the events are read (see RebuildPreviewInApp).
        Task windowWork = Task.CompletedTask;

        if (sectionWindowOpen)
        {
            agent.ShowPreviewInApp = () => _window.Note("startPreview");
            // Rebuild Preview (#489, #528). The runner hands rebuild_preview to
            // this ONE seam and answers once the start is decided; the window
            // does the rest. In
            // the app it is MainWindow.RebuildPreviewFor ->
            // SectionDetailView.RebuildPreviewAsync, which AWAITS
            // StopPreviewIfRunningAsync (only when a preview is up) and then
            // calls StartAutomatedPreview — so this fake does the same, with a
            // real suspension inside the stop, and the harness waits for it as
            // a teacher would see it finish. The fake can only mirror that
            // order, and NO test holds the real one: it lives in
            // RebuildPreviewAsync and is held by reading that code.
            // SectionVerbsUiTests.RebuildPreviewRebuildsAServingPreview (opt-in,
            // part of no gate) proves only that a serving preview ends up
            // showing the edit after Section ▸ Rebuild Preview; it never sees
            // a stop, or the order.
            agent.RebuildPreviewInApp = () =>
            {
                // Answered once the start is decided (#928 review 2, M3): this
                // fake's start always goes ahead, so it answers null.
                Task<string?> rebuilding = RebuildInTheWindow();
                windowWork = rebuilding;
                return rebuilding;
                async Task<string?> RebuildInTheWindow()
                {
                    if (previewRunning)
                    {
                        _window.Note("stopPreview.begins");
                        await Task.Delay(60);
                        previewRunning = false;
                        _window.Note("stopPreview.ends");
                    }
                    _window.Note("startPreview");
                    return null;
                }
            };
            agent.StopPreviewInAppAsync = async () =>
            {
                // Two events with a real suspension between them, so a caller
                // that does not AWAIT the stop is told apart from one that
                // does. The real stop reaches into the container and takes
                // time; not waiting for it starts a build the stop then kills.
                _window.Note("stopPreview.begins");
                await Task.Delay(60);
                previewRunning = false;
                _window.Note("stopPreview.ends");
            };
            // The ASYNC seam, which is the one the app wires in production. The
            // window answers with the real sentence; the busy refusal is this
            // platform's AGENT to make rather than its window's, which is where
            // it differs from the mac — see AssistAgent.RunTool.
            agent.StartDeployInAppAsync = () =>
            {
                _window.Note("deploy");
                return Task.FromResult<string?>(AssistWording.Deployed(Course, SectionNumber.ToString()));
            };
        }

        var transcript = new List<string>();
        AssistToolAnswer? toolAnswer = null;

        if (when is "approve" or "decline" or "say")
        {
            await RunConversation(agent, transcript, given, when, pending);
        }
        else
        {
            toolAnswer = await RunOneTool(agent, transcript, when, given?["arguments"] as JsonObject);
        }

        await windowWork;
        AssertEvents(scenario, scenarioName);
        AssertReply(scenario, toolAnswer, transcript);
        AssertTranscript(scenario, scenarioName, transcript);
        if (scenario["expectModelRequests"] is JsonValue requests)
            Assert.True(requests.GetValue<int>() == model.Requests,
                $"{scenarioName}: the engine was asked {model.Requests} time(s), and the case says {requests}.");
        // A reply the engine stopped part way must have RUN nothing, or the
        // case could pass on its sentence alone (scenarios.note, #411).
        if (given?["modelReply"]?["finishReason"]?.ToString() == "length")
        {
            Assert.True(_launcher.Runs.Count == 0, $"{scenarioName}: a cut-off reply ran a launcher.");
            Assert.True(_window.Events.Count == 0, $"{scenarioName}: a cut-off reply acted on the window.");
        }
    }

    // ---- What a case needs on disk ---------------------------------------

    /// <summary>
    /// The mac's <c>run</c> and <c>runApproval</c> do this same setup, and each
    /// piece of it is here for a refusal it prevents.
    /// </summary>
    private void SetUpWhatThisCaseNeeds(string when, string? pending)
    {
        if (when == "unpublish_pages")
        {
            // A page edit needs a page to edit, published so that unpublishing
            // it is a real change — and WATCHED, so the write lands in the
            // event sequence at the moment it actually happens on disk.
            Class("Unit 1, Day 1", "2026-09-08", published: true);
            _window.Watch(PagePath("Unit 1, Day 1"));
        }

        if (pending == "unpublish_pages" && when != "unpublish_pages")
        {
            // "hide Unit 1, Day 1" has nothing to propose unless the page is
            // there and PUBLISHED: no card appears otherwise, and the case
            // fails a second time looking like the phrasing did not match
            // (#217 — the requirement is in the scenario's own `why`).
            Class("Unit 1, Day 1", "2026-09-08", published: true);
        }

        if (pending == "publish_class_on")
        {
            // A plan needs something real to plan about. The card phrasing is
            // "publish tomorrow's class", and the card reads TOMORROW off the
            // real clock — this app pins no date the way the mac's fixture does
            // — so the page has to be dated from the same clock.
            //
            // TWO pages, and the second one is not padding. The fixture reads
            // the clock here and AssistCardCommand reads it again a moment
            // later, so a run that crosses midnight between the two would leave
            // "tomorrow" pointing at a day with no class on it — the plan would
            // then be a refusal, no card would appear, and the case would fail
            // once in however many thousand runs, looking exactly like a
            // production bug. This page covers whichever of the two days the
            // card lands on. (documentation/12-windows-app.md → "Two testing
            // lessons that recur": a clock-dependent fixture has already made
            // dev red here for a morning.)
            var today = DateOnly.FromDateTime(DateTime.Now);
            Class("Unit 1, Day 1", today.AddDays(1).ToString("yyyy-MM-dd"), published: false);
            Class("Unit 1, Day 2", today.AddDays(2).ToString("yyyy-MM-dd"), published: false);
        }

        if (pending == "read_page")
        {
            // "what does Unit 1, Day 1 link to?": a published Unit 1, Day 1
            // whose body links to Unit 1, Day 2, a draft (the scenario's why).
            Class("Unit 1, Day 2", "2026-09-09", published: false);
            string day1 = PagePath("Unit 1, Day 1");
            Directory.CreateDirectory(Path.GetDirectoryName(day1)!);
            File.WriteAllText(day1, "---\ndraft: false\ncreated: 2026-09-08T07:00:00.000-0400\n---\nNext: [[Unit 1, Day 2]]\n");
        }

        if (pending == "re_date_classes")
        {
            // A rollover needs three things or it refuses before reaching
            // anything worth asserting, and each refusal looks like a different
            // bug: with no class dates on file it offers the schedule sheet
            // instead ("I don't know when this section meets"), with no class
            // pages there is nothing to move, and with no site marker the
            // release reports "had no website yet" and the interesting branch
            // never runs. The marker is written in the constructor.
            //
            // Two classes on the SAME day against a two-meeting timetable, so
            // the first turn has something real to move — and the second turn
            // arrives with the dates already right, which is the state the
            // website answer is really given in, and the one that was broken.
            Class("Unit 1, Day 1", "2026-09-08", published: false);
            Class("Unit 1, Day 2", "2026-09-08", published: false);
            TimetableMemory.Write(_folder, Course, SectionNumber,
                new[] { new DateOnly(2026, 9, 8), new DateOnly(2026, 9, 10) },
                "typed in by hand", new DateOnly(2026, 9, 8));
        }
    }

    /// <summary>The day the #475 cases are laid out around — the mac fixture's own.</summary>
    private static readonly DateOnly PinnedToday = new(2026, 10, 8);

    private static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private string PagePath(string title) =>
        Path.Combine(_folder, "courses", Course, $"section{SectionNumber}", "All Classes", title + ".md");

    private void Class(string title, string date, bool published)
    {
        string full = PagePath(title);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full,
            $"---\ndraft: {(published ? "false" : "true")}\ncreated: {date}T07:00:00.000-0400\n---\nBody of {title}.\n");
    }

    // ---- Running one case ------------------------------------------------

    /// <summary>
    /// A CONVERSATION, not a single turn.
    ///
    /// <para><c>given.saying</c> lists what the teacher types, in order, each
    /// one settled before the next — because some behaviour exists only ACROSS
    /// turns. A rollover asks about the website on the first turn and is
    /// answered on the second, and that answer was a no-op for a while
    /// precisely because nothing exercised two turns in a row. When
    /// <c>saying</c> is absent, one turn is run using whichever fixed phrasing
    /// reaches <c>given.pending</c>.</para>
    /// </summary>
    private async Task RunConversation(AssistAgent agent, List<string> transcript,
                                       JsonObject? given, string when, string? pending)
    {
        var conversation = new List<string>();
        if (given?["saying"] is JsonArray saying)
        {
            foreach (var line in saying) conversation.Add(line!.ToString());
        }
        else
        {
            Assert.NotNull(pending);
            conversation.Add(PhrasingReaching(pending!));
        }

        for (int turn = 0; turn < conversation.Count; turn++)
        {
            string phrasing = conversation[turn];
            bool isLastTurn = turn == conversation.Count - 1;

            // The window puts the teacher's own words in the transcript before
            // the agent answers; the agent's lines carry only its half.
            transcript.Add("teacher: " + phrasing);
            // Which tool a turn's answer came from, for the transcript's
            // speaker: a fixed phrasing IS its tool, and no model runs here to
            // choose a different one.
            // …or, when the case scripts the engine's reply, the tool it named.
            string answering = AssistCardCommand.Matching(phrasing)?.ToolName
                               ?? given?["modelReply"]?["toolCall"]?["name"]?.ToString() ?? "";
            Render(transcript, answering, await agent.Say(phrasing, CancellationToken.None));

            if (!agent.IsAwaitingApproval)
            {
                Assert.False(isLastTurn && when == "approve",
                    $"nothing is waiting to be agreed to after “{phrasing}”");
                continue;
            }

            // "say" means the last turn is ANSWERED rather than proposed, and a
            // card there is the failure it exists to catch: a Go button on a
            // turn where pressing it would change nothing.
            Assert.False(isLastTurn && when == "say",
                $"“{phrasing}” put up a card, and this case says it is answered");

            // Read BEFORE the decision: approving and declining both clear it.
            string waiting = agent.PendingTool ?? "";

            if (isLastTurn && when == "decline")
            {
                transcript.Add("teacher: " + AssistWording.Cancelled);
                Render(transcript, waiting, await agent.Decline(CancellationToken.None));
            }
            else
            {
                // The word on the button, chosen by the product's own rule
                // rather than by a copy of that rule kept here.
                transcript.Add("teacher: " + (AssistAgent.NeedsApproval(waiting)
                    ? AssistWording.DeployAccepted : AssistWording.PlanAccepted));
                Render(transcript, waiting, await agent.Approve(CancellationToken.None));
            }
        }
    }

    private async Task<AssistToolAnswer> RunOneTool(AssistAgent agent, List<string> transcript, string when,
                                                    JsonObject? givenArguments = null)
    {
        var arguments = new JsonObject { ["course"] = Course, ["section"] = SectionNumber };
        if (when == "unpublish_pages") arguments["pages"] = new JsonArray("Unit 1, Day 1");
        // `given.arguments` is merged into the direct call's arguments (#355).
        foreach (var (key, value) in givenArguments ?? new JsonObject())
            arguments[key] = value?.DeepClone();

        var call = new JsonObject
        {
            ["id"] = "call-1",
            ["function"] = new JsonObject
            {
                ["name"] = when,
                ["arguments"] = arguments.ToJsonString(),
            },
        };

        var lines = new List<AssistAgent.Line>();
        var answer = await agent.RunTool(call, lines, CancellationToken.None);
        Render(transcript, when, lines);
        // The teacher's half: what the transcript actually shows.
        Render(transcript, when, new List<AssistAgent.Line> { new("tools", answer.Summary) });
        return answer;
    }

    // ---- What the transcript says ----------------------------------------

    /// <summary>Agent lines, rendered the way the contract writes a transcript line.</summary>
    /// <remarks>
    /// <para>The contract's <c>tool(name)</c> speaker carries the tool that
    /// answered, and this app's <see cref="AssistAgent.Line"/> does not — the
    /// window renders every tool result the same way. So the caller names it,
    /// being the one that asked for it.</para>
    ///
    /// <para><b>Named rather than looked up.</b> The first version of this asked
    /// the tool server which tool had produced a given sentence, which is wrong
    /// for every answer the tool server never saw: <c>AssistAgent.RunTool</c>
    /// answers <c>deploy_section</c> and <c>rebuild_preview</c> from the window
    /// itself, so the lookup would miss and fall back to whichever tool ran
    /// LAST — a plausible name on the wrong line, which is worse than no name.
    /// Nothing asserted it yet; it would have been waiting for the first case
    /// that did.</para>
    /// </remarks>
    private static void Render(List<string> transcript, string answering, List<AssistAgent.Line> lines)
    {
        foreach (var line in lines)
        {
            if (line.Speaker != "tools")
            {
                transcript.Add($"{line.Speaker}: {line.Text}");
                continue;
            }
            // A tool result this runner cannot name, said plainly rather than
            // rendered as "tool(): …" for an expectation to fail against
            // mysteriously. `AssistAgent.CardCommand` matches four shapes of its
            // OWN — "what would publishing X change?" among them — that never
            // pass through AssistCardCommand.Matching, so a case built on one
            // of those arrives here unnamed. The real repair is to put the name
            // on AssistAgent.Line where the window and the mac both have it,
            // which is a change to Core rather than to a test.
            Assert.False(answering.Length == 0,
                "A tool answered and this runner does not know which one. The phrasing is matched by " +
                $"AssistAgent's own shapes rather than by AssistCardCommand: “{line.Text}”");
            transcript.Add($"tool({answering}): {line.Text}");
        }
    }

    private void AssertEvents(JsonObject scenario, string scenarioName)
    {
        if (scenario["expectEvents"] is not JsonArray expected) return;

        var wanted = new List<string>();
        bool runsTheLauncherItself = false;
        foreach (var name in expected)
        {
            if (name!.ToString() == "runLauncherDirectly") { runsTheLauncherItself = true; continue; }
            wanted.Add(name.ToString());
        }

        Assert.Equal(wanted, _window.Events);

        // The ORDER is the assertion above; this is the other half of it —
        // whether the launcher was run here or a button was pressed instead.
        int deploys = _launcher.Runs.Count(run => run.Launcher == "deploy");
        if (runsTheLauncherItself)
            Assert.True(deploys == 1,
                $"{scenarioName}: with no window to press, the launcher is run directly — it ran {deploys} times");
        else
            Assert.True(deploys == 0,
                $"{scenarioName}: a window was open, so the window's own Deploy is what runs — " +
                $"the launcher ran {deploys} times");
    }

    private static void AssertReply(JsonObject scenario, AssistToolAnswer? toolAnswer, List<string> transcript)
    {
        if (scenario["expectReply"] is not JsonNode expectReply) return;
        string expected = Sentence(expectReply.ToString());

        if (toolAnswer is not null)
        {
            Assert.Equal(expected, toolAnswer.Summary);
            return;
        }
        // An approval case names its reply through the transcript instead.
        // Asserted rather than skipped: a skipped assertion is what #141 was.
        Assert.Contains(transcript, line => line.Contains(expected, StringComparison.Ordinal));
    }

    /// <summary>Both ordered transcript checks, so a case can use either.</summary>
    private static void AssertTranscript(JsonObject scenario, string scenarioName, List<string> transcript)
    {
        if (scenario["expectTranscriptContains"] is JsonArray contains)
        {
            int searchedFrom = 0;
            foreach (var entry in contains)
            {
                var (speaker, wanted) = SpeakerAndSentence(entry!.ToString());
                int found = -1;
                for (int i = searchedFrom; i < transcript.Count && found < 0; i++)
                {
                    if (transcript[i].StartsWith(speaker, StringComparison.Ordinal) &&
                        transcript[i].Contains(wanted, StringComparison.Ordinal))
                        found = i;
                }
                Assert.True(found >= 0,
                    $"{scenarioName}: no line in the transcript contains “{wanted}” — it says " +
                    string.Join(" | ", transcript));
                // The SAME line may satisfy the next expectation too, which is
                // the whole point of matching by contains: one reply composes
                // several named sentences — the question, how to answer it, and
                // what has NOT changed — and they are one bubble to a teacher.
                searchedFrom = found;
            }
        }

        if (scenario["expectTranscript"] is not JsonArray expected) return;

        // The named lines must appear IN THIS ORDER — not necessarily next to
        // each other, and not necessarily last. Order is portable; adjacency is
        // not: this app renders tool results differently from the mac and
        // should not be held to its arrangement.
        int from = 0;
        foreach (var entry in expected)
        {
            string wanted = ResolveLine(entry!.ToString());
            int found = -1;
            for (int i = from; i < transcript.Count && found < 0; i++)
                if (transcript[i] == wanted) found = i;
            Assert.True(found >= 0,
                $"{scenarioName}: the transcript never says “{wanted}” — it says " +
                string.Join(" | ", transcript));
            from = found + 1;
        }
    }

    // ---- The contract's names, mapped onto this platform ------------------

    /// <summary>
    /// A phrasing that reaches the named tool without the model — which is what
    /// lets an approval scenario run with no server anywhere near it. Read from
    /// the contract rather than from a list kept here, so the two cannot drift.
    /// </summary>
    private static string PhrasingReaching(string tool)
    {
        foreach (var match in ContractLoader.LoadJson("assist-cases.json")["cardPhrasings"]!["matches"]!.AsArray())
        {
            if (match!["tool"]!.ToString() == tool) return match["phrasing"]!.ToString();
        }
        throw new InvalidOperationException($"No card phrasing reaches {tool}; this scenario needs a model.");
    }

    private static readonly Lazy<JsonObject> AllWording = new(() =>
        JsonNode.Parse(File.ReadAllText(ContractLoader.GetContractPath("assist-wording.json")))!
            ["wording"]!.AsObject());

    /// <summary>
    /// "wording.deployed" to the real sentence, placeholders filled in —
    /// <c>{machine}</c> as this app says it (#720; the mac's
    /// <c>sentence(named:)</c> fills it with <c>MachineWord.filling</c>).
    /// </summary>
    private static string Sentence(string named)
    {
        string key = named.StartsWith("wording.", StringComparison.Ordinal) ? named["wording.".Length..] : named;
        var found = AllWording.Value[key]
            ?? throw new InvalidOperationException($"No sentence called {key} in assist-wording.json");
        return MachineWord.Fill(found.GetValue<string>())
            .Replace("{course}", Course, StringComparison.Ordinal)
            .Replace("{section}", SectionNumber.ToString(), StringComparison.Ordinal)
            .Replace("{page}", PageInTheSentence.Value ?? "Unit 1, Day 1", StringComparison.Ordinal);
    }

    /// <summary>
    /// The page this case's Open in Obsidian names (<c>given.obsidianPage</c>,
    /// #690), for <see cref="Sentence"/>, which every expectation resolves
    /// through and which is static. Async-local, so it follows the one case
    /// that set it through its awaits and no other.
    /// </summary>
    private static readonly AsyncLocal<string?> PageInTheSentence = new();

    /// <summary>
    /// "assistant: wording.deployWasCancelled" split into who said it and what
    /// they said, with a <c>wording.</c> name resolved to the real sentence.
    /// </summary>
    /// <remarks>
    /// The speaker is matched as a PREFIX and the sentence as a substring,
    /// SEPARATELY — the trailing ": " stays with the speaker. Resolving the
    /// whole thing and asking whether the line contains it would demand that
    /// the sentence follow the speaker immediately, which is exactly what a
    /// composed reply does not do: "tool(x): Re-dated 1 class.\n\nShould this
    /// be a new website…" contains the sentence, and does not contain
    /// "tool(x): Should this be a new website…".
    /// </remarks>
    private static (string Speaker, string Sentence) SpeakerAndSentence(string line)
    {
        int split = line.IndexOf(": ", StringComparison.Ordinal);
        if (split < 0) return ("", line);
        string speaker = line[..(split + 2)];
        string rest = line[(split + 2)..];
        // A literal that is not a `wording.` name is matched AS WRITTEN, which
        // is how a case anchors later expectations to a particular TURN.
        return (speaker, rest.StartsWith("wording.", StringComparison.Ordinal) ? Sentence(rest) : rest);
    }

    private static string ResolveLine(string line)
    {
        int split = line.IndexOf(": ", StringComparison.Ordinal);
        if (split < 0) return line;
        string rest = line[(split + 2)..];
        return rest.StartsWith("wording.", StringComparison.Ordinal)
            ? line[..(split + 2)] + Sentence(rest)
            : line;
    }

    // ---- The world one case runs in --------------------------------------

    /// <summary>
    /// A stand-in for a section window, which records the ORDER of what the
    /// assistant did to it — its preview, and its Deploy.
    /// </summary>
    /// <remarks>
    /// The order is the point. Stopping, writing and starting can all happen
    /// and still be wrong: a preview stopped AFTER the pages were rewritten was
    /// serving a half-changed site in between, and the teacher's next refresh
    /// is a race they cannot see they are in. So a "write" is noted the moment
    /// the watched page changes on disk, and a case reads the events back as a
    /// sequence rather than as a set.
    /// </remarks>
    private sealed class FakeSectionWindow
    {
        public List<string> Events { get; } = new();

        private string? _watchedPath;
        private string? _textWhenWatched;

        /// <summary>Watch a page, so a change to it lands in the sequence as "write".</summary>
        public void Watch(string path)
        {
            _watchedPath = path;
            _textWhenWatched = Read(path);
        }

        public void Note(string name)
        {
            NoteWriteIfItHappened();
            Events.Add(name);
        }

        private void NoteWriteIfItHappened()
        {
            if (_watchedPath is null || Events.LastOrDefault() == "write") return;
            string? now = Read(_watchedPath);
            if (now == _textWhenWatched) return;
            _textWhenWatched = now;
            Events.Add("write");
        }

        private static string? Read(string path)
        {
            try { return File.ReadAllText(path); } catch { return null; }
        }
    }

    /// <summary>
    /// Never answers, unless the case scripts <c>given.modelReply</c> (#411):
    /// then that WHOLE reply answers the FIRST request — <c>finishReason</c> plus
    /// either a <c>toolCall</c> (its <c>arguments</c> as the model's own TEXT,
    /// so a half-written call can be scripted; "{course}" is the fixture's
    /// course) or <c>content</c>. Every later request is answered with plain
    /// text, as the mac's runner does since #610 (#690): a hand-back that
    /// stopped ending the turn would otherwise ask again for ever.
    ///
    /// <para>When <c>given.modelReplyAnswers</c> is <c>"everyRequest"</c>
    /// (#689, #720) the reply answers EVERY request up to a FUSE well past
    /// <c>assistantLapLimit.mostModelRequestsPerTurn</c> — three times it, plus
    /// two, as the mac serves — and plain text after, so an agent without the
    /// cap fails on the count rather than hanging.</para>
    /// </summary>
    private sealed class ScriptedModel : IChatModel
    {
        private readonly JsonObject? _reply;
        private readonly int _answered;

        public ScriptedModel(JsonObject? modelReply = null, string? answers = null)
        {
            _reply = modelReply;
            _answered = answers switch
            {
                null => 1,
                "everyRequest" => Fuse,
                var other => throw new InvalidOperationException($"modelReplyAnswers {other}"),
            };
        }

        /// <summary>How many requests an <c>everyRequest</c> reply answers before plain text.</summary>
        private static int Fuse =>
            ContractLoader.LoadJson("shared-rules.json")["assistantLapLimit"]!["mostModelRequestsPerTurn"]!.GetValue<int>() * 3 + 2;

        /// <summary>
        /// How many requests reached the engine over the whole conversation —
        /// the contract's <c>expectModelRequests</c>. A transcript cannot show
        /// an ABSENCE, so this is what proves the model was never asked (#305).
        /// </summary>
        public int Requests { get; private set; }

        public Task<ModelReply?> Ask(JsonArray messages, JsonArray tools, CancellationToken cancellation)
        {
            Requests++;
            if (_reply is null) return Task.FromResult<ModelReply?>(null);
            // The scripted reply answers the FIRST request only (or, for
            // everyRequest, up to the fuse); every later one is plain text, as
            // the mac's runner does since #610: a suite must not depend on the
            // cap it checks, so a hand-back regression fails on the count.
            if (Requests > _answered)
                return Task.FromResult<ModelReply?>(new ModelReply(
                    new JsonObject { ["role"] = "assistant", ["content"] = "Here it is." }, "stop"));

            var message = new JsonObject { ["role"] = "assistant" };
            if (_reply["toolCall"] is JsonObject call)
            {
                message["tool_calls"] = new JsonArray(new JsonObject
                {
                    ["id"] = "call-scripted",
                    ["type"] = "function",
                    ["function"] = new JsonObject
                    {
                        ["name"] = call["name"]!.ToString(),
                        ["arguments"] = call["arguments"]!.ToString().Replace("{course}", Course, StringComparison.Ordinal),
                    },
                });
            }
            if (_reply["content"] is JsonNode content) message["content"] = content.ToString();
            string finish = _reply["finishReason"]?.ToString() ?? "stop";
            return Task.FromResult<ModelReply?>(new ModelReply(message, finish));
        }
    }

    /// <summary>
    /// The REAL tools, reached the way <c>plantoir-mcp</c> reaches them.
    /// </summary>
    /// <remarks>
    /// <para>Reflection over <see cref="PlantoirTools"/> rather than starting
    /// the server and speaking JSON-RPC to it: driving <c>plantoir-mcp</c> over
    /// stdio works and leaves a process holding <c>Plantoir.Core.dll</c> open if
    /// anything goes wrong, which then fails the NEXT build with a lock error
    /// that reads as "the app is open" when the app is not open at all. The
    /// same trade <see cref="AssistSurfaceContractTests"/> makes, for the same
    /// reason.</para>
    ///
    /// <para>An argument the tool does not declare is DROPPED, as the SDK's own
    /// binder drops it — <c>AssistAgent.RunTool</c> sets <c>preview</c> on tools
    /// that do not all take it. An argument that IS declared and cannot be
    /// converted throws instead of being dropped, because a runner that quietly
    /// drops one is the failure #141 was about.</para>
    /// </remarks>
    internal sealed class RealTools : IToolServer
    {
        private readonly PlantoirTools _tools;
        private readonly AssistWorkspace _workspace;
        private readonly Dictionary<string, MethodInfo> _served = new(StringComparer.Ordinal);

        public RealTools(AssistWorkspace workspace)
        {
            _workspace = workspace;
            _tools = new PlantoirTools(workspace);
            foreach (var method in typeof(PlantoirTools).GetMethods(BindingFlags.Public | BindingFlags.Instance))
            {
                var attribute = method.GetCustomAttribute<McpServerToolAttribute>();
                if (attribute is null) continue;
                // The SDK falls back to the method name when the attribute
                // gives none, and matching that keeps a tool declared without a
                // Name reachable rather than silently missing.
                _served[attribute.Name ?? method.Name] = method;
            }
        }

        public async Task<AssistToolAnswer> CallTool(string name, JsonObject arguments,
                                                     Action<string>? progress = null,
                                                     CancellationToken cancellation = default)
        {
            if (!_served.TryGetValue(name, out var method))
                throw new InvalidOperationException(
                    $"The contract asks for a tool this server does not serve: {name}");

            object? returned;
            var topBefore = _workspace.TopOfTheUndoList;
            try { returned = method.Invoke(_tools, Bind(method, arguments, cancellation)); }
            catch (TargetInvocationException wrapped) when (wrapped.InnerException is not null)
            {
                throw wrapped.InnerException;
            }

            if (returned is Task running)
            {
                await running;
                returned = running.GetType().GetProperty("Result")?.GetValue(running);
            }

            return returned switch
            {
                // What plantoir-mcp's request filter adds after every call (#489).
                CallToolResult result => Answer(PlantoirTools.AfterCall(_workspace, topBefore, result)),
                string said => AssistToolAnswer.Same(said),
                null => throw new InvalidOperationException(
                    $"{name} answered with nothing this runner can read."),
                _ => throw new InvalidOperationException(
                    $"{name} answers with {returned.GetType().Name}, which this runner cannot read."),
            };
        }

        /// <summary>The two halves, read apart exactly as <c>McpClient</c> reads them.</summary>
        private static AssistToolAnswer Answer(CallToolResult result)
        {
            var text = new System.Text.StringBuilder();
            foreach (var block in result.Content)
                if (block is TextContentBlock piece) text.AppendLine(piece.Text);
            string detail = text.ToString().TrimEnd();

            // The SAME reader McpClient uses, so a _meta key added for the
            // window (#440's nextClass) cannot be read there and missed here.
            return AssistToolAnswer.FromResult(detail, result.Meta);
        }

        private static object?[] Bind(MethodInfo method, JsonObject arguments, CancellationToken cancellation)
        {
            var parameters = method.GetParameters();
            var bound = new object?[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
            {
                var parameter = parameters[i];
                if (parameter.ParameterType == typeof(CancellationToken))
                {
                    bound[i] = cancellation;
                    continue;
                }
                if (parameter.ParameterType == typeof(IProgress<ProgressNotificationValue>))
                {
                    bound[i] = new Progress<ProgressNotificationValue>();
                    continue;
                }

                // Matched EXACTLY, because the arguments the server receives are
                // a case-sensitive JSON object. Matching loosely here would let
                // a case send "Course" and pass, while the same call over
                // JSON-RPC dropped it.
                JsonNode? given = null;
                foreach (var (key, value) in arguments)
                    if (string.Equals(key, parameter.Name, StringComparison.Ordinal)) given = value;

                if (given is null)
                {
                    // A parameter with no default is REQUIRED, and a required
                    // argument that never arrived is a fault in the case rather
                    // than an empty string to carry on with: over the wire the
                    // SDK refuses the call, and a runner that quietly passed
                    // null would answer some refusal about a course called ""
                    // and let the case assert against it.
                    if (!parameter.HasDefaultValue)
                        throw new InvalidOperationException(
                            $"{method.Name} requires {parameter.Name}, and the call did not send it.");
                    bound[i] = parameter.DefaultValue;
                    continue;
                }

                // With the SDK's own options, as the wire binds: a card sends
                // every argument as a string (AssistCardCommand.ToJsonObject),
                // and the real server reads "1" as an int (MEASURED with #530,
                // plantoir-mcp.exe over stdio: plan_make_room_for_classes with
                // "unit":"1" answered the tool's own timetable refusal, not a
                // binding error). Plain
                // Deserialize refused it, so no make-room card scenario could
                // run here until then.
                try { bound[i] = given.Deserialize(parameter.ParameterType, McpJsonUtilities.DefaultOptions); }
                catch (JsonException error)
                {
                    throw new InvalidOperationException(
                        $"{method.Name} takes {parameter.Name} as {parameter.ParameterType.Name}, " +
                        $"and the call sent {given.ToJsonString()}: {error.Message}");
                }
            }
            return bound;
        }
    }

    // ---- StartDeployInAppAsync: the assistant must say the REAL outcome ---
    //
    // documentation/12-windows-app.md: DeployForAsync used to resolve the
    // instant the click was dispatched, so RunTool always answered with the
    // unconditional AssistWording.Deployed — success or not. These wire the
    // production seam itself, with no tool server in reach: deploy_section is
    // answered by the window, and NoTools proves it never falls through.

    /// <summary>Reached only by a bug: these three cases never call a tool.</summary>
    private sealed class NoTools : IToolServer
    {
        public Task<AssistToolAnswer> CallTool(string name, JsonObject arguments,
                                               Action<string>? progress = null,
                                               CancellationToken cancellation = default)
            => throw new InvalidOperationException($"The window should have answered this, not {name}.");
    }

    [Fact]
    public async Task DeploySection_SucceedsWhenAsyncSeamReportsSuccess()
    {
        var agent = new AssistAgent(new ScriptedModel(), new NoTools(), new JsonArray(), Course, SectionNumber)
        { CourseNoun = Plantoir.Core.Models.ClassNoun.Class,
            SectionIsBusy = () => false,
            PreviewIsShowing = () => false,
            StartDeployInAppAsync = () => Task.FromResult<string?>(
                AssistWording.Deployed(Course, SectionNumber.ToString())),
        };

        var answer = await agent.RunTool(DeployCall(), new List<AssistAgent.Line>(), CancellationToken.None);

        Assert.Equal(AssistWording.Deployed(Course, SectionNumber.ToString()), answer.Summary);
    }

    [Fact]
    public async Task DeploySection_ReportsFailureWhenAsyncSeamReportsFailure()
    {
        var agent = new AssistAgent(new ScriptedModel(), new NoTools(), new JsonArray(), Course, SectionNumber)
        { CourseNoun = Plantoir.Core.Models.ClassNoun.Class,
            SectionIsBusy = () => false,
            PreviewIsShowing = () => false,
            // The deploy actually ran and failed — the outcome the old,
            // unconditional wording could never produce.
            StartDeployInAppAsync = () => Task.FromResult<string?>(
                AssistWording.DeployDidNotFinish(Course, SectionNumber.ToString())),
        };

        var answer = await agent.RunTool(DeployCall(), new List<AssistAgent.Line>(), CancellationToken.None);

        Assert.Equal(AssistWording.DeployDidNotFinish(Course, SectionNumber.ToString()), answer.Summary);
        Assert.DoesNotContain("is deployed", answer.Summary);
    }

    [Fact]
    public async Task DeploySection_FallsBackToDidNotFinishWhenAsyncSeamReturnsNull()
    {
        // Null means "the deploy never actually ran" (refused, already busy, an
        // exception before it started) — the fallback must never be the success
        // wording, which is exactly the bug being closed.
        var agent = new AssistAgent(new ScriptedModel(), new NoTools(), new JsonArray(), Course, SectionNumber)
        { CourseNoun = Plantoir.Core.Models.ClassNoun.Class,
            SectionIsBusy = () => false,
            PreviewIsShowing = () => false,
            StartDeployInAppAsync = () => Task.FromResult<string?>(null),
        };

        var answer = await agent.RunTool(DeployCall(), new List<AssistAgent.Line>(), CancellationToken.None);

        Assert.Equal(AssistWording.DeployDidNotFinish(Course, SectionNumber.ToString()), answer.Summary);
    }

    private static JsonObject DeployCall() => new()
    {
        ["id"] = "call-1",
        ["function"] = new JsonObject { ["name"] = "deploy_section", ["arguments"] = "{}" },
    };
}
