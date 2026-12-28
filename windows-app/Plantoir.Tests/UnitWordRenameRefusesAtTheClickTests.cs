using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #949 E7 review (the Windows copy of the mac's u7-19b, 19c and 19d): while
/// a course's Unit word is being renamed in any window, the acts that ask a
/// question or open a dialog first are refused at their click, with Round
/// 15's sentences then the wait, and the assistant window refuses the PLAN
/// to add a class, not only its Go. The claim is held by its own begin, never
/// by a timed wait.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UnitWordRenameRefusesAtTheClickTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "ICS3U";
    private const string Config = "{\n  \"course_code\" : \"ICS3U\",\n  \"course_name\" : \"Introduction to Computer Science\",\n  \"num_sections\" : 1,\n  \"per_section_files\" : [\n\n  ],\n  \"per_section_folders\" : [\n    \"All Classes\"\n  ],\n  \"section_numbers\" : [\n    1\n  ],\n  \"shared_folders\" : [\n    \"Concepts\"\n  ]\n}";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-unit-word-refuses-at-the-click-");

    // MARK: - Computed properties

    private string CoursesDirectory => Path.Combine(_root, "courses");

    private static JsonNode Wording => ContractLoader.LoadJson("shared-rules.json")["undo"]!["wording"]!["refusedForAnotherChange"]!;

    private static string Said(string first) => first + "\n\n" + Wording["waitAMoment"]!.ToString();

    private static string Sentence(string key, int section = 0) =>
        Said(Wording[key]!.ToString().Replace("{CODE}", Code).Replace("{N}", section.ToString()).Replace("{noun}", "class"));

    // MARK: - Initializer

    public UnitWordRenameRefusesAtTheClickTests()
    {
        CourseActivity.Reset();
        Directory.CreateDirectory(Path.Combine(_root, "Plantoir"));
    }

    // MARK: - Functions

    public void Dispose()
    {
        CourseActivity.Reset();
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private Course MakeCourse() => SectionAdderTests.MakeCourse(_root, Code, Config);

    /// <summary>The words pinned by key: what each refusal below must say.</summary>
    [Fact]
    public void TheSentencesAreTheContractsByKey()
    {
        Assert.Equal(Sentence("restoreCourse"), Plantoir.Core.Undo.RefusedForAnotherChange.Said(Plantoir.Core.Undo.RefusedForAnotherChange.RestoreCourse(Code, false)));
        Assert.Equal(Sentence("renameCourse"), Plantoir.Core.Undo.RefusedForAnotherChange.Said(Plantoir.Core.Undo.RefusedForAnotherChange.RenameCourse(Code, false)));
        Assert.Equal(Sentence("restoreSection", 1), Plantoir.Core.Undo.RefusedForAnotherChange.Said(Plantoir.Core.Undo.RefusedForAnotherChange.RestoreSection(1, Code, false)));
        Assert.Equal(Sentence("addSection", 2), Plantoir.Core.Undo.RefusedForAnotherChange.Said(Plantoir.Core.Undo.RefusedForAnotherChange.AddSection(2, Code, false)));
    }

    /// <summary>
    /// Restore Whole Course, at the click and at each of the restore's own
    /// asks: refused with restoreCourse. MUST FAIL with the facts not reading
    /// the Unit word's claim.
    /// </summary>
    [Fact]
    public void RestoreWholeCourseIsRefusedWithRestoreCourse()
    {
        using IDisposable claim = CourseActivity.BeginUnitWordRename(_root, Code);

        var refusal = CourseRestorer.FirstWholeCourseRefusal(CourseRestorer.WholeCourseRefusalFactsNow(_root, Code));

        Assert.Equal(CourseRestorer.WholeCourseRefusal.UnitWordRenameUnderWay, refusal);
        Assert.Equal(Sentence("restoreCourse"), CourseRestorer.RefusalSentence(refusal!.Value, _root, Code));
        var thrown = Assert.Throws<CourseRestorer.RestoreException>(() => CourseRestorer.RefuseIfAnyApplies(_root, Code, null, null));
        Assert.Equal(Sentence("restoreCourse"), thrown.Message);
    }

    /// <summary>
    /// Rename Course, at the click and when the rename begins: refused with
    /// renameCourse, the course left as it was. The rename asks before it
    /// claims the course, so no window is told of a rename that never began.
    /// MUST FAIL with the rename not asking before its claim: asked again
    /// with the claim held it says the same sentence, but by then every
    /// window has greyed the course and let it go.
    /// </summary>
    [Fact]
    public async Task RenameCourseIsRefusedWithRenameCourse()
    {
        Course course = MakeCourse();
        using IDisposable claim = CourseActivity.BeginUnitWordRename(_root, Code);

        Assert.Equal(Sentence("renameCourse"), CourseRenamer.UnitWordRenameRefusal(_root, Code)!.Message);
        int claimsTold = 0;
        void Told() => claimsTold += 1;
        CourseActivity.FolderRenameChanged += Told;
        CourseRenameStopped thrown;
        try
        {
            thrown = await Assert.ThrowsAsync<CourseRenameStopped>(() =>
                CourseRenamer.RenameUnderWayAsync(course, "ICS4U", CoursesDirectory, new[] { Code }));
        }
        finally
        {
            CourseActivity.FolderRenameChanged -= Told;
        }
        Assert.Equal(Sentence("renameCourse"), thrown.Message);
        Assert.Equal(0, claimsTold);
        Assert.True(Directory.Exists(Path.Combine(CoursesDirectory, Code)));
    }

    /// <summary>
    /// Restore Section N (the engine both it and Put Back reach) and the
    /// assistant's Put Back: refused with restoreSection before the backup is
    /// read. MUST FAIL with the engine not asking the claim.
    /// </summary>
    [Fact]
    public void RestoreSectionAndPutBackAreRefusedWithRestoreSection()
    {
        MakeCourse();
        using IDisposable claim = CourseActivity.BeginUnitWordRename(_root, Code);
        string missing = Path.Combine(_root, "backups", "ICS3U_backup_2026-09-01_120000.zip");
        var item = new BackupItem(Code, new DateTime(2026, 9, 1, 12, 0, 0), missing);

        var engine = Assert.Throws<CourseRestorer.RestoreException>(() => CourseRestorer.RestoreSection(1, item, CoursesDirectory));
        Assert.Equal(Sentence("restoreSection", 1), engine.Message);
        var putBack = Assert.Throws<AssistSectionRestore.Problem>(() =>
            AssistSectionRestore.RestoreSayingWhatWasKept(missing, Code, 1, CoursesDirectory));
        Assert.Equal(Sentence("restoreSection", 1), putBack.Message);
    }

    /// <summary>
    /// Add Section: the menu's click says Round 23 number 2's sentence for the
    /// number the dialog offers, the dialog's Add waits with the reason line,
    /// and the add itself is refused when the click beat the grey. MUST FAIL
    /// with SectionAdder not asking the long change.
    /// </summary>
    [Fact]
    public void AddSectionWaitsAndIsRefusedWithAddSection()
    {
        Course course = MakeCourse();
        using IDisposable claim = CourseActivity.BeginUnitWordRename(_root, Code);

        Assert.Equal(Sentence("addSection", 2), SectionAdder.WaitsForTheUnitWord(_root, course));
        Assert.Equal(SpecialNames.UnitWordRenameUnderWayMenuReason, SectionAdder.AddWaits(course));
        var thrown = Assert.Throws<SectionAdder.SectionAddException>(() => SectionAdder.AddSection(2, course));
        Assert.Equal(Sentence("addSection", 2), thrown.Message);
        Assert.False(Directory.Exists(course.SectionDirectory(2)));
    }

    /// <summary>Once the rename ends nothing here waits.</summary>
    [Fact]
    public void NothingWaitsOnceTheRenameEnds()
    {
        Course course = MakeCourse();
        CourseActivity.BeginUnitWordRename(_root, Code).Dispose();

        Assert.Null(CourseRestorer.FirstWholeCourseRefusal(CourseRestorer.WholeCourseRefusalFactsNow(_root, Code)));
        Assert.Null(CourseRenamer.UnitWordRenameRefusal(_root, Code));
        Assert.Null(SectionAdder.WaitsForTheUnitWord(_root, course));
        Assert.Null(SectionAdder.AddWaits(course));
    }

    // MARK: - Functions: the assistant window's plan

    private static JsonObject AddNextClassReply() => new()
    {
        ["role"] = "assistant",
        ["content"] = "",
        ["tool_calls"] = new JsonArray(new JsonObject
        {
            ["id"] = "call-1",
            ["type"] = "function",
            ["function"] = new JsonObject { ["name"] = "add_next_class", ["arguments"] = """{"course":"ICS3U","section":1}""" },
        }),
    };

    /// <summary>
    /// A typed "add the next class" in the assistant window, Confirm Changes
    /// on: the PLAN is refused with Round 21 number 4's sentence and no
    /// "Shall I go ahead?" goes up; only S3's read-only reading reaches the server. MUST FAIL with the
    /// plan not asking the claim before the server.
    /// </summary>
    [Fact]
    public async Task TheWindowsPlanToAddAClassIsRefusedAtThePlan()
    {
        using IDisposable claim = CourseActivity.BeginUnitWordRename(_root, Code);
        var model = new WindowBindingContractTests.ScriptedModel();
        model.Then(AddNextClassReply(), "tool_calls");
        model.Then(new JsonObject { ["role"] = "assistant", ["content"] = "Hello." }, "stop");
        var tools = new CannedTools();
        var schemas = ContractLoader.LoadJson("assist-cases.json")["toolSchemas"]!["local"]!.DeepClone().AsArray();
        var agent = new AssistAgent(model, tools, schemas, Code, 1)
        {
            CourseNoun = ClassNoun.Class,
            ConfirmationMode = () => true,
            WorkingFolder = _root,
        };

        var lines = await agent.Say("Add the next class", CancellationToken.None);

        string seen = string.Join(" | ", lines.Select(line => line.Speaker + ": " + line.Text))
                      + " || calls: " + string.Join(",", tools.Calls.Select(call => call.Name));
        // Only S3's read-only reading of the next class (#440) reaches the server; the plan shown is never asked for.
        Assert.True(tools.Calls.Count == 1 && tools.Calls[0].Name == "plan_add_next_class", seen);
        Assert.False(agent.IsAwaitingApproval, "a plan went up during the rename: " + seen);
        Assert.True(lines.Any(line => line.Text == Sentence("addClass")), seen);
    }
}
