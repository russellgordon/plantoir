using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;
using Plantoir.Mcp;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// What a rollover does with the section's old records (#960, #958; the mac's
/// <c>RollOverRecordsTests</c>): a website record of a host the course no
/// longer deploys to is no website to keep and is set aside on either answer,
/// and a record of published pages that cannot be updated stops the rollover
/// with nothing changed. The cases are <c>shared-rules.json</c> →
/// <c>subjectMenus.rollOverSheet</c>: <c>recordsThatCount</c>,
/// <c>theAssistantsWindow</c> and <c>whenTheRecordCannotBeUpdated</c>, each
/// run through the tool the menu, the window and an outside assistant call.
/// <para>In the <c>ProcessEnvironment</c> collection: it sets
/// <c>PLANTOIR_BUILD_ROOT</c>, one of the two homes of an older record.</para>
/// </summary>
[Collection(ProcessEnvironment.Name)]
public sealed class RollOverRecordsTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Stamp = "2026-09-08_070000";
    private const string LastYear = """{"site_id": "last-year", "name": "last-year"}""";
    private const string LegacyNetlify = "legacyNetlify";
    private static readonly AssistSurface[] Surfaces = [AssistSurface.Menu, AssistSurface.LocalWindow, AssistSurface.Outside];

    private readonly UndoScribe _scribe = new();
    private readonly string _buildRoot = Directory.CreateTempSubdirectory("plantoir-builds").FullName;
    private readonly string? _before = Environment.GetEnvironmentVariable("PLANTOIR_BUILD_ROOT");
    private readonly UndoHistory _history = new();

    // ---- Computed properties -------------------------------------------------------

    private static JsonNode Sheet => SubjectMenusContractTests.Rule["rollOverSheet"]!;

    private string Folder => _scribe.FullPath("A", "");
    private string Course => Path.Combine(Folder, "courses", "ICS3U");
    private string State => Path.Combine(Course, ".publish_state");
    private string Record => Path.Combine(State, "section1.published-pages");
    private string Fragment => Path.Combine(Record, "20260601T120000Z-netlify.json");
    private string KeptRecord => Path.Combine(State, "section1.published-pages.previous-" + Stamp);
    private string Netlify => Path.Combine(Course, ".netlify_sites", "section1.json");
    private string KeptNetlify => Path.Combine(Course, ".netlify_sites", $"section1.previous-{Stamp}.json");
    private string Cloudflare => Path.Combine(Course, ".cloudflare_sites", "section1.json");
    private string InTheBuildRoot => Path.Combine(BuildOutputLocation.ForSection(_buildRoot, "ICS3U", 1), ".netlify_site.json");
    private string InMergedOutput => Path.Combine(Course, ".merged_output", "section1", ".netlify_site.json");
    private string Day2 => Path.Combine(Course, "section1", "All Classes", "Unit 1, Day 2.md");

    // ---- Initializer ---------------------------------------------------------------

    public RollOverRecordsTests()
    {
        Environment.SetEnvironmentVariable("PLANTOIR_BUILD_ROOT", _buildRoot);
        File.WriteAllText(Path.Combine(Folder, Plantoir.Core.Models.Workspace.MarkerLauncher), "# marker");
        File.WriteAllText(Path.Combine(Folder, "deploy.ps1"), "# marker");
        Directory.CreateDirectory(Course);
        DeployTo("netlify");
        foreach (string title in new[] { "Unit 1, Day 1", "Unit 1, Day 2" })
        {
            string full = Path.Combine(Course, "section1", "All Classes", title + ".md");
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, "---\ndraft: false\ncreated: 2026-09-08T07:00:00.000-0400\n---\nBody.\n");
        }
        TimetableMemory.Write(Folder, "ICS3U", 1, new[] { new DateOnly(2026, 9, 8), new DateOnly(2026, 9, 10) },
                              "typed in by hand", new DateOnly(2026, 9, 8));
        Directory.CreateDirectory(Record);
        File.WriteAllText(Fragment, """{"places": ["Concepts/Worksheet"]}""");
        File.WriteAllText(LinksChecklist.AnsweredPathFor(Course, 1), """{"offered": [], "leftUnticked": []}""");
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("PLANTOIR_BUILD_ROOT", _before);
        _scribe.Dispose();
        try { Directory.Delete(_buildRoot, recursive: true); } catch { }
    }

    // ---- Functions -------------------------------------------------------------------

    /// <summary>The course's destinations, the primary first.</summary>
    private void DeployTo(params string[] destinations)
    {
        var settings = new JsonObject
        {
            ["course_code"] = "ICS3U", ["course_name"] = "A course", ["num_sections"] = 1,
            ["per_section_folders"] = new JsonArray("All Classes"), ["per_section_files"] = new JsonArray(),
            ["section_numbers"] = new JsonArray(1),
            ["deploy_target"] = destinations[0],
            ["deploy_folder_path"] = destinations[0] == "local_folder" ? Path.Combine(Folder, "out") : "",
        };
        var others = new JsonArray();
        foreach (string destination in destinations.Skip(1)) others.Add(new JsonObject { ["type"] = destination });
        if (others.Count > 0) settings["additional_deploy_targets"] = others;
        File.WriteAllText(Path.Combine(Course, "course_config.json"), settings.ToJsonString());
    }

    /// <summary>Where the record a case names is kept; the older one in either of its homes.</summary>
    private string Place(string record, bool inTheBuildRoot) => record switch
    {
        "netlify" => Netlify,
        "cloudflare_pages" => Cloudflare,
        LegacyNetlify => inTheBuildRoot ? InTheBuildRoot : InMergedOutput,
        _ => throw new ArgumentException(record),
    };

    private static void Lay(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, LastYear);
    }

    private AssistWorkspace Workspace(AssistSurface surface) =>
        new(Folder, new FakeLauncher(), undo: _history)
        {
            Surface = surface,
            UndoList = new UndoForThisProcess(_scribe.JournalFolder, null, _scribe.Clock),
            UndoDoorOfATest = _scribe.Door(),
            MomentOfTheRollover = new DateTime(2026, 9, 8, 7, 0, 0),
        };

    private static string Body(CallToolResult result) =>
        result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text ?? "";

    private static string Summary(CallToolResult result) =>
        result.Meta?[AssistToolAnswer.TeacherSummaryKey]?.ToString() ?? Body(result);

    private CallToolResult RollOver(AssistSurface surface, string? website, bool planning = false)
    {
        var tools = new PlantoirTools(Workspace(surface));
        Task<CallToolResult> call = planning
            ? tools.PlanReDateClasses("ICS3U", 1, timetable: "", block: "", cancellation: default, pages: null, meetings: null,
                                      firstDay: "", startYear: 0, website: website ?? "", rollover: "yes")
            : tools.ReDateClasses("ICS3U", 1, timetable: "", block: "", cancellation: default, pages: null, meetings: null,
                                  firstDay: "", startYear: 0, website: website ?? "", rollover: "yes");
        return call.GetAwaiter().GetResult();
    }

    /// <summary>An ordinary re-date, so a rollover after it finds the dates right; its own undo entry is not the rollover's.</summary>
    private void PutTheDatesRight() =>
        new PlantoirTools(Workspace(AssistSurface.LocalWindow)).ReDateClasses("ICS3U", 1).GetAwaiter().GetResult();

    /// <summary>A sentence of <c>assist-wording.json</c>, by key.</summary>
    private static string Sentence(string key) => ContractLoader.LoadJson("assist-wording.json")["wording"]![key]!.ToString();

    private static List<string> Names(JsonNode? list)
    {
        var names = new List<string>();
        foreach (JsonNode? name in list!.AsArray()) names.Add(name!.ToString());
        return names;
    }

    /// <summary>Every file under the course and the built output, with its bytes; readable while another program holds it.</summary>
    private SortedDictionary<string, string> EveryFileAndItsBytes()
    {
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string root in new[] { Course, _buildRoot })
        {
            foreach (string path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
                files[path] = Convert.ToHexString(File.ReadAllBytes(path));
        }
        return files;
    }

    private static TheoryData<int, AssistSurface> EachCase(JsonNode cases, IReadOnlyList<AssistSurface> surfaces)
    {
        var rows = new TheoryData<int, AssistSurface>();
        for (int index = 0; index < cases.AsArray().Count; index++)
            foreach (AssistSurface surface in surfaces) rows.Add(index, surface);
        return rows;
    }

    // ---- The old website's record of published pages (#958) --------------------------

    public static TheoryData<int, AssistSurface, bool> RecordCases()
    {
        var rows = new TheoryData<int, AssistSurface, bool>();
        for (int index = 0; index < Sheet["whenTheRecordCannotBeUpdated"]!["cases"]!.AsArray().Count; index++)
            foreach (AssistSurface surface in Surfaces)
                foreach (bool datesAlreadyRight in new[] { false, true }) rows.Add(index, surface, datesAlreadyRight);
        return rows;
    }

    /// <summary>
    /// Every case of <c>whenTheRecordCannotBeUpdated</c>, from each surface,
    /// whether or not a date changes: the whole reply is the ruled sentence,
    /// and not one file of the course is changed and no Undo is offered. MUST
    /// FAIL with the step's own sentence, which names a hidden file.
    /// </summary>
    [Theory]
    [MemberData(nameof(RecordCases))]
    public void ARecordThatCannotBeUpdatedStopsTheRolloverInPlainWords(int index, AssistSurface surface, bool datesAlreadyRight)
    {
        JsonNode rule = Sheet["whenTheRecordCannotBeUpdated"]!;
        string locked = rule["cases"]![index]!["locked"]!.ToString();
        string expected = Sentence(rule["says"]!.ToString().Replace("wording.", ""));
        Lay(Netlify);
        if (datesAlreadyRight) PutTheDatesRight();
        SortedDictionary<string, string> before = EveryFileAndItsBytes();
        int entries = _history.Entries.Count;
        long? offered = _scribe.Offer().Head?.Step.Seq;

        CallToolResult said;
        using (locked == "aFileOfTheRecord" ? HeldOpen(Fragment, FileShare.Read) : NothingCanLeave(Record))
        {
            said = RollOver(surface, "new");
        }

        Assert.Equal(expected, Summary(said));
        Assert.Equal(expected, Body(said));
        Assert.Equal(before, EveryFileAndItsBytes());
        Assert.False(Directory.Exists(KeptRecord));
        Assert.Equal(entries, _history.Entries.Count);
        Assert.Equal(offered, _scribe.Offer().Head?.Step.Seq);
    }

    /// <summary>The same on "same": the website answer has no part in it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void KeepingTheWebsiteIsStoppedByTheRecordToo(bool datesAlreadyRight)
    {
        Lay(Netlify);
        if (datesAlreadyRight) PutTheDatesRight();
        SortedDictionary<string, string> before = EveryFileAndItsBytes();
        CallToolResult said;
        using (HeldOpen(Fragment, FileShare.Read)) said = RollOver(AssistSurface.Menu, "same");
        Assert.Equal(Sentence("rolloverCouldNotUpdateThePublishedPagesRecord"), Summary(said));
        Assert.Equal(before, EveryFileAndItsBytes());
    }

    /// <summary>
    /// Another program that lets nobody read the record, or a record's folder
    /// that cannot be listed: found while the rollover is planned, before any
    /// step. The dates are already right, so no copy of the course is made
    /// first. MUST FAIL with the plan made outside the refusal's catch.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARecordThatCannotBeReadStopsTheRolloverInPlainWords(bool theFolder)
    {
        Lay(Netlify);
        PutTheDatesRight();
        SortedDictionary<string, string> before = EveryFileAndItsBytes();
        CallToolResult said;
        using (theFolder ? Denied(Record, FileSystemRights.ListDirectory, InheritanceFlags.None) : HeldOpen(Fragment, FileShare.None))
        {
            said = RollOver(AssistSurface.LocalWindow, "new");
        }
        Assert.Equal(Sentence("rolloverCouldNotUpdateThePublishedPagesRecord"), Summary(said));
        Assert.Equal(before, EveryFileAndItsBytes());
    }

    /// <summary>roll_over_section, the outside assistant's own tool, says the same sentence whole.</summary>
    [Fact]
    public void RollOverSectionSaysTheSameSentence()
    {
        Lay(Netlify);
        SortedDictionary<string, string> before = EveryFileAndItsBytes();
        string timetable = Path.Combine(Folder, "timetable.csv");
        File.WriteAllText(timetable, "F,\nSep-8,1,\nSep-10,2,\n");
        string said;
        using (HeldOpen(Fragment, FileShare.Read))
        {
            said = new PlantoirTools(Workspace(AssistSurface.Outside))
                .RollOverSection("ICS3U", 1, timetable, "F", default, startYear: 2026).GetAwaiter().GetResult();
        }
        Assert.Equal(Sentence("rolloverCouldNotUpdateThePublishedPagesRecord"), said);
        Assert.Equal(before, EveryFileAndItsBytes());
    }

    /// <summary>
    /// An older Netlify record brought in before the step is put back when the
    /// step is refused at the page record. MUST FAIL with the sentence chosen
    /// before the bring-in is put back.
    /// </summary>
    [Fact]
    public void TheOlderWebsiteRecordIsBackInItsPlace()
    {
        Lay(InTheBuildRoot);
        SortedDictionary<string, string> before = EveryFileAndItsBytes();
        CallToolResult said;
        using (HeldOpen(Fragment, FileShare.Read)) said = RollOver(AssistSurface.Menu, "new");
        Assert.Equal(Sentence("rolloverCouldNotUpdateThePublishedPagesRecord"), Summary(said));
        Assert.Equal(before, EveryFileAndItsBytes());
    }

    /// <summary>Only this section's own record, its folder and the folder it is set aside in: never section 11's, nor another file.</summary>
    [Theory]
    [InlineData("courses/ICS3U/.publish_state/section1.published-pages/a.json", true)]
    [InlineData("courses/ICS3U/.publish_state/section1.published-pages", true)]
    [InlineData("courses/ICS3U/.publish_state/section1.published-pages.previous-2026-09-08_070000/a.json", true)]
    [InlineData("courses/ICS3U/.publish_state/section11.published-pages/a.json", false)]
    [InlineData("courses/ICS3U/.publish_state/section1.links-checklist-answered.json", false)]
    [InlineData("courses/ICS3U/.netlify_sites/section1.json", false)]
    [InlineData(null, false)]
    public void WhichRefusalsAreTheRecords(string? path, bool isTheRecords)
    {
        var refused = new UndoStepRefusedException(new UndoRefusal(UndoRefusalKind.FileIsInUse, path), "in use");
        Assert.Equal(isTheRecords, LinksChecklist.TheRecordCouldNotBeUpdated(refused, 1));
        Assert.False(LinksChecklist.TheRecordCouldNotBeUpdated(new IOException("in use"), 1));
    }

    // ---- A host the course no longer deploys to (#960) -------------------------------

    public static TheoryData<int, AssistSurface, bool> WhichRecordsCount()
    {
        var rows = new TheoryData<int, AssistSurface, bool>();
        JsonArray cases = Sheet["recordsThatCount"]!["cases"]!.AsArray();
        for (int index = 0; index < cases.Count; index++)
        {
            foreach (AssistSurface surface in Surfaces)
            {
                rows.Add(index, surface, false);
                if (Names(cases[index]!["records"]).Contains(LegacyNetlify)) rows.Add(index, surface, true);
            }
        }
        return rows;
    }

    /// <summary>
    /// Every case of <c>recordsThatCount</c>: whether the record counts, which
    /// records "same" sets aside from each surface, in one step, and that Undo
    /// puts every one back. MUST FAIL with a record of any host counted, or
    /// with "same" touching no record, or every record.
    /// </summary>
    [Theory]
    [MemberData(nameof(WhichRecordsCount))]
    public void WhichRecordsCountAndGoIsTheContracts(int index, AssistSurface surface, bool inTheBuildRoot)
    {
        JsonNode contractCase = Sheet["recordsThatCount"]!["cases"]![index]!;
        string why = contractCase["why"]!.ToString();
        List<string> records = Names(contractCase["records"]);
        List<string> goes = Names(contractCase["setAsideOnSame"]);
        DeployTo(Names(contractCase["destinations"]).ToArray());
        foreach (string record in records) Lay(Place(record, inTheBuildRoot));
        string day2 = File.ReadAllText(Day2);
        Assert.True((bool)contractCase["sectionIsPinned"]!
                    == RollOverFromTheMenu.SectionIsPinned(Folder, Workspace(surface).Course("ICS3U"), 1), why);

        string said = Summary(RollOver(surface, "same"));

        foreach (string record in records)
            Assert.True(File.Exists(Place(record, inTheBuildRoot)) != goes.Contains(record), $"{why} {record}: {said}");
        Assert.NotEqual(day2, File.ReadAllText(Day2));
        if (surface != AssistSurface.Menu)
        {
            // The records are the rollover's second change, and only where one went.
            Assert.Equal(goes.Count > 0 ? 2 : 1, _history.Entries.Count);
            if (goes.Count > 0) Assert.Equal("set aside old website records no deploy reads for Section 1", _history.Entries[1].Description);
        }
        if (surface == AssistSurface.Outside)
        {
            // An outside assistant's undo is its own list (#959), never Edit > Undo's.
            Assert.Null(_scribe.Offer().Head);
            new PlantoirTools(Workspace(surface)).UndoLastChange();
        }
        else
        {
            Assert.Equal(1L, _scribe.Offer().Head?.Step.Seq);
            Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door().Undo().Kind);
            Assert.Equal(day2, File.ReadAllText(Day2));
        }
        foreach (string record in records)
        {
            // The older record is brought into the course's folder before the step, so Undo puts it back there.
            string back = record == LegacyNetlify && goes.Contains(record) ? Netlify : Place(record, inTheBuildRoot);
            Assert.True(File.Exists(back) && File.ReadAllText(back) == LastYear, $"back: {why} {record}");
        }
    }

    /// <summary>
    /// The invariant "same" is for: last year on Netlify, this year in a
    /// folder, Netlify added back in the spring. The deploy then has no record
    /// to go on with, so last year's website stays. MUST FAIL with the record
    /// left in place on either path.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AddingTheOldHostBackNeverReplacesLastYearsWebsite(bool datesAlreadyRight)
    {
        Lay(Netlify);
        if (datesAlreadyRight) PutTheDatesRight();
        DeployTo("local_folder");
        var website = RollOverFromTheMenu.WebsiteFor(Folder, Workspace(AssistSurface.Menu).Course("ICS3U"), 1, 2026);
        Assert.Equal(RollOverFromTheMenu.Website.DeploysToAFolder, website);
        Assert.Equal("same", RollOverFromTheMenu.WebsiteSent(website, null));

        Assert.Contains(Sentence("rolloverDeploysToAFolderFromTheMenu"), Summary(RollOver(AssistSurface.Menu, "same")));

        DeployTo("local_folder", "netlify");
        Assert.Null(NetlifyRecords.SiteADeployGoesOnWith(Netlify, [InTheBuildRoot, InMergedOutput]));
        Assert.Equal(LastYear, File.ReadAllText(KeptNetlify));
    }

    /// <summary>
    /// Moved from Netlify to Cloudflare: the sheet asks nothing and sends
    /// "new"; the old record goes with the rest, and one that cannot be read
    /// is not said to tie the section to a website.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACourseThatMovedToCloudflareIsNotOfferedLastYearsNetlifyWebsite(bool readable)
    {
        DeployTo("cloudflare_pages");
        if (readable) Lay(Netlify); else Directory.CreateDirectory(Netlify);
        var website = RollOverFromTheMenu.WebsiteFor(Folder, Workspace(AssistSurface.Menu).Course("ICS3U"), 1, 2026);
        Assert.Equal(RollOverFromTheMenu.Website.NotDeployedYet, website);
        Assert.Equal("new", RollOverFromTheMenu.WebsiteSent(website, null));

        string said = Summary(RollOver(AssistSurface.Menu, "new"));

        if (readable) Assert.True(!File.Exists(Netlify) && File.Exists(KeptNetlify), "set aside with the rest");
        else Assert.Contains(Sentence("menuRollOverNotDeployedYet"), said);
    }

    /// <summary>
    /// An older Netlify record that cannot be read never stops the rollover of
    /// a course that is not on Netlify, on either answer, and is not
    /// mentioned; in each of its homes. MUST FAIL with it filed as
    /// could-not-read.
    /// </summary>
    [Theory]
    [InlineData("new", true)]
    [InlineData("new", false)]
    [InlineData("same", true)]
    [InlineData("same", false)]
    public void AnUnreadableOlderRecordOfAHostNotInUseNeverStopsTheRollover(string website, bool inTheBuildRoot)
    {
        DeployTo("cloudflare_pages");
        Directory.CreateDirectory(Place(LegacyNetlify, inTheBuildRoot));
        string said = Summary(RollOver(AssistSurface.Menu, website));
        Assert.False(File.Exists(Fragment), "rolled over: " + said);
        Assert.DoesNotContain(".netlify_site", said);
        Assert.DoesNotContain(Sentence("rolloverCouldNotTellFromTheMenu"), said);
    }

    public static TheoryData<int, AssistSurface> RecordsThatCannotGo() =>
        EachCase(Sheet["recordsThatCount"]!["whenARecordCannotGo"]!, Surfaces);

    /// <summary>
    /// Every case of <c>whenARecordCannotGo</c>, from each surface: one that
    /// cannot be read is left and the section rolls over; one another program
    /// holds stops the rollover, and nothing is changed. MUST FAIL with the
    /// held one left in place and not mentioned.
    /// </summary>
    [Theory]
    [MemberData(nameof(RecordsThatCannotGo))]
    public void ARecordOfAHostNotInUseThatCannotGoIsTheContracts(int index, AssistSurface surface)
    {
        JsonNode contractCase = Sheet["recordsThatCount"]!["whenARecordCannotGo"]![index]!;
        DeployTo(Names(contractCase["destinations"]).ToArray());
        string marker = Place(contractCase["record"]!.ToString(), inTheBuildRoot: false);
        bool locked = contractCase["state"]!.ToString() == "locked";
        if (locked) Lay(marker); else Directory.CreateDirectory(marker);
        bool rollsOver = (bool)contractCase["rollsOver"]!;
        SortedDictionary<string, string> before = EveryFileAndItsBytes();

        string said;
        using (locked ? HeldOpen(marker, FileShare.Read) : null)
        {
            said = Summary(RollOver(surface, contractCase["website"]!.ToString()));
        }

        Assert.True(File.Exists(marker) || Directory.Exists(marker), said);
        Assert.Equal(!rollsOver, said.StartsWith("Nothing was changed", StringComparison.Ordinal));
        Assert.Equal(rollsOver, Directory.Exists(KeptRecord));
        if (!rollsOver) Assert.Equal(before, EveryFileAndItsBytes());
    }

    public static TheoryData<int, AssistSurface> TheAssistantsCases() =>
        EachCase(Sheet["theAssistantsWindow"]!["cases"]!, [AssistSurface.LocalWindow, AssistSurface.Outside]);

    /// <summary>
    /// Every case of <c>theAssistantsWindow</c>, from the window and for an
    /// outside assistant: the reply, and the plan's line once the dates are
    /// right. MUST FAIL with "the same website as last year" said of a section
    /// with none, or the question asked of it.
    /// </summary>
    [Theory]
    [MemberData(nameof(TheAssistantsCases))]
    public void WhatTheAssistantSaysIsTheContracts(int index, AssistSurface surface)
    {
        JsonNode contractCase = Sheet["theAssistantsWindow"]!["cases"]![index]!;
        List<string> destinations = Names(contractCase["destinations"]);
        List<string> records = Names(contractCase["records"]);
        string? answer = contractCase["answer"]?.ToString();
        DeployTo(destinations.ToArray());
        foreach (string record in records) Lay(Place(record, inTheBuildRoot: false));

        CallToolResult said = RollOver(surface, answer);

        Assert.Contains(Sentence(contractCase["says"]!.ToString()), Summary(said));
        bool hasAWebsiteToKeep = destinations[0] == "netlify" && records.Contains("netlify");
        if (!hasAWebsiteToKeep)
        {
            foreach (string key in new[] { "rolloverKeptTheSameWebsite", "rolloverWebsiteQuestion", "rolloverWebsiteNotDecided" })
                Assert.DoesNotContain(Sentence(key), Body(said));
        }
        // The dates are right by now: the plan's line, and the reply again.
        if (contractCase["planLine"]?.ToString() is not { } planLine) return;
        CallToolResult plan = RollOver(surface, answer, planning: true);
        Assert.Contains(Sentence(planLine), Summary(plan));
        Assert.DoesNotContain(Sentence("rolloverWebsiteQuestion"), Summary(plan));
        Assert.Contains(Sentence(contractCase["says"]!.ToString()), Summary(RollOver(surface, answer)));
    }

    /// <summary>
    /// The question not yet answered: no record is set aside, of any host,
    /// until it is. MUST FAIL with the old host's record moved at the asking.
    /// </summary>
    [Fact]
    public void WhileTheQuestionIsUnansweredNoRecordIsSetAside()
    {
        Lay(Netlify);
        Lay(Cloudflare);
        string said = Summary(RollOver(AssistSurface.LocalWindow, null));
        Assert.Contains(Sentence("rolloverWebsiteQuestion"), said);
        Assert.True(File.Exists(Netlify) && File.Exists(Cloudflare));
    }

    // ---- Helpers ---------------------------------------------------------------------

    /// <summary>Another program has the file open, sharing it only as <paramref name="share"/> says.</summary>
    private static IDisposable HeldOpen(string path, FileShare share) => new FileStream(path, FileMode.Open, FileAccess.Read, share);

    /// <summary>No file can leave or be removed from the folder; every one can still be read.</summary>
    private static IDisposable NothingCanLeave(string folder) =>
        Denied(folder, FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles,
               InheritanceFlags.ObjectInherit | InheritanceFlags.ContainerInherit);

    private static IDisposable Denied(string folder, FileSystemRights rights, InheritanceFlags inheritance) => new DenyEntry(folder, rights, inheritance);

    /// <summary>A deny entry on a folder for this account, taken off when disposed.</summary>
    private sealed class DenyEntry : IDisposable
    {
        private readonly DirectoryInfo _folder;
        private readonly FileSystemAccessRule _rule;

        internal DenyEntry(string folder, FileSystemRights rights, InheritanceFlags inheritance)
        {
            _folder = new DirectoryInfo(folder);
            _rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, rights, inheritance, PropagationFlags.None, AccessControlType.Deny);
            DirectorySecurity security = _folder.GetAccessControl();
            security.AddAccessRule(_rule);
            _folder.SetAccessControl(security);
        }

        public void Dispose()
        {
            DirectorySecurity security = _folder.GetAccessControl();
            security.RemoveAccessRule(_rule);
            _folder.SetAccessControl(security);
        }
    }
}
