using System.Text;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;
using Plantoir.Mcp;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #949 S7b3a: during a rollover onto a new website, the Netlify record a
/// deploy reads comes into <c>.netlify_sites/section&lt;N&gt;.json</c> before
/// the step (a legacy record made by an older Plantoir, from the build root
/// or a course's <c>.merged_output</c>), every other legacy record that parses
/// comes in as <c>section&lt;N&gt;.from-built-output[.&lt;k&gt;].json</c>, and
/// the step moves the record apart and sets each leftover aside on its own.
/// The mac's <c>UndoRolloverStepTests</c> (1030, 1082, 593, 630, 1341, 696,
/// 1184, 1162, 1213, 1234, 1306), each in both of Windows' legacy homes;
/// <c>shared-rules.json</c> → <c>undo.netlifyRecordCases</c>, every row.
/// <para>In the <c>ProcessEnvironment</c> collection: it sets
/// <c>PLANTOIR_BUILD_ROOT</c>, as <c>RolloverLegacyMarkerInTheBuildRootTests</c>.</para>
/// </summary>
[Collection(ProcessEnvironment.Name)]
public sealed class UndoRolloverLegacyRecordTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Stamp = "2026-09-08_070000";
    public const string BuildRoot = "buildRoot";
    public const string MergedOutput = "mergedOutput";
    private readonly UndoScribe _scribe = new();
    private readonly string _buildRoot = Directory.CreateTempSubdirectory("plantoir-builds").FullName;
    private readonly string? _before = Environment.GetEnvironmentVariable("PLANTOIR_BUILD_ROOT");

    // ---- Computed properties -------------------------------------------------------

    private string Folder => _scribe.FullPath("A", "");
    private string Course => Path.Combine(Folder, "courses", "ICS3U");
    private string Sites => Path.Combine(Course, ".netlify_sites");
    private string Netlify => Path.Combine(Sites, "section1.json");
    private string KeptNetlify => Path.Combine(Sites, $"section1.previous-{Stamp}.json");
    private string InTheBuildRoot => Path.Combine(BuildOutputLocation.ForSection(_buildRoot, "ICS3U", 1), ".netlify_site.json");
    private string InMergedOutput => Path.Combine(Course, ".merged_output", "section1", ".netlify_site.json");
    private string[] Legacies => [InTheBuildRoot, InMergedOutput];
    private string Leftover(int number = 1) => Path.Combine(Sites, NetlifyRecords.LeftoverName(NetlifyRecords.FromBuiltOutput, 1, number));
    private string Unreadable(int number = 1) => Path.Combine(Sites, NetlifyRecords.LeftoverName(NetlifyRecords.Unreadable, 1, number));
    private string Site => NetlifyRecords.SiteADeployGoesOnWith(Netlify, Legacies) ?? "none";

    // ---- Initializer ---------------------------------------------------------------

    public UndoRolloverLegacyRecordTests()
    {
        Environment.SetEnvironmentVariable("PLANTOIR_BUILD_ROOT", _buildRoot);
        File.WriteAllText(Path.Combine(Folder, Plantoir.Core.Models.Workspace.MarkerLauncher), "# marker");
        File.WriteAllText(Path.Combine(Folder, "deploy.ps1"), "# marker");
        Directory.CreateDirectory(Course);
        File.WriteAllText(Path.Combine(Course, "course_config.json"), """
            { "course_code": "ICS3U", "course_name": "A course", "deploy_target": "netlify",
              "num_sections": 1, "per_section_folders": ["All Classes"], "per_section_files": [],
              "section_numbers": [1] }
            """);
        foreach (string title in new[] { "Unit 1, Day 1", "Unit 1, Day 2" })
        {
            string full = Path.Combine(Course, "section1", "All Classes", title + ".md");
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, "---\ndraft: false\ncreated: 2026-09-08T07:00:00.000-0400\n---\nBody.\n");
        }
        TimetableMemory.Write(Folder, "ICS3U", 1, new[] { new DateOnly(2026, 9, 8), new DateOnly(2026, 9, 10) },
                              "typed in by hand", new DateOnly(2026, 9, 8));
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("PLANTOIR_BUILD_ROOT", _before);
        _scribe.Dispose();
        try { Directory.Delete(_buildRoot, recursive: true); } catch { }
    }

    private string Home(string home) => home == BuildRoot ? InTheBuildRoot : InMergedOutput;

    private static void Write(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    private static void Write(string path, string text) => Write(path, Encoding.UTF8.GetBytes(text));

    private AssistWorkspace Workspace(AssistSurface surface = AssistSurface.LocalWindow) =>
        new(Folder, new FakeLauncher())
        {
            Surface = surface,
            UndoList = new UndoForThisProcess(_scribe.JournalFolder, null, _scribe.Clock),
            UndoDoorOfATest = _scribe.Door(),
            MomentOfTheRollover = new DateTime(2026, 9, 8, 7, 0, 0),
        };

    private string RollOverOntoANewWebsite()
    {
        CallToolResult answered = new PlantoirTools(Workspace())
            .ReDateClasses("ICS3U", 1, timetable: "", block: "", cancellation: default, pages: null, meetings: null,
                           firstDay: "", startYear: 0, website: "new", rollover: "yes")
            .GetAwaiter().GetResult();
        return string.Join("\n", answered.Content.OfType<TextContentBlock>().Select(block => block.Text));
    }

    /// <summary>The ops of the last rollOver step, as "kind from to".</summary>
    private List<string> RecordOps()
    {
        JsonObject? last = null;
        foreach (string segment in Directory.EnumerateFiles(_scribe.JournalFolder, "journal-*.jsonl").Order(StringComparer.Ordinal))
            foreach (string line in File.ReadAllLines(segment))
                if (JsonNode.Parse(line) is JsonObject read && (string?)read["event"] == "begin"
                    && (string?)read["step"]!["action"]!["key"] == "rollOver")
                    last = read["step"]!.AsObject();
        var ops = new List<string>();
        foreach (JsonNode? op in last!["ops"]!.AsArray())
        {
            string kind = (string)op!["kind"]!;
            if (kind is UndoOp.MoveApart or UndoOp.SetAside) ops.Add($"{kind} {op["from"]} {op["to"]}");
        }
        return ops;
    }

    private static string Relative(string full, string folder) => Path.GetRelativePath(folder, full).Replace('\\', '/');

    // ---- The contract's rows ---------------------------------------------------------

    public static TheoryData<int> Rows()
    {
        var rows = new TheoryData<int>();
        int count = ContractLoader.LoadJson("shared-rules.json")["undo"]!["netlifyRecordCases"]!.AsArray().Count;
        for (int index = 0; index < count; index++) rows.Add(index);
        return rows;
    }

    public static TheoryData<int, string> RowsInEachHome()
    {
        var rows = new TheoryData<int, string>();
        int count = ContractLoader.LoadJson("shared-rules.json")["undo"]!["netlifyRecordCases"]!.AsArray().Count;
        for (int index = 0; index < count; index++)
        {
            rows.Add(index, BuildRoot);
            rows.Add(index, MergedOutput);
        }
        return rows;
    }

    private static JsonObject Row(int index) =>
        ContractLoader.LoadJson("shared-rules.json")["undo"]!["netlifyRecordCases"]!.AsArray()[index]!.AsObject();

    /// <summary>Lays a row's files: the current record, and the legacy one in <paramref name="home"/>.</summary>
    private void Lay(JsonObject row, string home)
    {
        if ((string?)row["current"] is { } current)
        {
            var bytes = new List<byte>();
            if ((bool?)row["currentStartsWithAByteOrderMark"] == true) bytes.AddRange(new byte[] { 0xEF, 0xBB, 0xBF });
            bytes.AddRange(Encoding.UTF8.GetBytes(current));
            if ((bool?)row["currentEndsWithAByteThatIsNotUTF8"] == true) bytes.Add(0xFF);
            Write(Netlify, bytes.ToArray());
        }
        if ((string?)row["legacy"] is { } legacy) Write(Home(home), legacy);
    }

    /// <summary>Which record a deploy reads, and its site, by the contract (the mac's 1030); and the Roll Over sheet's sectionIsPinned asks the same rule.</summary>
    [Theory]
    [MemberData(nameof(RowsInEachHome))]
    public void WhichRecordADeployReadsIsTheContracts(int index, string home)
    {
        JsonObject row = Row(index);
        Lay(row, home);

        string? read = NetlifyRecords.RecordADeployReads(Netlify, Legacies);
        string reads = read is null ? "none" : read == Netlify ? "current" : "legacy";
        Assert.Equal((string)row["reads"]!, reads);
        Assert.Equal((string?)row["site"], NetlifyRecords.SiteADeployGoesOnWith(Netlify, Legacies));
        var course = Workspace().Course("ICS3U");
        Assert.Equal((string?)row["site"] is not null, RollOverFromTheMenu.SectionIsPinned(Folder, course, 1));
    }

    /// <summary>Every row rolled over, undone and redone leaves a deploy on the same site; a record no deploy goes on with a site from is never moved (the mac's 1082).</summary>
    [Theory]
    [MemberData(nameof(RowsInEachHome))]
    public void EveryRecordStateRolledOverUndoneAndRedoneLeavesADeployOnTheSameSite(int index, string home)
    {
        JsonObject row = Row(index);
        Lay(row, home);
        string before = Site;

        RollOverOntoANewWebsite();
        if ((string?)row["site"] is null)
        {
            Assert.Empty(RecordOps());
            Assert.Equal(before, Site);
            return;
        }
        Assert.Equal("none", Site);
        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door().Undo().Kind);
        Assert.Equal(before, Site);
        Assert.Equal(UndoOutcomeKind.Redone, _scribe.Door().Redo().Kind);
        Assert.Equal("none", Site);
    }

    /// <summary>The mac's 593: a legacy record alone is brought in, moved apart by the step, and Undo leaves it where a deploy reads it.</summary>
    [Theory]
    [InlineData(BuildRoot)]
    [InlineData(MergedOutput)]
    public void ALegacyRecordAloneIsRolledOverUndoneAndDeploysToTheSameSite(string home)
    {
        Write(Home(home), """{"id": "legacy-good"}""");

        string reply = RollOverOntoANewWebsite();

        Assert.False(File.Exists(Home(home)), "brought into the working folder, not moved where it lay");
        Assert.Equal([$"moveApart {Relative(Netlify, Folder)} {Relative(KeptNetlify, Folder)}"], RecordOps());
        Assert.Contains("legacy-good", File.ReadAllText(KeptNetlify));
        Assert.Contains($".netlify_sites/section1.previous-{Stamp}.json", reply);
        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door().Undo().Kind);
        Assert.Equal("""{"id": "legacy-good"}""", File.ReadAllText(Netlify));
        Assert.Equal("legacy-good", Site);
    }

    /// <summary>The mac's 630 and 1341: a legacy record saying what the current one says, in the same or other bytes, is only removed.</summary>
    [Theory]
    [InlineData(BuildRoot, """{"id": "current-site"}""")]
    [InlineData(MergedOutput, """{"id": "current-site"}""")]
    [InlineData(BuildRoot, """{"id":"current-site"}""")]
    [InlineData(MergedOutput, """{"id":"current-site"}""")]
    public void ALegacyRecordSayingTheSameIsOnlyRemoved(string home, string legacy)
    {
        Write(Netlify, "{\n  \"id\": \"current-site\"\n}");
        Write(Home(home), legacy);

        RollOverOntoANewWebsite();

        Assert.False(File.Exists(Home(home)));
        Assert.False(File.Exists(Leftover()), "the same site is never a leftover");
        Assert.Equal([$"moveApart {Relative(Netlify, Folder)} {Relative(KeptNetlify, Folder)}"], RecordOps());
        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door().Undo().Kind);
        Assert.Equal("current-site", Site);
    }

    /// <summary>The mac's 696: a different legacy record is a leftover, set aside on its own and never named in the kept files; Undo puts both back.</summary>
    [Theory]
    [InlineData(BuildRoot)]
    [InlineData(MergedOutput)]
    public void ADifferentLeftoverIsSetAsideInTheStepAndUndoPutsBothBack(string home)
    {
        Write(Netlify, """{"id": "current-site"}""");
        Write(Home(home), """{"id": "legacy-other"}""");

        string reply = RollOverOntoANewWebsite();

        string keptLeftover = Path.Combine(Sites, $"section1.from-built-output.previous-{Stamp}.json");
        Assert.Equal([$"moveApart {Relative(Netlify, Folder)} {Relative(KeptNetlify, Folder)}",
                      $"setAside {Relative(Leftover(), Folder)} {Relative(keptLeftover, Folder)}"], RecordOps());
        Assert.False(File.Exists(Home(home)));
        Assert.Contains("legacy-other", File.ReadAllText(keptLeftover));
        Assert.DoesNotContain("from-built-output", reply);
        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door().Undo().Kind);
        Assert.Contains("current-site", File.ReadAllText(Netlify));
        Assert.Contains("legacy-other", File.ReadAllText(Leftover()));
        Assert.Equal("current-site", Site);
    }

    /// <summary>The mac's 1184: a leftover changed after the rollover is left where it is; the record still goes back.</summary>
    [Theory]
    [InlineData(BuildRoot)]
    [InlineData(MergedOutput)]
    public void ALeftoverChangedIsLeftAndTheRecordGoesBack(string home)
    {
        Write(Netlify, """{"id": "current-site"}""");
        Write(Home(home), """{"id": "legacy-other"}""");
        RollOverOntoANewWebsite();
        string keptLeftover = Path.Combine(Sites, $"section1.from-built-output.previous-{Stamp}.json");
        File.WriteAllText(keptLeftover, """{"id": "changed-since"}""");

        _scribe.Door().Undo();

        Assert.Contains("current-site", File.ReadAllText(Netlify));
        Assert.Contains("changed-since", File.ReadAllText(keptLeftover));
        Assert.Equal("current-site", Site);
    }

    /// <summary>The mac's 1162 and 1234: a current record no deploy can parse goes to the next free unreadable name; the good legacy record stays the website.</summary>
    [Theory]
    [InlineData(BuildRoot, false)]
    [InlineData(MergedOutput, false)]
    [InlineData(BuildRoot, true)]
    [InlineData(MergedOutput, true)]
    public void ABrokenCurrentRecordIsTheLeftoverAndTheGoodLegacyRecordStaysTheWebsite(string home, bool anUnreadableIsAlreadyThere)
    {
        if (anUnreadableIsAlreadyThere) Write(Unreadable(), "older");
        Write(Netlify, """{"id": "cur""");
        Write(Home(home), """{"id": "legacy-good"}""");

        RollOverOntoANewWebsite();

        string aside = Unreadable(anUnreadableIsAlreadyThere ? 2 : 1);
        Assert.Equal("""{"id": "cur""", File.ReadAllText(aside));
        Assert.Equal([$"moveApart {Relative(Netlify, Folder)} {Relative(KeptNetlify, Folder)}"], RecordOps());
        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door().Undo().Kind);
        Assert.Equal("""{"id": "legacy-good"}""", File.ReadAllText(Netlify));
        Assert.Equal("legacy-good", Site);
    }

    /// <summary>The mac's 1213: a legacy record that is not JSON, alone, is a new website with none before: nothing moved.</summary>
    [Theory]
    [InlineData(BuildRoot)]
    [InlineData(MergedOutput)]
    public void ALegacyRecordThatIsNotJSONAloneIsANewWebsiteWithNoneBefore(string home)
    {
        Write(Home(home), "not json");

        RollOverOntoANewWebsite();

        Assert.Equal("not json", File.ReadAllText(Home(home)));
        Assert.Empty(RecordOps());
        Assert.False(Directory.Exists(Sites));
    }

    /// <summary>The mac's 1306: a leftover already there takes the next free name, and both are set aside.</summary>
    [Theory]
    [InlineData(BuildRoot)]
    [InlineData(MergedOutput)]
    public void ALeftoverAlreadyThereTakesTheNextFreeNameAndNeverRefuses(string home)
    {
        Write(Netlify, """{"id": "current-site"}""");
        Write(Leftover(), """{"id": "older-leftover"}""");
        Write(Home(home), """{"id": "legacy-other"}""");

        RollOverOntoANewWebsite();

        List<string> ops = RecordOps();
        Assert.Equal(3, ops.Count);
        Assert.Contains(ops, op => op.StartsWith($"setAside {Relative(Leftover(), Folder)} ", StringComparison.Ordinal));
        Assert.Contains(ops, op => op.StartsWith($"setAside {Relative(Leftover(2), Folder)} ", StringComparison.Ordinal));
        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door().Undo().Kind);
        Assert.Contains("legacy-other", File.ReadAllText(Leftover(2)));
        Assert.Contains("older-leftover", File.ReadAllText(Leftover()));
    }
}
