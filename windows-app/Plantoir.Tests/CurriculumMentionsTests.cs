using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ModelContextProtocol.Protocol;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Assist;
using Plantoir.Core.Undo;
using Plantoir.Mcp;

namespace Plantoir.Tests;

/// <summary>
/// Pointing a page at the curriculum expectations it actually covers.
/// </summary>
public sealed class CurriculumMentionsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(),
        "plantoir-curriculum-" + Guid.NewGuid().ToString("N"));
    private readonly FakeLauncher _launcher = new();

    public CurriculumMentionsTests()
    {
        string course = Path.Combine(_folder, "courses", "ADA1O");
        Directory.CreateDirectory(Path.Combine(course, "section1", "All Classes"));
        Directory.CreateDirectory(Path.Combine(course, "Curriculum"));
        File.WriteAllText(Path.Combine(_folder, "preview.ps1"), "# marker");
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), "# marker");
        Directory.CreateDirectory(Path.Combine(course, "Concepts"));
        Settings(null, "All Classes");

        Expectation("A1.1", "use a variety of print and non-print sources to generate and focus ideas");
        Expectation("A2.2", "use a variety of drama conventions to develop character and atmosphere");
        // Not an expectation: a strand heading, which must never be offered.
        File.WriteAllText(Path.Combine(course, "Curriculum", "A1. The Creative Process.md"),
            "---\npublishForSection1: true\n---\nThe strand heading.\n");
    }

    /// <summary>The course's settings, with the form of its connections (null: none recorded) and its class folders.</summary>
    private void Settings(string? connections, params string[] classFolders)
    {
        var settings = new JObject
        {
            ["course_code"] = "ADA1O", ["course_name"] = "Drama", ["deploy_target"] = "netlify", ["num_sections"] = 1,
            ["shared_folders"] = new JArray("Curriculum", "Concepts"), ["per_section_folders"] = new JArray(classFolders),
            ["per_section_files"] = new JArray(), ["section_numbers"] = new JArray(1),
        };
        if (connections is not null) settings["curriculum_connections"] = connections;
        File.WriteAllText(Path.Combine(_folder, "courses", "ADA1O", "course_config.json"), settings.ToString());
    }

    private void Expectation(string code, string text) =>
        File.WriteAllText(Path.Combine(_folder, "courses", "ADA1O", "Curriculum", code + ".md"),
            $"---\npublishForSection1: true\ntranscludeTitleSize: h4\n---\n{text} ^text\n");

    private string ActivityPath(string title) =>
        Path.Combine(_folder, "courses", "ADA1O", "Concepts", title + ".md");

    /// <summary>A page a class links to: connections never go on the class page itself (ruling 145).</summary>
    private void Activity(string title, string body) =>
        File.WriteAllText(ActivityPath(title), $"---\ntitle: {title}\npublish: true\n---\n{body}");

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private AssistWorkspace Open() => new(_folder, _launcher);

    // ---- Reading the curriculum out ---------------------------------------

    [Fact]
    public void ExpectationsComeBackWithTheirWording()
    {
        var found = Open().CurriculumExpectations(
            Open().Course("ADA1O"), 1);

        // The wording is the point: matching an expectation to a lesson is a
        // judgement about meaning, and a code alone cannot be judged.
        Assert.Equal(new[] { "A1.1", "A2.2" }, found.Select(e => e.Code));
        Assert.Contains("print and non-print sources", found[0].Text);
        // The ^text anchor is stripped — it is Obsidian plumbing, not wording.
        Assert.DoesNotContain("^text", found[0].Text);
    }

    [Fact]
    public void StrandHeadingsAreNotExpectations()
    {
        var found = Open().CurriculumExpectations(Open().Course("ADA1O"), 1);

        // "A1. The Creative Process" is a strand heading, not something a
        // lesson can point at. Only leaf codes like A1.1 count.
        Assert.DoesNotContain(found, e => e.Code.Contains("Creative"));
        Assert.All(found, e => Assert.Matches(@"^[A-Za-z]\d+\.\d+$", e.Code));
    }

    // ---- Planning ---------------------------------------------------------

    [Fact]
    public void ThePlanQuotesWhatEachExpectationSays()
    {
        Activity("Movement Concepts", "## Agenda\n\n1. Work.\n");

        var plan = Open().PlanCurriculumMentions("ADA1O", 1, "Movement Concepts", new[] { "A2.2" });

        string described = plan.Describe();
        Assert.Contains("A2.2", described);
        // So the teacher can tell whether it fits without going to look it up.
        Assert.Contains("drama conventions", described);
    }

    [Fact]
    public void ACodeThatIsNotAnExpectationIsNamedRatherThanDropped()
    {
        Activity("Movement Concepts", "Body.\n");

        var plan = Open().PlanCurriculumMentions("ADA1O", 1, "Movement Concepts", new[] { "A2.2", "Z9.9" });

        Assert.Equal("Z9.9", Assert.Single(plan.Unknown));
        // Silently dropping it would leave the teacher believing it was added.
        Assert.Contains("Z9.9 is not an expectation", plan.Describe());
    }

    [Fact]
    public void AnExpectationAlreadyOnThePageIsLeftAlone()
    {
        Activity("Movement Concepts", "%%curriculum-start%%\n![[A2.2]]\n%%curriculum-end%%\n");

        var plan = Open().PlanCurriculumMentions("ADA1O", 1, "Movement Concepts", new[] { "A2.2" });

        Assert.True(plan.ChangesNothing);
        Assert.Equal("A2.2", Assert.Single(plan.AlreadyThere));
    }

    // ---- Writing ----------------------------------------------------------

    /// <summary>
    /// #899 W7b2-10 (review 1 L3): a mention that is already on the page
    /// changes nothing, so the action makes no step and writes nothing, not
    /// even its backup.
    /// </summary>
    [Fact]
    public void AMentionAlreadyOnThePageMakesNoStepAndNoWrite()
    {
        Activity("Movement Concepts", "We moved.\n\n![[A2.2]]\n");
        string list = Path.Combine(_folder, "state-undo");
        var workspace = new AssistWorkspace(_folder, _launcher)
        {
            UndoList = new Plantoir.Core.Undo.UndoForThisProcess(list, null),
        };
        List<string> before = WindowsActionsOnTheMacFixture.EveryFileBut(_folder, list);

        var plan = workspace.PlanCurriculumMentions("ADA1O", 1, "Movement Concepts", new[] { "A2.2" });
        var result = workspace.ApplyCurriculumMentions(plan);

        Assert.True(result.Succeeded, result.Message);
        Assert.Equal(0, WindowsActionsOnTheMacFixture.Begins(list));
        Assert.Equal(before, WindowsActionsOnTheMacFixture.EveryFileBut(_folder, list));
    }

    [Fact]
    public void TransclusionsGoInsideTheCurriculumMarkers()
    {
        Activity("Movement Concepts", "## Agenda\n\n1. Work.\n\n## Things to do before our next class\n\n- [ ] Read.\n");

        var workspace = Open();
        var plan = workspace.PlanCurriculumMentions("ADA1O", 1, "Movement Concepts", new[] { "A1.1", "A2.2" });
        workspace.ApplyCurriculumMentions(plan);

        string text = File.ReadAllText(ActivityPath("Movement Concepts"));
        // The markers matter: a course installed without curriculum has this
        // whole block stripped at build time, so a transclusion outside them
        // would leave a dangling reference on the site.
        int start = text.IndexOf("%%curriculum-start%%", StringComparison.Ordinal);
        int end = text.IndexOf("%%curriculum-end%%", StringComparison.Ordinal);
        Assert.True(start > 0 && end > start);
        Assert.InRange(text.IndexOf("![[A1.1]]", StringComparison.Ordinal), start, end);
        Assert.InRange(text.IndexOf("![[A2.2]]", StringComparison.Ordinal), start, end);
    }

    [Fact]
    public void ANewBlockGoesBeforeTheThingsToDoList()
    {
        Activity("Movement Concepts", "## Agenda\n\n1. Work.\n\n## Things to do before our next class\n\n- [ ] Read.\n");

        var workspace = Open();
        var plan = workspace.PlanCurriculumMentions("ADA1O", 1, "Movement Concepts", new[] { "A1.1" });
        workspace.ApplyCurriculumMentions(plan);

        string text = File.ReadAllText(ActivityPath("Movement Concepts"));
        // The curriculum note belongs with the lesson, not after the homework.
        Assert.True(text.IndexOf("%%curriculum-start%%", StringComparison.Ordinal) <
                    text.IndexOf("## Things to do", StringComparison.Ordinal));
    }

    /// <summary>
    /// A connection on a page already is added to, and its opening line is
    /// left exactly as it was: an existing page is never rewritten.
    /// </summary>
    [Fact]
    public void AnExistingBlockIsAddedToRatherThanReplaced()
    {
        const string openingLine = "## Curriculum connection";
        Activity("Movement Concepts",
            $"%%curriculum-start%%\n{openingLine}\n\n![[A1.1]]\n%%curriculum-end%%\n");

        var workspace = Open();
        var plan = workspace.PlanCurriculumMentions("ADA1O", 1, "Movement Concepts", new[] { "A2.2" });
        workspace.ApplyCurriculumMentions(plan);

        string text = File.ReadAllText(ActivityPath("Movement Concepts"));
        Assert.Contains("![[A1.1]]", text);      // what was there stays
        Assert.Contains("![[A2.2]]", text);
        // One block, not two: a second set of markers would build as two
        // separate curriculum notes on the same page.
        Assert.Equal(2, text.Split("%%curriculum-start%%").Length);
        Assert.Equal(2, text.Split("%%curriculum-end%%").Length);
        Assert.Contains($"%%curriculum-start%%\n{openingLine}\n\n![[A1.1]]\n", text);
    }

    // ---- The Mac's block (#1039) ------------------------------------------

    /// <summary>
    /// A new block is the Mac's, byte for byte. The case is the Mac's own
    /// <c>addCurriculumMentions</c> run on a fixture and written down in
    /// <c>contracts/undo-action-steps.json</c>: the page before, and the page
    /// after with its <c>## Curriculum connection</c> block.
    /// </summary>
    [Fact]
    public void ANewBlockIsTheBlockTheMacWrites()
    {
        JsonElement macStep = ContractLoader.LoadDocument("undo-action-steps.json").RootElement
            .GetProperty("steps").EnumerateArray()
            .Single(step => step.GetProperty("action").GetString() == "addCurriculumMentions");
        JsonElement macFile = Assert.Single(macStep.GetProperty("files").EnumerateArray());
        string before = macFile.GetProperty("before").GetString()!;
        string after = macFile.GetProperty("after").GetString()!;
        string code = Regex.Match(after, @"!\[\[([^\]]+)\]\]").Groups[1].Value;
        Assert.Equal("A1.1", code);   // an expectation this fixture's course has
        File.WriteAllText(ActivityPath("Loops"), before);

        var workspace = Open();
        var plan = workspace.PlanCurriculumMentions("ADA1O", 1, "Loops", new[] { code });
        workspace.ApplyCurriculumMentions(plan);

        Assert.Equal(after, File.ReadAllText(ActivityPath("Loops")));
    }

    [Fact]
    public void ApplyingBacksUpFirstAndChangesNoVisibility()
    {
        Activity("Movement Concepts", "Body.\n");

        var workspace = Open();
        var plan = workspace.PlanCurriculumMentions("ADA1O", 1, "Movement Concepts", new[] { "A1.1" });
        var result = workspace.ApplyCurriculumMentions(plan);

        Assert.True(result.Succeeded);
        Assert.NotNull(result.BackupPath);
        Assert.Contains("publish: true", File.ReadAllText(ActivityPath("Movement Concepts")));
        Assert.Contains("no page's visibility changes", plan.Describe());
    }

    // ---- The connection the page has (#1070, rulings 145 and 234) ----------

    private static JsonNode Assistant =>
        ContractLoader.LoadJson("shared-rules.json")["curriculumRules"]!["connectionForms"]!["assistant"]!;

    private static bool AreTheBytes(string text, string file) =>
        Encoding.UTF8.GetBytes(text).AsSpan().SequenceEqual(File.ReadAllBytes(file));

    /// <summary>
    /// Every <c>assistant.cases</c> row on a real page of a course whose
    /// setting is the row's: what is written, to the byte, then Undo and Redo,
    /// to the byte. The answer speaks of the markers only when they were put
    /// in: a connection that was there may have none.
    /// </summary>
    [Fact]
    public void EveryAssistantCaseIsWrittenUndoneAndRedoneToTheByte()
    {
        JsonArray cases = Assistant["cases"]!.AsArray();
        Assert.True(cases.Count >= 15, $"assistant.cases has shrunk to {cases.Count} cases");
        foreach (string code in new[] { "B1.1", "B1.2" }) Expectation(code, "share findings clearly");
        var list = new UndoForThisProcess(Path.Combine(_folder, "state-undo"), null);
        // The assistant's own window: an outside assistant's change makes no step.
        var workspace = new AssistWorkspace(_folder, _launcher) { Surface = AssistSurface.LocalWindow, UndoList = list };
        int number = 0;
        foreach (JsonNode? one in cases)
        {
            string name = one!["name"]!.ToString(), text = one["text"]!.ToString(), after = one["after"]!.ToString();
            List<string> codes = one["codes"]!.AsArray().Select(code => code!.ToString()).ToList();
            string title = $"Case {++number}";
            Settings(one["setting"]!.ToString(), "All Classes");
            File.WriteAllText(ActivityPath(title), text);

            CurriculumMentionsPlan plan = workspace.PlanCurriculumMentions("ADA1O", 1, title, codes);
            Assert.True(codes.SequenceEqual(plan.Adding.Select(expectation => expectation.Code)), name);
            AssistResult result = workspace.ApplyCurriculumMentions(plan);

            Assert.True(result.Succeeded, $"{name}: {result.Message}");
            Assert.True(AreTheBytes(after, ActivityPath(title)),
                $"{name}\nexpected:\n{after}\nwritten:\n{File.ReadAllText(ActivityPath(title))}");
            bool madeAConnection = after.Split("%%curriculum-start%%").Length > text.Split("%%curriculum-start%%").Length;
            Assert.True(madeAConnection == !plan.HasBlockAlready, name);
            Assert.True(madeAConnection == result.Message.Contains("curriculum markers", StringComparison.Ordinal), $"{name}: {result.Message}");

            Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
            Assert.True(AreTheBytes(text, ActivityPath(title)), name + ", undone");
            Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
            Assert.True(AreTheBytes(after, ActivityPath(title)), name + ", redone");
        }
    }

    /// <summary>
    /// Every <c>assistant.classPageCases</c> row, through both tools: on a
    /// class page each answers ruling 145's sentence and nothing else happens,
    /// no copy of the course, no step, no write; the plan offers no Go. Any
    /// other page is written to.
    /// </summary>
    [Fact]
    public void EveryClassPageCaseIsRefusedByBothToolsWithNothingDone()
    {
        string refusal = Assistant["onAClassPage"]!.ToString();
        Assert.Equal(refusal, AssistWording.CurriculumConnectionsGoOnActivities);
        JsonArray cases = Assistant["classPageCases"]!.AsArray();
        Assert.True(cases.Count >= 4, $"assistant.classPageCases has shrunk to {cases.Count} cases");
        int number = 0;
        foreach (JsonNode? one in cases)
        {
            string path = one!["path"]!.ToString();
            Settings(null, one["classFolders"]!.AsArray().Select(folder => folder!.ToString()).ToArray());
            string page = Path.Combine(_folder, "courses", "ADA1O", path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(page)!);
            File.WriteAllText(page, "Words.\n");
            string listFolder = Path.Combine(_folder, $"state-undo-{++number}");
            var workspace = new AssistWorkspace(_folder, _launcher) { Surface = AssistSurface.LocalWindow, UndoList = new UndoForThisProcess(listFolder, null) };
            var tools = new PlantoirTools(workspace);
            List<string> before = WindowsActionsOnTheMacFixture.EveryFileBut(_folder, listFolder);

            CallToolResult planned = tools.PlanCurriculumMentions("ADA1O", 1, "courses/ADA1O/" + path, "A1.1");
            Assert.Equal(before, WindowsActionsOnTheMacFixture.EveryFileBut(_folder, listFolder));
            CallToolResult added = tools.AddCurriculumMentions("ADA1O", 1, "courses/ADA1O/" + path, "A1.1");

            bool isAPlan = planned.Meta?[AssistToolAnswer.IsPlanKey]?.GetValue<bool>() == true;
            if (one["refused"]!.GetValue<bool>())
            {
                foreach (CallToolResult answered in new[] { planned, added })
                {
                    Assert.Equal(refusal, answered.Summary());
                    Assert.Equal(refusal, answered.Detail());
                }
                Assert.False(isAPlan, path);
                Assert.Null(workspace.ConversationBackupPath);
                Assert.Equal(0, WindowsActionsOnTheMacFixture.Begins(listFolder));
                Assert.Equal(before, WindowsActionsOnTheMacFixture.EveryFileBut(_folder, listFolder));
            }
            else
            {
                Assert.True(isAPlan, $"{path}: {planned.Summary()}");
                Assert.Contains("![[A1.1]]", File.ReadAllText(page));
                Assert.Equal(1, WindowsActionsOnTheMacFixture.Begins(listFolder));
            }
        }
    }

    /// <summary>One expectation asked for twice, typed two ways, is added once, as on the Mac.</summary>
    [Fact]
    public void OneExpectationTypedTwoWaysIsAddedOnce()
    {
        Activity("Movement Concepts", "Body.\n");

        var plan = Open().PlanCurriculumMentions("ADA1O", 1, "Movement Concepts", new[] { "a2.2", "A2.2" });

        Assert.Equal("A2.2", Assert.Single(plan.Adding).Code);
    }
}
