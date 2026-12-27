using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.SharedMedia;
using Plantoir.Core.Undo;
using Plantoir.Mcp;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// The last step of Classes ▸ Roll Over… (#957, #958; the mac's
/// <c>RollOverLastStepTests</c>): every change is a row before any is made,
/// and a rollover that cannot finish has changed nothing and says which
/// record. The cases are <c>shared-rules.json</c> →
/// <c>subjectMenus.rollOverSheet</c>: <c>lastStep</c> and
/// <c>whenItCannotFinish</c>.
/// <para>In the <c>ProcessEnvironment</c> collection: it sets <c>PLANTOIR_BUILD_ROOT</c>.</para>
/// </summary>
[Collection(ProcessEnvironment.Name)]
public sealed class RollOverLastStepTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string LastYear = """{"site_id": "last-year", "name": "last-year"}""";

    private readonly UndoScribe _scribe = new();
    private readonly string _buildRoot = Directory.CreateTempSubdirectory("plantoir-builds").FullName;
    private readonly string? _before = Environment.GetEnvironmentVariable("PLANTOIR_BUILD_ROOT");

    // ---- Computed properties -------------------------------------------------------

    private static JsonNode Sheet => SubjectMenusContractTests.Rule["rollOverSheet"]!;
    private string Folder => _scribe.FullPath("A", "");
    private string Course => Path.Combine(Folder, "courses", "ICS3U");
    private string Record => Path.Combine(Course, ".publish_state", "section1.published-pages");
    private string Fragment => Path.Combine(Record, "20260601T120000Z-netlify.json");
    private string Netlify => Path.Combine(Course, ".netlify_sites", "section1.json");
    private string Older => Path.Combine(Course, ".merged_output", "section1", ".netlify_site.json");
    private string OlderInTheBuildRoot => Path.Combine(BuildOutputLocation.ForSection(_buildRoot, "ICS3U", 1), ".netlify_site.json");
    private string Day2 => Path.Combine(Course, "section1", "All Classes", "Unit 1, Day 2.md");

    // ---- Initializer ---------------------------------------------------------------

    public RollOverLastStepTests()
    {
        Environment.SetEnvironmentVariable("PLANTOIR_BUILD_ROOT", _buildRoot);
        Lay(Path.Combine(Folder, Plantoir.Core.Models.Workspace.MarkerLauncher), "# marker");
        Lay(Path.Combine(Folder, "deploy.ps1"), "# marker");
        Lay(Path.Combine(Course, "course_config.json"), """
            { "course_code": "ICS3U", "course_name": "A course", "deploy_target": "netlify", "num_sections": 1,
              "per_section_folders": ["All Classes"], "per_section_files": [], "section_numbers": [1] }
            """);
        foreach (string title in new[] { "Unit 1, Day 1", "Unit 1, Day 2" })
            Lay(Path.Combine(Course, "section1", "All Classes", title + ".md"),
                "---\ndraft: false\ncreated: 2026-09-08T07:00:00.000-0400\n---\nBody.\n");
        TimetableMemory.Write(Folder, "ICS3U", 1, new[] { new DateOnly(2026, 9, 8), new DateOnly(2026, 9, 10) },
                              "typed in by hand", new DateOnly(2026, 9, 8));
        Lay(Fragment, """{"places": ["Concepts/Worksheet"]}""");
        Lay(LinksChecklist.AnsweredPathFor(Course, 1), """{"offered": [], "leftUnticked": []}""");
        Lay(LaterClassesKept.PathFor(Course, 1), """{"answeredAt": "2026-06-01T12:00:00Z", "kept": []}""");
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("PLANTOIR_BUILD_ROOT", _before);
        _scribe.Dispose();
        try { Directory.Delete(_buildRoot, recursive: true); } catch { }
    }

    // ---- Functions -------------------------------------------------------------------

    private static void Lay(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private static string Sentence(string key) => ContractLoader.LoadJson("assist-wording.json")["wording"]![key]!.ToString();

    private AssistToolAnswer RollOver(string website, bool planning, AssistSurface surface = AssistSurface.Menu, UndoSeams? seams = null)
    {
        var tools = new PlantoirTools(new AssistWorkspace(Folder, new FakeLauncher(), undo: new UndoHistory())
        {
            Surface = surface,
            UndoList = new UndoForThisProcess(_scribe.JournalFolder, null, _scribe.Clock),
            UndoDoorOfATest = _scribe.Door(seams),
            MomentOfTheRollover = new DateTime(2026, 9, 8, 7, 0, 0),
        });
        CallToolResult result = (planning
            ? tools.PlanReDateClasses("ICS3U", 1, website: website, rollover: "yes")
            : tools.ReDateClasses("ICS3U", 1, website: website, rollover: "yes")).GetAwaiter().GetResult();
        return AssistToolAnswer.FromResult(result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text ?? "", result.Meta);
    }

    private void PutTheDatesRight() =>
        new PlantoirTools(new AssistWorkspace(Folder, new FakeLauncher(), undo: new UndoHistory())
        {
            UndoList = new UndoForThisProcess(_scribe.JournalFolder, null, _scribe.Clock), UndoDoorOfATest = _scribe.Door(),
        }).ReDateClasses("ICS3U", 1).GetAwaiter().GetResult();

    /// <summary>Every file and folder of the course, with each file's bytes: a folder left behind is seen too.</summary>
    private SortedDictionary<string, string> Everything()
    {
        var found = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string path in Directory.EnumerateDirectories(Course, "*", SearchOption.AllDirectories)) found[path] = "a folder";
        foreach (string path in Directory.EnumerateFiles(Course, "*", SearchOption.AllDirectories))
            found[path] = Convert.ToHexString(File.ReadAllBytes(path));
        return found;
    }

    // ---- 1. The rows -----------------------------------------------------------------

    /// <summary>Every case of <c>lastStep.cases</c>, row for row. MUST FAIL with any row left out or out of order.</summary>
    [Fact]
    public void TheRowsAreTheContracts()
    {
        JsonArray cases = Sheet["lastStep"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 10, $"only {cases.Count} cases read");
        foreach (JsonNode? row in cases)
        {
            var domains = row!["domains"]!.AsArray().Select(domain =>
                new RollOverCustomDomain.Question(domain!["destination"]!.ToString(), domain["domain"]!.ToString())
                {
                    Choice = Enum.Parse<RollOverCustomDomain.Choice>(domain["choice"]!.ToString(), ignoreCase: true),
                    Typed = domain["typed"]!.ToString(),
                }).ToList();
            var facts = new RollOverLastStep.Facts
            {
                Website = Enum.Parse<RollOverFromTheMenu.Website>(row["website"]!.ToString(), ignoreCase: true),
                StartsANewWebsite = (bool)row["startsANewWebsite"]!, Domains = domains,
                ADeployIsScheduled = (bool)row["aDeployIsScheduled"]!,
                HasARecordOfPublishedPages = (bool)row["hasARecordOfPublishedPages"]!,
            };
            var expected = new List<RollOverLastStep.Row>();
            int domainsSeen = 0;
            foreach (JsonNode? pair in row["rows"]!.AsArray())
            {
                string label = Sentence(pair![0]!.ToString()), value = Sentence(pair[1]!.ToString());
                if (pair[0]!.ToString().StartsWith("rollOverDomainLabel", StringComparison.Ordinal))
                {
                    var asked = domains[domainsSeen++];
                    value = value.Replace("{domain}", asked.Typed.Length > 0 ? asked.Typed : asked.Domain)
                                 .Replace("{service}", asked.Service).Replace("{address}", asked.Address);
                    label = label.Replace("{service}", asked.Service);
                }
                expected.Add(new RollOverLastStep.Row(label, value));
            }
            var noun = (bool)row["club"]! ? ClassNoun.Meeting : ClassNoun.Class;
            var rows = RollOverLastStep.Rows(facts, noun);
            Assert.True(expected.SequenceEqual(rows), row["why"] + ": " + string.Join(" | ", rows));
            Assert.Equal(rows, RollOverLastStep.RowsFromJson(JsonNode.Parse(RollOverLastStep.ToJson(rows).ToJsonString())));
        }
        Assert.Empty(RollOverLastStep.RowsFromJson(null));
        Assert.Empty(RollOverLastStep.RowsFromJson(JsonNode.Parse("""[{"label": "Website"}]""")));
    }

    // ---- 2. The table ------------------------------------------------------------------

    private static ReDatePlan APlan(int overflowing = 0, int spare = 0)
    {
        DateOnly eighth = new(2026, 9, 8), ninth = new(2026, 9, 9), old = new(2025, 9, 3);
        return new ReDatePlan
        {
            CourseCode = "ICS3U", SectionNumber = 1, Block = "F", Dates = [], Materials = [], Problems = [], NonTeachingDays = [],
            UnusedMeetings = 0, FirstDay = eighth, LastDay = ninth, ClassCount = 3, SpareDates = spare, Overflowing = overflowing,
            Moves =
            [
                new ReDateMove("Unit 1, Day 1", "a.md", old, eighth, ReDateReason.AClass),
                new ReDateMove("Unit 1, Day 10", "b.md", old, ninth, ReDateReason.AClass),
                new ReDateMove("Unit 1, Day 3", "c.md", old, ninth, ReDateReason.AClass, Unpublishes: true),
                new ReDateMove("Variables", "d.md", null, ninth, ReDateReason.BroughtBy, "Unit 1, Day 10"),
                new ReDateMove("Loops", "e.md", old, eighth, ReDateReason.BroughtBy, "Unit 1, Day 1"),
                new ReDateMove("Key Links", "f.md", old, eighth, ReDateReason.YearRound),
                new ReDateMove("Glossary", "g.md", old, eighth, ReDateReason.YearRound),
            ],
        };
    }

    /// <summary>A row for every page, in the order the contract says it opens in, each with its reason. MUST FAIL with the plan's own order.</summary>
    [Fact]
    public void TheTableHasEveryPageAndItsReason()
    {
        JsonNode why = Sheet["lastStep"]!["reDateTable"]!["why"]!;
        string With(string page) => Sentence(why["whatAClassBrings"]!.ToString()).Replace("{page}", page);
        ReDateTable table = APlan(overflowing: 1, spare: 2).Tabulate(ClassNoun.Class)!;
        Assert.Equal(new[]
        {
            ("Unit 1, Day 1", "2025-09-03", "2026-09-08", ""),
            ("Key Links", "2025-09-03", "2026-09-08", Sentence(why["keyLinks"]!.ToString())),
            ("Glossary", "2025-09-03", "2026-09-08", Sentence(why["aPageKeyLinksPointsAt"]!.ToString())),
            ("Loops", "2025-09-03", "2026-09-08", With("Unit 1, Day 1")),
            ("Unit 1, Day 10", "2025-09-03", "2026-09-09", ""),
            ("Unit 1, Day 3", "2025-09-03", "2026-09-09", Sentence(why["aClassWithNoDate"]!.ToString())),
            ("Variables", Sentence("menuNoDateNow"), "2026-09-09", With("Unit 1, Day 10")),
        }, table.Rows.Select(row => (row.Title, row.DateNow, row.NewDate, row.Why)));
        Assert.Equal(new[]
        {
            "3 classes run from 2026-09-08 (Tuesday) to 2026-09-09 (Wednesday).", "2 recorded dates are left over at the end.",
            AssistWording.PagesWithNoDayOfTheirOwn(1, "2026-09-09"), "7 pages would move.",
        }, table.Sentences);
        Assert.EndsWith(table.Note, APlan().Describe());
        Assert.Equal(table, ReDateTable.FromJson(JsonNode.Parse(table.ToJson().ToJsonString())));
        Assert.Null(ReDateTable.FromJson(JsonNode.Parse("""{"sentences": [], "rows": [{}], "note": ""}""")));

        ReDateTable club = APlan().Tabulate(ClassNoun.Meeting)!;
        Assert.StartsWith("3 meetings run from ", club.Sentences[0]);
        Assert.Equal(Sentence(why["keyLinks"] + "ForAMeeting"), club.Rows[1].Why);
        Assert.Equal(Sentence(why["aClassWithNoDate"] + "ForAMeeting"), club.Rows[5].Why);
    }

    [Fact]
    public void EveryColumnSorts()
    {
        Assert.Equal(new[] { "menuPlanPageColumn", "menuDateNowColumn", "menuNewDateColumn", "menuWhyColumn" },
                     Sheet["lastStep"]!["reDateTable"]!["columns"]!.AsArray().Select(name => name!.ToString()));
        var rows = APlan().Tabulate(ClassNoun.Class)!.Rows;
        var opening = ReDateTableOrder.Opening;
        Assert.Equal(rows, ReDateTableOrder.Sorted(rows, opening.Column, opening.Ascending));
        Assert.Equal(new[] { "Glossary", "Key Links", "Loops", "Unit 1, Day 1", "Unit 1, Day 3", "Unit 1, Day 10", "Variables" },
                     ReDateTableOrder.Sorted(rows, ReDateTableOrder.Column.Page, ascending: true).Select(row => row.Title));
        Assert.Equal("Variables", ReDateTableOrder.Sorted(rows, ReDateTableOrder.Column.DateNow, ascending: false)[0].Title);
        Assert.Equal("Unit 1, Day 10", ReDateTableOrder.Sorted(rows, ReDateTableOrder.Column.NewDate, ascending: false)[0].Title);
        Assert.NotEqual("", ReDateTableOrder.Sorted(rows, ReDateTableOrder.Column.Why, ascending: false)[0].Why);
        Assert.Equal((ReDateTableOrder.Column.NewDate, false), ReDateTableOrder.AfterPressing(ReDateTableOrder.Column.NewDate, opening));
        Assert.Equal("New date ▲", ReDateTableOrder.Header("New date", ReDateTableOrder.Column.NewDate, opening));
        Assert.Equal("Page", ReDateTableOrder.Header("Page", ReDateTableOrder.Column.Page, opening));
    }

    /// <summary>The columns fill the table at every width, and the table gives way to what is around it, never below two rows.</summary>
    [Fact]
    public void TheTableIsFittedToTheWindow()
    {
        foreach (double width in new[] { 680.0, 800, 980 })
        {
            var (page, date, why) = PageTableLayout.ReDateColumns(width);
            Assert.Equal(PageTableLayout.CellsWidth(width), page + 2 * date + why + 3 * PageTableLayout.ColumnSpacing, 3);
        }
        Assert.Equal(12, PlanTableLayout.RowsAmong(756, 0, 40));
        Assert.Equal(3, PlanTableLayout.RowsAmong(756, 0, 3));
        Assert.True(PlanTableLayout.RowsAmong(756, 200, 40) < 12);
        Assert.Equal(PlanTableLayout.FewestRows, PlanTableLayout.RowsAmong(500, 400, 40));
        Assert.True(PlanTableLayout.RowsAmong(1000, 0, 40) > 12);
    }

    // ---- 3. The plan from the menu -------------------------------------------------------

    /// <summary>With pages to move: the table, then the rows; the plan writes nothing. An assistant's carries neither.</summary>
    [Fact]
    public void ThePlanFromTheMenuHoldsEveryChange()
    {
        Lay(Netlify, LastYear);
        var before = Everything();
        AssistToolAnswer plan = RollOver("new", planning: true);
        Assert.True(plan.IsPlan);
        Assert.Equal("Unit 1, Day 2", Assert.Single(plan.ReDateTable!.Rows).Title);
        Assert.Equal(Sentence("menuPagesWouldMoveOnePage"), plan.ReDateTable.Sentences[^1]);
        Assert.Equal(new[]
        {
            new RollOverLastStep.Row(Sentence("menuRollOverWebsiteLabel"), Sentence("menuRollOverNewAddressValue")),
            new RollOverLastStep.Row(Sentence("menuRollOverPublishedPagesLabel"), Sentence("menuRollOverRecordSetAside")),
        }, plan.OtherChanges);
        Assert.Equal(before, Everything());
        foreach (AssistSurface surface in new[] { AssistSurface.LocalWindow, AssistSurface.Outside })
        {
            AssistToolAnswer assistants = RollOver("same", planning: true, surface);
            Assert.Null(assistants.ReDateTable);
            Assert.Empty(assistants.OtherChanges);
        }
    }

    /// <summary>
    /// Cloudflare's row (#723) is never in the plan, so a count that comes, or
    /// changes, before Try Again does not make it another plan
    /// (<c>rollOverRow.neverInThePlan</c>). MUST FAIL with the row in the plan's.
    /// </summary>
    [Fact]
    public void ThePlanNeverHoldsCloudflaresRow()
    {
        string settings = Path.Combine(Course, "course_config.json");
        File.WriteAllText(settings, File.ReadAllText(settings).Replace("\"netlify\"", "\"cloudflare_pages\""));
        AssistToolAnswer read = RollOver("new", planning: true);
        Assert.NotEmpty(read.OtherChanges);
        Assert.DoesNotContain(read.OtherChanges, row => row.Label == RollOverLastStep.CloudflareLabel);
        Assert.True(RollOverLastStep.IsThePlanThatWasRead(read, RollOver("new", planning: true)));
    }

    /// <summary>Where no page would move: that sentence alone, no table, then the rows.</summary>
    [Fact]
    public void WhereNoPageWouldMoveThereAreOnlyRows()
    {
        Lay(Netlify, LastYear);
        PutTheDatesRight();
        AssistToolAnswer plan = RollOver("same", planning: true);
        Assert.True(plan.IsPlan);
        Assert.Null(plan.ReDateTable);
        Assert.Equal(AssistWording.EveryPageIsAlreadyOnItsDay("ICS3U", "1"), plan.Summary);
        Assert.Equal(Sentence("menuRollOverSameAddressValue"), plan.OtherChanges[0].Value);
    }

    // ---- 4. When it cannot finish -----------------------------------------------------------

    /// <summary>The contract's case that needs a deny rule to bite.</summary>
    private const string TheFolderOfPublishedPages = "theFolderOfPublishedPages";

    private IDisposable Holding(string held) => held switch
    {
        "theWebsiteRecord" => RollOverRecordsTests.HeldOpen(Netlify, FileShare.Read),
        "aFileOfPublishedPages" => RollOverRecordsTests.HeldOpen(Fragment, FileShare.Read),
        TheFolderOfPublishedPages => RollOverRecordsTests.NothingCanLeave(Record),
        "theAnswers" => RollOverRecordsTests.HeldOpen(LinksChecklist.AnsweredPathFor(Course, 1), FileShare.Read),
        "theClassesKept" => RollOverRecordsTests.HeldOpen(LaterClassesKept.PathFor(Course, 1), FileShare.Read),
        "aClassPage" => RollOverRecordsTests.HeldOpen(Day2, FileShare.Read),
        _ => throw new ArgumentException(held),
    };

    public static TheoryData<int, bool> WhatIsHeld()
    {
        var rows = new TheoryData<int, bool>();
        JsonArray cases = Sheet["whenItCannotFinish"]!["cases"]!.AsArray();
        for (int index = 0; index < cases.Count; index++)
        {
            // Facts of its own, below: a theory's row cannot be skipped where a deny rule does not bite.
            if (cases[index]!["held"]!.ToString() == TheFolderOfPublishedPages) continue;
            rows.Add(index, false);
            // With the dates right no class page is written, so one that is held stops nothing.
            if (cases[index]!["held"]!.ToString() != "aClassPage") rows.Add(index, true);
        }
        return rows;
    }

    /// <summary>
    /// Every case of <c>whenItCannotFinish</c> but the held folder, which has
    /// facts of its own below: not one file is changed, the
    /// answer names the record, and once it is let go the same plan is made
    /// again and carried out. MUST FAIL with the record not named, or a file moved.
    /// </summary>
    [Theory]
    [MemberData(nameof(WhatIsHeld))]
    public void AHeldFileStopsItWithNothingChanged(int index, bool datesAlreadyRight) => AssertItStopsWithNothingChanged(index, datesAlreadyRight);

    /// <summary>
    /// The contract's held folder: a fact for each state of the dates, so an
    /// account the deny rule does not stop (an administrator's token, as over
    /// SSH) counts each as skipped.
    /// </summary>
    [ClosedFolderFact]
    public void AHeldFolderStopsItWithNothingChanged() => AssertTheHeldFolderStopsIt(datesAlreadyRight: false);

    [ClosedFolderFact]
    public void AHeldFolderStopsItWithNothingChangedWithTheDatesRight() => AssertTheHeldFolderStopsIt(datesAlreadyRight: true);

    private void AssertTheHeldFolderStopsIt(bool datesAlreadyRight) =>
        AssertItStopsWithNothingChanged(
            RollOverRecordsTests.IndexOfTheOneCase(Sheet["whenItCannotFinish"]!["cases"]!, "held", TheFolderOfPublishedPages), datesAlreadyRight);

    private void AssertItStopsWithNothingChanged(int index, bool datesAlreadyRight)
    {
        JsonNode contractCase = Sheet["whenItCannotFinish"]!["cases"]![index]!;
        Lay(Netlify, LastYear);
        if (datesAlreadyRight) PutTheDatesRight();
        AssistToolAnswer read = RollOver("new", planning: true);
        var before = Everything();

        AssistToolAnswer said;
        using (Holding(contractCase["held"]!.ToString())) said = RollOver("new", planning: false);

        Assert.NotNull(said.RollOverStoppedAt);
        Assert.Equal(contractCase["record"]!.ToString(), RollOverLastStep.Spelled(said.RollOverStoppedAt!.At!.Value));
        Assert.Equal(contractCase["held"]!.ToString() == "aClassPage" ? "Unit 1, Day 2" : null, said.RollOverStoppedAt!.Page);
        Assert.StartsWith("Nothing was changed", said.Summary);
        Assert.Equal(before, Everything());

        Assert.True(RollOverLastStep.IsThePlanThatWasRead(read, RollOver("new", planning: true)));
        AssistToolAnswer done = RollOver("new", planning: false);
        Assert.Null(done.RollOverStoppedAt);
        Assert.False(File.Exists(Netlify) || File.Exists(Fragment), done.Summary);
    }

    public static TheoryData<int> PagesLockedOrReadOnlyHere()
    {
        var rows = new TheoryData<int>();
        JsonArray cases = Sheet["whenItCannotFinish"]!["aPageLockedOrReadOnly"]!["cases"]!.AsArray();
        for (int index = 0; index < cases.Count; index++)
        {
            if (cases[index]!["platform"]!.ToString() == "windows") rows.Add(index);
        }
        return rows;
    }

    /// <summary>
    /// Every Windows case of <c>aPageLockedOrReadOnly</c> (ruling 216), on a
    /// real read-only page: the sheet says so and how to put it right, in the
    /// one sentence, and never that another program may be using it; with the
    /// checkbox cleared, the same call goes through. MUST FAIL with the cause
    /// not told.
    /// </summary>
    [Theory]
    [MemberData(nameof(PagesLockedOrReadOnlyHere))]
    public void AReadOnlyPageSaysSoAndHowToPutItRight(int index)
    {
        JsonNode rule = Sheet["whenItCannotFinish"]!["aPageLockedOrReadOnly"]!;
        JsonNode contractCase = rule["cases"]![index]!;
        Assert.Equal("readOnlyAttribute", contractCase["page"]!.ToString());
        string cause = contractCase["cause"]!.ToString();
        Lay(Netlify, LastYear);
        var before = Everything();
        AssistToolAnswer said;
        File.SetAttributes(Day2, File.GetAttributes(Day2) | FileAttributes.ReadOnly);
        try { said = RollOver("new", planning: false); }
        finally { File.SetAttributes(Day2, File.GetAttributes(Day2) & ~FileAttributes.ReadOnly); }

        var stop = new RollOverLastStep.Stop(RollOverLastStep.Record.APage, "Unit 1, Day 2", RollOverLastStep.PageProblem.ReadOnly);
        Assert.Equal(stop, said.RollOverStoppedAt);
        Assert.Equal(cause, RollOverLastStep.ToJson(stop)["cause"]!.ToString());
        Assert.Equal(stop, RollOverLastStep.StopFromJson(JsonNode.Parse(RollOverLastStep.ToJson(stop).ToJsonString())));
        string sentence = Sentence(rule["sentences"]![cause]!["windows"]!.ToString()).Replace("{page}", "Unit 1, Day 2");
        Assert.Equal(sentence, Assert.Single(RollOverLastStep.Paragraphs(stop, ClassNoun.Class)));
        Assert.Equal(before, Everything());

        AssistToolAnswer done = RollOver("new", planning: false);
        Assert.Null(done.RollOverStoppedAt);
        Assert.False(File.Exists(Netlify), done.Summary);
    }

    // ---- Functions: a full disk, and an assistant (rulings 222.1 and 222.15) ----------------

    /// <summary>The disk full, for real as far as the step can tell, at a page, at one of Plantoir's own records or at the Undo list, while <paramref name="isFull"/> says so.</summary>
    private static UndoSeams AFullDisk(string stoppedBy, Func<bool> isFull) => stoppedBy switch
    {
        "page" => new UndoSeams { StagingWriteFailsAt = index => isFull() && index == 0 },
        "aRecord" => new UndoSeams { RenameAnswers = (from, _) => isFull() && from.Contains(".published-pages", StringComparison.Ordinal) ? 112 : null },
        "theList" => new UndoSeams { AsTheBeginIsWritten = () => { if (isFull()) throw new IOException("what Windows says", unchecked((int)0x80070070)); } },
        _ => throw new ArgumentException(stoppedBy),
    };

    public static TheoryData<string, bool> WhereTheDiskFills()
    {
        var rows = new TheoryData<string, bool>();
        foreach (JsonNode? each in Sheet["whenItCannotFinish"]!["aFullDisk"]!["cases"]!.AsArray())
        {
            string stoppedBy = each!["stoppedBy"]!.ToString();
            rows.Add(stoppedBy, false);
            // With the dates right no page is written.
            if (stoppedBy != "page") rows.Add(stoppedBy, true);
        }
        return rows;
    }

    /// <summary>
    /// Every case of <c>aFullDisk</c>: one paragraph, that the disk is full and
    /// what to do, naming no record and no page, nothing changed, and Try Again
    /// goes in once there is room. MUST FAIL with the record named, or the
    /// teacher told to wait.
    /// </summary>
    [Theory]
    [MemberData(nameof(WhereTheDiskFills))]
    public void AFullDiskSaysSoWhereverItFilled(string stoppedBy, bool datesAlreadyRight)
    {
        Assert.Equal("undo.savesOfSeveralPages.aFullDisk.sentences", Sheet["whenItCannotFinish"]!["aFullDisk"]!["says"]!.ToString());
        Lay(Netlify, LastYear);
        if (datesAlreadyRight) PutTheDatesRight();
        AssistToolAnswer read = RollOver("new", planning: true);
        var before = Everything();
        bool isFull = true;
        UndoSeams seams = AFullDisk(stoppedBy, () => isFull);

        AssistToolAnswer said = RollOver("new", planning: false, seams: seams);

        Assert.Equal(RollOverLastStep.Stop.AFullDisk, said.RollOverStoppedAt);
        Assert.Equal(SavesOfSeveralPages["aFullDisk"]!["sentences"]!["windows"]!.ToString(),
                     Assert.Single(RollOverLastStep.Paragraphs(said.RollOverStoppedAt!, ClassNoun.Class)));
        Assert.Equal(before, Everything());

        isFull = false;
        Assert.True(RollOverLastStep.IsThePlanThatWasRead(read, RollOver("new", planning: true)));
        AssistToolAnswer done = RollOver("new", planning: false, seams: seams);
        Assert.Null(done.RollOverStoppedAt);
        Assert.False(File.Exists(Netlify) || File.Exists(Fragment), done.Summary);
    }

    /// <summary>What a full disk stopped crosses to the window as itself, with no record.</summary>
    [Fact]
    public void AFullDiskCrossesToTheWindow()
    {
        JsonObject sent = RollOverLastStep.ToJson(RollOverLastStep.Stop.AFullDisk);
        Assert.Null(sent["record"]);
        Assert.Equal(RollOverLastStep.Stop.AFullDisk, RollOverLastStep.StopFromJson(JsonNode.Parse(sent.ToJsonString())));
        Assert.Null(RollOverLastStep.StopFromJson(JsonNode.Parse("""{"cause": "readOnly"}""")));
    }

    /// <summary>
    /// The disk full at the copy of the course made first keeps the message
    /// for that (ruling 223.1), from the menu and from an assistant. MUST FAIL
    /// with every full disk given this sheet.
    /// </summary>
    [Theory]
    [InlineData(AssistSurface.Menu)]
    [InlineData(AssistSurface.LocalWindow)]
    public void AFullDiskAtTheCopyKeepsTheCopysMessage(AssistSurface surface)
    {
        Lay(Netlify, LastYear);
        var before = Everything();
        AssistToolAnswer said;
        CourseArchiver.StoreForTesting.Value = _ => throw new IOException("what Windows says", unchecked((int)0x80070070));
        try { said = RollOver("new", planning: false, surface); }
        finally { CourseArchiver.StoreForTesting.Value = null; }
        Assert.Null(said.RollOverStoppedAt);
        Assert.Contains("ICS3U could not be backed up, so nothing was changed.", said.Summary);
        Assert.Equal(before, Everything());
    }

    private static JsonNode SavesOfSeveralPages => ContractLoader.LoadJson("shared-rules.json")["undo"]!["savesOfSeveralPages"]!;

    /// <summary>
    /// From an assistant: the opening, then what to do, and "ask again", for a
    /// read-only page and for a full disk wherever it filled
    /// (<c>anAssistantsOtherChanges</c>). MUST FAIL with "choose Try Again",
    /// or with today's "Nothing was changed: …".
    /// </summary>
    [Theory]
    [InlineData("aPage", false)]
    [InlineData("page", false)]
    [InlineData("aRecord", false)]
    [InlineData("aRecord", true)]
    [InlineData("theList", false)]
    [InlineData("theList", true)]
    public void AnAssistantSaysWhatToDoAndToAskAgain(string stoppedBy, bool datesAlreadyRight)
    {
        Lay(Netlify, LastYear);
        if (datesAlreadyRight) PutTheDatesRight();
        var before = Everything();
        bool isFull = stoppedBy != "aPage";
        AssistToolAnswer said;
        if (!isFull) File.SetAttributes(Day2, File.GetAttributes(Day2) | FileAttributes.ReadOnly);
        try { said = RollOver("new", planning: false, AssistSurface.LocalWindow, isFull ? AFullDisk(stoppedBy, () => true) : null); }
        finally { File.SetAttributes(Day2, File.GetAttributes(Day2) & ~FileAttributes.ReadOnly); }

        string opening = SavesOfSeveralPages["anAssistantsOtherChanges"]!["openings"]!["rollOver"]!.ToString()
            .Replace("{course}", "ICS3U").Replace("{section}", "1");
        string whatToDo = isFull
            ? SavesOfSeveralPages["aFullDisk"]!["asAnAssistant"]!["windows"]!.ToString()
            : SavesOfSeveralPages["aPageLockedOrReadOnly"]!["asAnAssistant"]!["aPage"]!["readOnly"]!["windows"]!.ToString().Replace("{page}", "Unit 1, Day 2");
        Assert.Contains($"{opening} {whatToDo}", said.Summary);
        Assert.Null(said.RollOverStoppedAt);
        Assert.Equal(before, Everything());
    }

    /// <summary>
    /// A read-only record of Plantoir's own is no page of the teacher's: an
    /// assistant keeps the general sentence. MUST FAIL with the record named.
    /// </summary>
    [Fact]
    public void ARecordThatIsReadOnlyIsNeverNamedAsAPage()
    {
        // Its own record, and a page of the built website, which is in a hidden folder.
        foreach (string own in new[] { "courses/ICS3U/.netlify_sites/section1.json", "courses/ICS3U/.merged_output/section1/index.md" })
        {
            string full = _scribe.FullPath("A", own);
            Lay(full, "Plantoir's own.");
            var refused = new UndoStepRefusedException(new UndoRefusal(UndoRefusalKind.CouldNotWrite, own), "general");
            File.SetAttributes(full, FileAttributes.ReadOnly);
            try { Assert.Null(SaveThatStopped.WhatToDoAndAskAgain(refused, Folder)); }
            finally { File.SetAttributes(full, FileAttributes.Normal); }
        }
        Assert.Null(SaveThatStopped.WhatToDoAndAskAgain(new IOException("full", unchecked((int)0x80070070)), Folder));
    }

    /// <summary>
    /// A page another program holds keeps the words about another program,
    /// even when it is read-only too. MUST FAIL with the attribute alone
    /// deciding.
    /// </summary>
    [Fact]
    public void APageInUseIsNeverCalledReadOnly()
    {
        var pages = new[] { new PlannedDate("Unit 1, Day 2", "courses/ICS3U/section1/All Classes/Unit 1, Day 2.md", "created", null, new DateOnly(2026, 9, 8), 0) };
        var inUse = new RollOverLastStep.Stop(RollOverLastStep.Record.APage, "Unit 1, Day 2");
        File.SetAttributes(Day2, File.GetAttributes(Day2) | FileAttributes.ReadOnly);
        try
        {
            var refusal = new UndoRefusal(UndoRefusalKind.FileIsInUse, pages[0].RelativePath) { SharingViolation = true };
            Assert.Equal(inUse, RollOverLastStep.WhatStopped(new UndoStepRefusedException(refusal, "in use"), 1, pages, Folder));
            Assert.Equal(inUse, RollOverLastStep.WhatStopped(new FileHeldOpenException(Day2, new IOException("in use")), 1, pages, Folder));
        }
        finally { File.SetAttributes(Day2, File.GetAttributes(Day2) & ~FileAttributes.ReadOnly); }
        // Refused for another reason, with the page not read-only: not told.
        var refused = new UndoStepRefusedException(new UndoRefusal(UndoRefusalKind.CouldNotWrite, pages[0].RelativePath), "refused");
        Assert.Equal(inUse, RollOverLastStep.WhatStopped(refused, 1, pages, Folder));
        Assert.Equal(new[]
        {
            Sentence("rollOverStoppedAtAPage").Replace("{page}", "Unit 1, Day 2") + " " + Sentence("rollOverMayBeUsingIt"),
            Sentence("rollOverWaitAndTryAgain"),
        }, RollOverLastStep.Paragraphs(inUse, ClassNoun.Class));
    }

    /// <summary>
    /// A record no other program may even read is met by the copy of the
    /// course, saved before anything is written: the same sheet.
    /// </summary>
    [Theory]
    [InlineData("publishedPages")]
    [InlineData("answersAboutPublishing")]
    [InlineData("classesKeptPublished")]
    public void AFileNobodyMayReadStopsItAtTheCopy(string expected)
    {
        Lay(Netlify, LastYear);
        string held = expected switch
        {
            "publishedPages" => Fragment,
            "answersAboutPublishing" => LinksChecklist.AnsweredPathFor(Course, 1),
            _ => LaterClassesKept.PathFor(Course, 1),
        };
        var before = Everything();
        AssistToolAnswer said;
        using (RollOverRecordsTests.HeldOpen(held, FileShare.None)) said = RollOver("new", planning: false);
        Assert.Equal(expected, said.RollOverStoppedAt is { At: { } record } ? RollOverLastStep.Spelled(record) : null);
        // The record of published pages keeps its own words; under the others the text is the ruled message (223.1).
        if (expected == "publishedPages") Assert.Null(said.BackupStopped);
        else Assert.StartsWith("ICS3U could not be backed up, so nothing was changed.", said.Summary);
        Assert.Equal(before, Everything());
    }

    /// <summary>
    /// A held file that is neither a record nor a class page the rollover
    /// would change has no sheet of its own: the ruled message (223.1) says
    /// so, with the file in its row. MUST FAIL with the row left out.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnyOtherHeldFileIsSaidWithTheOneMessage(bool datesAlreadyRight)
    {
        Lay(Netlify, LastYear);
        string handout = Path.Combine(Course, "section1", "Unit 2 Handout.docx");
        Lay(handout, "A handout.");
        if (datesAlreadyRight) PutTheDatesRight();
        var before = Everything();
        AssistToolAnswer said;
        using (HeldFiles.PausingWith(_ => { }))
        using (RollOverRecordsTests.HeldOpen(handout, FileShare.None)) said = RollOver("new", planning: false);

        Assert.Null(said.RollOverStoppedAt);
        BackupStopped stopped = Assert.IsType<BackupStopped>(said.BackupStopped);
        Assert.Equal("ICS3U could not be backed up, so nothing was changed.", stopped.Title);
        FactsQuestionRow row = Assert.Single(stopped.Rows);
        Assert.Equal(BackupStopped.InUse, row.Label);
        Assert.StartsWith("Unit 2 Handout.docx", row.Value);
        Assert.Equal(BackupStopped.CloseThatFile, stopped.Sentence);
        Assert.Equal(before, Everything());
    }

    /// <summary>
    /// A class page nobody may read is met by the copy of the course too: the
    /// same sheet, by its title (#1160). MUST FAIL with the page not looked
    /// for at the copy.
    /// </summary>
    [Fact]
    public void AClassPageNobodyMayReadIsNamedAtTheCopy()
    {
        Lay(Netlify, LastYear);
        var before = Everything();
        AssistToolAnswer said;
        using (RollOverRecordsTests.HeldOpen(Day2, FileShare.None)) said = RollOver("new", planning: false);
        Assert.Equal(new RollOverLastStep.Stop(RollOverLastStep.Record.APage, "Unit 1, Day 2"), said.RollOverStoppedAt);
        Assert.Equal(before, Everything());
    }

    /// <summary>
    /// An older website record that cannot leave the built website: from the
    /// menu the whole rollover stops, as on the Mac, for the last step said a
    /// new address. MUST FAIL with the dates moved and the old website kept.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AnOlderWebsiteRecordThatIsHeldStopsItWhole(bool inTheBuildRoot, bool datesAlreadyRight)
    {
        string older = inTheBuildRoot ? OlderInTheBuildRoot : Older;
        Lay(older, LastYear);
        if (datesAlreadyRight) PutTheDatesRight();
        var before = Everything();
        AssistToolAnswer said;
        using (RollOverRecordsTests.HeldOpen(older, FileShare.Read)) said = RollOver("new", planning: false);
        Assert.Equal(new RollOverLastStep.Stop(RollOverLastStep.Record.TheOldWebsite), said.RollOverStoppedAt);
        Assert.Equal(before, Everything());
        Assert.Equal(LastYear, File.ReadAllText(older));
    }

    /// <summary>
    /// An older website record no other program may even read, alone or beside
    /// a current one: the same stop, and once it is let go the rollover goes
    /// through. The copy of the course does not meet it: the built website is
    /// not in the copy. MUST FAIL with the dates moved, or the current record
    /// set aside, and the old website kept.
    /// </summary>
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public void AnOlderWebsiteRecordNobodyMayReadStopsItWhole(bool inTheBuildRoot, bool besideACurrentRecord, bool datesAlreadyRight)
    {
        string older = inTheBuildRoot ? OlderInTheBuildRoot : Older;
        Lay(older, LastYear);
        if (besideACurrentRecord) Lay(Netlify, """{"site_id": "this-year", "name": "this-year"}""");
        if (datesAlreadyRight) PutTheDatesRight();
        var before = Everything();
        AssistToolAnswer said;
        using (RollOverRecordsTests.HeldOpen(older, FileShare.None)) said = RollOver("new", planning: false);
        Assert.Equal(new RollOverLastStep.Stop(RollOverLastStep.Record.TheOldWebsite), said.RollOverStoppedAt);
        Assert.StartsWith("Nothing was changed", said.Summary);
        Assert.Equal(before, Everything());
        Assert.Equal(LastYear, File.ReadAllText(older));

        AssistToolAnswer done = RollOver("new", planning: false);
        Assert.Null(done.RollOverStoppedAt);
        Assert.False(File.Exists(older) || File.Exists(Netlify) || File.Exists(Fragment), done.Summary);
    }

    /// <summary>
    /// An older record beside a current one that cannot be read stops it too,
    /// as on the Mac; a current one with no older record goes on
    /// (<c>RollOverCouldNotTellTests</c>). MUST FAIL with the dates moved.
    /// </summary>
    [Fact]
    public void AnOlderWebsiteRecordBesideOneThatCannotBeReadStopsItWhole()
    {
        Lay(Older, LastYear);
        Directory.CreateDirectory(Netlify);   // a folder in the record's place: there, and never readable
        var before = Everything();
        Assert.Equal(new RollOverLastStep.Stop(RollOverLastStep.Record.TheOldWebsite), RollOver("new", planning: false).RollOverStoppedAt);
        Assert.Equal(before, Everything());
    }

    /// <summary>An assistant's rollover goes on past an older record nobody may read, and so does the menu's that keeps the website.</summary>
    [Theory]
    [InlineData(AssistSurface.LocalWindow, "new")]
    [InlineData(AssistSurface.Menu, "same")]
    public void AnOlderWebsiteRecordNobodyMayReadStopsNoOtherRollover(AssistSurface surface, string website)
    {
        Lay(Older, LastYear);
        AssistToolAnswer said;
        using (RollOverRecordsTests.HeldOpen(Older, FileShare.None)) said = RollOver(website, planning: false, surface);
        Assert.Null(said.RollOverStoppedAt);
        Assert.False(File.Exists(Fragment), said.Summary);
        Assert.Equal(LastYear, File.ReadAllText(Older));
    }

    /// <summary>An assistant's refusal carries no record: it has no sheet.</summary>
    [Fact]
    public void AnAssistantIsToldNoRecord()
    {
        Lay(Netlify, LastYear);
        using (RollOverRecordsTests.HeldOpen(Netlify, FileShare.Read))
            Assert.Null(RollOver("new", planning: false, AssistSurface.LocalWindow).RollOverStoppedAt);
    }

    [Fact]
    public void TheSentencesAreTheContracts()
    {
        JsonObject sentences = Sheet["whenItCannotFinish"]!["sentences"]!.AsObject();
        Assert.Equal(sentences.Select(pair => pair.Key), Enum.GetValues<RollOverLastStep.Record>().Select(RollOverLastStep.Spelled));
        foreach (var record in Enum.GetValues<RollOverLastStep.Record>())
        {
            JsonNode keys = sentences[RollOverLastStep.Spelled(record)]!;
            string? page = record == RollOverLastStep.Record.APage ? "Unit 1, Day 3" : null;
            var stop = new RollOverLastStep.Stop(record, page);
            Assert.Equal(Sentence(keys[0]!.ToString()).Replace("{page}", page), RollOverLastStep.Sentence(stop, ClassNoun.Class));
            Assert.Equal(Sentence(keys[1]!.ToString()), RollOverLastStep.LikelyCause(record));
            Assert.Equal(stop, RollOverLastStep.StopFromJson(JsonNode.Parse(RollOverLastStep.ToJson(stop).ToJsonString())));
        }
        Assert.Equal(Sentence("rollOverStoppedAtClassesKeptForAMeeting"),
                     RollOverLastStep.Sentence(new RollOverLastStep.Stop(RollOverLastStep.Record.ClassesKeptPublished), ClassNoun.Meeting));
        Assert.Null(RollOverLastStep.StopFromJson(null));
        Assert.Null(RollOverLastStep.StopFromJson(JsonNode.Parse("""{"record": "aPage"}""")));
    }

    /// <summary>
    /// Only this section's records, and never a step left part way or a record
    /// not put back. A full disk names no record: it is said as itself, and
    /// only when it stopped the step.
    /// </summary>
    [Fact]
    public void WhichFailuresNameARecord()
    {
        const string concept = "courses/ICS3U/Concepts/Variables.md";
        var pages = new[] { new PlannedDate("Variables", concept, "created", null, new DateOnly(2026, 9, 8), 0) };
        RollOverLastStep.Stop? WhatStopped(Exception error) => RollOverLastStep.WhatStopped(error, 1, pages, Folder);
        RollOverLastStep.Record? Of(Exception error) => WhatStopped(error)?.At;
        // A page a class brings is named too; one the rollover leaves alone is not, and nothing is for a full disk.
        var variables = new RollOverLastStep.Stop(RollOverLastStep.Record.APage, "Variables");
        Assert.Equal(variables, WhatStopped(new UndoStepRefusedException(new UndoRefusal(UndoRefusalKind.FileIsInUse, concept), "in use")));
        Assert.Equal(variables, WhatStopped(new FileHeldOpenException(@"C:\Plantoir\courses\ICS3U\Concepts\Variables.md", new IOException("in use"))));
        Assert.Null(Of(new UndoStepRefusedException(new UndoRefusal(UndoRefusalKind.FileIsInUse, "courses/ICS3U/Concepts/Loops.md"), "in use")));
        Assert.Equal(RollOverLastStep.Stop.AFullDisk, WhatStopped(new UndoStepRefusedException(new UndoRefusal(UndoRefusalKind.CouldNotWrite, concept) { DiskIsFull = true }, "full")));
        Assert.Null(WhatStopped(new IOException("full", unchecked((int)0x80070070))));   // at the copy of the course, never the step
        const string site = "courses/ICS3U/.netlify_sites/section1.json";
        var refusal = new UndoRefusal(UndoRefusalKind.FileIsInUse, site);
        Assert.Equal(RollOverLastStep.Record.TheOldWebsite, Of(new UndoStepRefusedException(refusal, "in use")));
        Assert.Equal(RollOverLastStep.Stop.AFullDisk, WhatStopped(new UndoStepRefusedException(new UndoRefusal(UndoRefusalKind.CouldNotWrite, site) { DiskIsFull = true }, "full")));
        Assert.Null(Of(new UndoStepLeftPartWayException(refusal, [], "part way")));
        Assert.Null(Of(new AssistWorkspace.RolloverStoppedAfterARecordMovedException("moved", new IOException("in use"))));
        Assert.Null(Of(new IOException("in use")));
        var held = new FileHeldOpenException(@"C:\courses\ICS3U\.cloudflare_sites\section1.json", new IOException("in use"));
        Assert.Equal(RollOverLastStep.Record.TheOldWebsite, Of(held));
        Assert.Equal(RollOverLastStep.Record.TheOldWebsite, Of(SharedMediaProblem.CouldNotSave("in use", held)));
        foreach (string other in new[] { "a/.netlify_sites/section2.json", "a/.netlify_sites/section11.json",
                                         "a/.publish_state/section11.published-pages/a.json", "a/section1/All Classes/Unit 1, Day 1.md" })
            Assert.Null(RollOverLastStep.RecordAt(other, 1));
    }

    // ---- 5. The activity record -----------------------------------------------------------------

    /// <summary>
    /// The lines about a rollover's website say "old", from the menu and from
    /// an assistant (ruling 209.24F). MUST FAIL with "last year's website".
    /// </summary>
    [Theory]
    [InlineData(AssistSurface.Menu)]
    [InlineData(AssistSurface.LocalWindow)]
    public void TheActivityRecordSaysOldAndNeverLastYears(AssistSurface surface)
    {
        JsonNode words = Sheet["activityRecord"]!;
        Assert.Equal(words["keptTheWebsite"]!.ToString(), RollOverLastStep.TrailWords.KeptTheWebsite);
        Assert.Equal(words["startedANewWebsite"]!.ToString().Replace("{places}", "a, b"), RollOverLastStep.TrailWords.StartedANewWebsite(["a", "b"]));
        Assert.Equal(words["puttingTheRecordBack"]!.ToString(), RollOverLastStep.TrailWords.PuttingTheRecordBack);
        string trail = Path.Combine(_buildRoot, "trail.txt");
        ActivityTrail.SetCustomLogPathForTesting(trail);
        try
        {
            Lay(Netlify, LastYear);
            RollOver("same", planning: false, surface);
            RollOver("new", planning: false, surface);
            string written = File.ReadAllText(trail);
            Assert.Contains(words["keptTheWebsite"]!.ToString(), written);
            Assert.Contains(words["startedANewWebsite"]!.ToString().Replace("{places}", ""), written);
            Assert.DoesNotContain("last year", written);
        }
        finally { ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath); }
    }

    // ---- 6. Back and Try Again ------------------------------------------------------------------

    /// <summary>Back from the last step is the step last shown, its choice kept: the plan moves no step on.</summary>
    [Fact]
    public void TheStepBeforeTheLastOneIsStillShowing()
    {
        var steps = new RollOverSteps(RollOverFromTheMenu.Website.Asked, [new RollOverCustomDomain.Question("netlify", "old.example-school.ca")])
        {
            Answer = RollOverFromTheMenu.StartANewWebsite,
        };
        steps.ShowTheNextDomain();
        steps.Take(steps.QuestionShowing! with { Choice = RollOverCustomDomain.Choice.Keep });
        Assert.False(steps.AnotherDomainFollows);   // Continue shows the last step now
        Assert.NotNull(steps.DomainsSent());
        Assert.Equal(RollOverCustomDomain.Choice.Keep, steps.QuestionShowing!.Choice);
        steps.GoBack();
        Assert.Null(steps.QuestionShowing);
        Assert.Equal(RollOverFromTheMenu.StartANewWebsite, steps.Answer);
    }

    /// <summary>A plan is carried out unseen only when it is the one that was read, in every part of it.</summary>
    [Fact]
    public void OnlyThePlanThatWasReadIsCarriedOutUnseen()
    {
        var table = APlan().Tabulate(ClassNoun.Class)!;
        AssistToolAnswer Made(ReDateTable? pages, string website, string summary = "the card") =>
            new(summary, summary, IsPlan: true) { ReDateTable = pages, OtherChanges = [new RollOverLastStep.Row("Website", website)] };
        var read = Made(table, "one");
        Assert.True(RollOverLastStep.IsThePlanThatWasRead(read, Made(APlan().Tabulate(ClassNoun.Class), "one")));
        Assert.False(RollOverLastStep.IsThePlanThatWasRead(read, Made(APlan(spare: 1).Tabulate(ClassNoun.Class), "one")));
        Assert.False(RollOverLastStep.IsThePlanThatWasRead(read, Made(null, "one")));
        Assert.False(RollOverLastStep.IsThePlanThatWasRead(read, Made(table, "another")));
        Assert.False(RollOverLastStep.IsThePlanThatWasRead(read, Made(table, "one", "another card")));
        Assert.False(RollOverLastStep.IsThePlanThatWasRead(read, Made(table, "one") with { IsPlan = false }));
        // Publish and Hide's table (#1068), read by its own Equals.
        var one = read with { PlanTable = new PlanTable("one page", [], []) };
        Assert.True(RollOverLastStep.IsThePlanThatWasRead(one, read with { PlanTable = new PlanTable("one page", [], []) }));
        Assert.False(RollOverLastStep.IsThePlanThatWasRead(one, read with { PlanTable = new PlanTable("two pages", [], []) }));
    }
}
