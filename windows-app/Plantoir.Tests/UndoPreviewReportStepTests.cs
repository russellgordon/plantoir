using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #899 Win-18 (the Windows copy of the mac's U4d-5, 5f, 5b2 and P2's
/// landing; <c>UndoPreviewFoundFoldersStepTests.swift</c> by meaning): given
/// the bytes of a preview's report file and the SHA-256 its line names,
/// <see cref="PreviewReportStep.Land(byte[], string, Course, UndoStepMaker, UndoForThisProcess?, UndoDoor?)"/>
/// lands the report as ONE step (action <c>preview</c>, holds the course, no
/// section) or nothing: each member an <c>editJSON</c> of the settings, each
/// page a write planned from the bytes read once and compared, its new bytes
/// the splice of those bytes. Any mismatch lands nothing and writes nothing.
///
/// <para>Every test runs on its own list, LIVE, in folders under the temporary folder only.</para>
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoPreviewReportStepTests : IDisposable
{
    // ---- Stored properties -----------------------------------------------------------

    private const string ConfigBefore = "{\"course_code\":\"ICS3U\",\"course_name\":\"Introduction to Computer Science\",\"section_numbers\":[1],\"num_sections\":1,\"shared_folders\":[\"Concepts\"],\"per_section_folders\":[\"All Classes\"],\"per_section_files\":[]}";
    private const string ConceptsNoteBefore = "---\ntitle: Concepts\n---\n";
    private const string ClassPageBefore = "---\ntitle: Unit 1, Day 1\npublish: true\n---\n## Agenda\n";

    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-undo-preview-report").FullName;
    private readonly List<UndoTrailLine> _trail = [];

    // ---- Computed properties ---------------------------------------------------------

    private string ListFolder => Path.Combine(_root, "list");
    private string CourseFolder => Path.Combine(_root, "courses", "ICS3U");
    private string ConfigFile => Path.Combine(CourseFolder, "course_config.json");
    private string ConceptsNote => Path.Combine(CourseFolder, "Concepts", "Concepts.md");
    private string ClassPage => Path.Combine(CourseFolder, "section1", "All Classes", "Unit 1, Day 1.md");
    private static UndoStepMaker Maker => new("sectionWindow", PreviewReportStep.ActionKey);

    // ---- Initializer -----------------------------------------------------------------

    public UndoPreviewReportStepTests()
    {
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_root, "activity.txt"));
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        PreviewReportStep.AfterTheReadsAreCompared = null;
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private UndoForThisProcess List() => new(ListFolder, UndoMode.Live, _trail.Add);

    private Course MakeCourse()
    {
        Course course = SectionAdderTests.MakeCourse(_root, "ICS3U", ConfigBefore);
        WriteBytes(ConceptsNote, Encoding.UTF8.GetBytes(ConceptsNoteBefore));
        WriteBytes(ClassPage, Encoding.UTF8.GetBytes(ClassPageBefore));
        return course;
    }

    private static void WriteBytes(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private string ConfigSha() => Sha(File.ReadAllBytes(ConfigFile));

    /// <summary>A page entry of a report: a splice of the page's bytes as they are now.</summary>
    private static JsonObject PageEntry(string relative, byte[] read, long from, long remove, string insert) => new()
    {
        ["path"] = relative,
        ["readSha"] = Sha(read),
        ["from"] = from,
        ["remove"] = remove,
        ["insert"] = insert,
    };

    /// <summary>The settings part of a report: <c>expandable</c> added (absent before) and <c>shared_folders</c> changed.</summary>
    private JsonObject ConfigEntry(string? readSha = null) => new()
    {
        ["readSha"] = readSha ?? ConfigSha(),
        ["members"] = new JsonObject
        {
            ["expandable"] = new JsonObject { ["absentBefore"] = true, ["after"] = new JsonArray("Concepts") },
            ["shared_folders"] = new JsonObject { ["before"] = new JsonArray("Concepts"), ["after"] = new JsonArray("Concepts", "Notes") },
        },
    };

    private static byte[] Bytes(JsonObject report) => Encoding.UTF8.GetBytes(report.ToJsonString());

    private static IReadOnlyList<string>? Land(byte[] file, Course course, UndoForThisProcess list) =>
        PreviewReportStep.Land(file, Sha(file), course, Maker, list, list.Door()).Console;

    /// <summary>The two pages' splices: the note gains a line, the class page a date.</summary>
    private JsonObject TwoPagesReport()
    {
        byte[] note = File.ReadAllBytes(ConceptsNote);
        byte[] page = File.ReadAllBytes(ClassPage);
        int noteAt = Encoding.UTF8.GetByteCount("---\ntitle: Concepts\n");
        int pageAt = Encoding.UTF8.GetByteCount("---\ntitle: Unit 1, Day 1\n");
        return new JsonObject
        {
            ["pages"] = new JsonArray(
                PageEntry("Concepts/Concepts.md", note, noteAt, 0, "expandable: true\n"),
                PageEntry("section1/All Classes/Unit 1, Day 1.md", page, pageAt, 0, "date: 2026-09-08\n")),
            ["console"] = new JsonArray("📆 Gave 1 class its date."),
        };
    }

    private JsonObject NewestStep() => (JsonObject)WindowsActionsOnTheMacFixture.NewestBegin(ListFolder)!["step"]!;

    private void AssertNothingLanded(string configBefore, IReadOnlyList<string>? landed)
    {
        Assert.Null(landed);
        Assert.Equal(configBefore, File.ReadAllText(ConfigFile));
        Assert.Equal(ConceptsNoteBefore, File.ReadAllText(ConceptsNote));
        Assert.Equal(ClassPageBefore, File.ReadAllText(ClassPage));
        Assert.Empty(WindowsActionsOnTheMacFixture.BeginKeys(ListFolder));
    }

    /// <summary>1. The members are one step: action preview, the maker handed, holds the course, no section, one editJSON per member; absent before is absent.</summary>
    [Fact]
    public void TheMembersAreOneStepOfEditJson()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        var report = new JsonObject { ["config"] = ConfigEntry(), ["console"] = new JsonArray() };

        IReadOnlyList<string>? landed = Land(Bytes(report), course, list);

        Assert.NotNull(landed);
        JsonObject step = NewestStep();
        Assert.Equal("preview", (string?)step["action"]!["key"]);
        Assert.Equal("sectionWindow", (string?)step["madeBy"]);
        Assert.Equal("course", (string?)step["holds"]);
        Assert.Null(step["section"]);
        var memberPaths = new List<string>();
        foreach (JsonNode? op in step["ops"]!.AsArray())
        {
            Assert.Equal("editJSON", (string?)op!["kind"]);
            JsonArray keyPath = op["keyPath"]!.AsArray();
            memberPaths.Add((string)keyPath[0]!);
            if ((string)keyPath[0]! == "expandable")
            {
                Assert.False(((JsonObject)op).ContainsKey("before"), "absent before is written as a value");
            }
        }
        Assert.Equal(new[] { "expandable", "shared_folders" }, memberPaths.ToArray());
        CourseConfiguration onDisk = CourseConfiguration.Load(ConfigFile);
        Assert.Contains("Notes", onDisk.SharedFolders);
    }

    /// <summary>2. Two pages are one step, each the splice of the bytes read; the console sentences come back.</summary>
    [Fact]
    public void TwoPagesAreOneStepEachTheSplice()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();

        IReadOnlyList<string>? landed = Land(Bytes(TwoPagesReport()), course, list);

        Assert.Equal(new[] { "📆 Gave 1 class its date." }, landed);
        Assert.Equal("---\ntitle: Concepts\nexpandable: true\n---\n", File.ReadAllText(ConceptsNote));
        Assert.Equal("---\ntitle: Unit 1, Day 1\ndate: 2026-09-08\npublish: true\n---\n## Agenda\n", File.ReadAllText(ClassPage));
        Assert.Single(WindowsActionsOnTheMacFixture.BeginKeys(ListFolder));
        Assert.Equal(2, NewestStep()["ops"]!.AsArray().Count);
    }

    /// <summary>3. An accented, CR LF page is spliced in BYTES: the offsets count UTF-8 bytes, and the CR LF outside the splice stays.</summary>
    [Fact]
    public void AnAccentedPageIsSplicedInBytes()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        byte[] page = Encoding.UTF8.GetBytes("---\r\ntitle: Café été\r\n---\r\nBody.\r\n");
        WriteBytes(ConceptsNote, page);
        int at = Encoding.UTF8.GetByteCount("---\r\ntitle: Café été\r\n");
        var report = new JsonObject { ["pages"] = new JsonArray(PageEntry("Concepts/Concepts.md", page, at, 0, "expandable: true\n")) };

        Assert.NotNull(Land(Bytes(report), course, list));

        Assert.Equal(Encoding.UTF8.GetBytes("---\r\ntitle: Café été\r\nexpandable: true\n---\r\nBody.\r\n"), File.ReadAllBytes(ConceptsNote));
    }

    /// <summary>4. The settings changed since the build read them (readSha differs): nothing lands.</summary>
    [Fact]
    public void ASettingsReadShaMismatchLandsNothing()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        JsonObject report = TwoPagesReport();
        report["config"] = ConfigEntry(Sha(Encoding.UTF8.GetBytes(ConfigBefore + " ")));

        AssertNothingLanded(ConfigBefore, Land(Bytes(report), course, list));
    }

    /// <summary>5. A page changed since the build read it (readSha differs): nothing lands.</summary>
    [Fact]
    public void APageReadShaMismatchLandsNothing()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        JsonObject report = TwoPagesReport();
        report["config"] = ConfigEntry();
        report["pages"]!.AsArray()[1]!["readSha"] = Sha(Encoding.UTF8.GetBytes("something else"));

        AssertNothingLanded(ConfigBefore, Land(Bytes(report), course, list));
    }

    /// <summary>
    /// 6. A page saved by the teacher after the comparison is never written
    /// over: whatever the door does with the step (refuse it, or move only
    /// the lines the build changed), every line the teacher saved stays, the
    /// line before the splice whole. A plan from a fresh read would splice
    /// the build's offsets into the teacher's bytes and break that line.
    /// </summary>
    [Fact]
    public void APageSavedAfterTheComparisonIsNeverWrittenOver()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        JsonObject report = TwoPagesReport();
        report["config"] = ConfigEntry();
        const string theirs = "---\ntitle: Unit 1, Day 1 (moved)\npublish: false\n---\n## Their agenda\n";
        PreviewReportStep.AfterTheReadsAreCompared = () => File.WriteAllText(ClassPage, theirs);

        Land(Bytes(report), course, list);

        string page = File.ReadAllText(ClassPage);
        Assert.Contains("title: Unit 1, Day 1 (moved)\n", page, StringComparison.Ordinal);
        Assert.Contains("publish: false\n", page, StringComparison.Ordinal);
        Assert.Contains("## Their agenda\n", page, StringComparison.Ordinal);
    }

    /// <summary>6b. The settings saved after the comparison are never written over either: the teacher's member stays.</summary>
    [Fact]
    public void SettingsSavedAfterTheComparisonAreNeverWrittenOver()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        var report = new JsonObject { ["config"] = ConfigEntry() };
        string theirs = ConfigBefore.Replace("Introduction", "Intro", StringComparison.Ordinal);
        PreviewReportStep.AfterTheReadsAreCompared = () => File.WriteAllText(ConfigFile, theirs);

        Land(Bytes(report), course, list);

        Assert.Contains("\"course_name\":\"Intro to Computer Science\"", File.ReadAllText(ConfigFile), StringComparison.Ordinal);
    }

    /// <summary>7. A splice out of range, a negative one, or one that is not a whole number: nothing lands.</summary>
    [Theory]
    [InlineData("out of range")]
    [InlineData("negative")]
    [InlineData("not whole")]
    [InlineData("a boolean")]
    public void ASpliceThatDoesNotFitLandsNothing(string how)
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        JsonObject report = TwoPagesReport();
        report["config"] = ConfigEntry();
        JsonNode page = report["pages"]!.AsArray()[0]!;
        if (how == "out of range") page["remove"] = 1000;
        if (how == "negative") page["from"] = -1;
        if (how == "not whole") page["from"] = 2.5;
        if (how == "a boolean") page["remove"] = true;

        AssertNothingLanded(ConfigBefore, Land(Bytes(report), course, list));
    }

    /// <summary>8. A path that is not a relative, '/'-separated .md inside the course (a backslash or a drive's colon is not '/'-separated on Windows): nothing lands.</summary>
    [Theory]
    [InlineData("../ICS4U/Concepts/Concepts.md")]
    [InlineData("/Concepts/Concepts.md")]
    [InlineData("Concepts//Concepts.md")]
    [InlineData("Concepts/./Concepts.md")]
    [InlineData("Concepts/Concepts.txt")]
    [InlineData("")]
    [InlineData("Concepts\\..\\..\\ICS4U\\Concepts.md")]
    [InlineData("C:/Concepts/Concepts.md")]
    public void ABadPathLandsNothing(string path)
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        JsonObject report = TwoPagesReport();
        report["config"] = ConfigEntry();
        report["pages"]!.AsArray()[0]!["path"] = path;

        AssertNothingLanded(ConfigBefore, Land(Bytes(report), course, list));
    }

    /// <summary>9. A member a preflight never writes: nothing lands.</summary>
    [Fact]
    public void AnUnknownMemberLandsNothing()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        JsonObject report = TwoPagesReport();
        JsonObject config = ConfigEntry();
        config["members"]!["course_name"] = new JsonObject { ["before"] = "Introduction to Computer Science", ["after"] = "Gone" };
        report["config"] = config;

        AssertNothingLanded(ConfigBefore, Land(Bytes(report), course, list));
    }

    /// <summary>10. The file's SHA-256 is not the line's, or console is not a list of strings: nothing lands.</summary>
    [Fact]
    public void AFileShaMismatchOrABadConsoleLandsNothing()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        JsonObject report = TwoPagesReport();
        report["config"] = ConfigEntry();
        byte[] file = Bytes(report);

        AssertNothingLanded(ConfigBefore,
            PreviewReportStep.Land(file, Sha(Encoding.UTF8.GetBytes("another report")), course, Maker, list, list.Door()).Console);

        report["console"] = new JsonArray("fine", 3);
        AssertNothingLanded(ConfigBefore, Land(Bytes(report), course, list));
    }

    /// <summary>11. The line names the file's SHA-256 as the build prints it; any other line names none.</summary>
    [Fact]
    public void TheLineNamesTheSha()
    {
        Assert.Equal("ab12", PreviewReportStep.Sha256InLine("PLANTOIR_PREFLIGHT_CHANGES: {\"sha256\": \"ab12\"}"));
        Assert.Null(PreviewReportStep.Sha256InLine("PLANTOIR_PREFLIGHT_CHANGES: {\"sha\": \"ab12\"}"));
        Assert.Null(PreviewReportStep.Sha256InLine("PLANTOIR_DATED: {\"sha256\": \"ab12\"}"));
    }

    /// <summary>12. Undo puts everything back; Redo lands it again byte for byte.</summary>
    [Fact]
    public void UndoPutsEverythingBackAndRedoLandsItAgain()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        JsonObject report = TwoPagesReport();
        report["config"] = ConfigEntry();
        Assert.NotNull(Land(Bytes(report), course, list));
        byte[] configAfter = File.ReadAllBytes(ConfigFile);
        byte[] noteAfter = File.ReadAllBytes(ConceptsNote);
        byte[] pageAfter = File.ReadAllBytes(ClassPage);

        UndoOutcome undone = list.Door().Undo();

        Assert.True(undone.Kind == UndoOutcomeKind.Undone, "undo: " + undone.Kind);
        Assert.Equal(ConfigBefore, File.ReadAllText(ConfigFile));
        Assert.Equal(ConceptsNoteBefore, File.ReadAllText(ConceptsNote));
        Assert.Equal(ClassPageBefore, File.ReadAllText(ClassPage));

        UndoOutcome redone = list.Door().Redo();

        Assert.True(redone.Kind == UndoOutcomeKind.Redone, "redo: " + redone.Kind);
        Assert.Equal(configAfter, File.ReadAllBytes(ConfigFile));
        Assert.Equal(noteAfter, File.ReadAllBytes(ConceptsNote));
        Assert.Equal(pageAfter, File.ReadAllBytes(ClassPage));
    }
}
