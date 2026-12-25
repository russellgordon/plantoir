using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #949 E7 (the Windows copy of the mac's u7-19b and u7-19c; Round 19
/// number 1, Round 21 number 4, Round 27 number 2): while a course's Unit word
/// is being renamed it is a LONG change of the course. Every item a Rename
/// folder greys is greyed, in every window, with
/// <c>undo.wording.unitWordRenameUnderWayMenuReason</c> under it (Restore Whole
/// Course, Rename Course and the assistant's Put Back among them); Add Class…
/// is refused on the menu and in the assistant window with
/// <c>refusedForAnotherChange.addClass</c> then <c>waitAMoment</c>; another
/// program (the outside assistants' server) sees the rename's build lease; the
/// claim and the lease are let go on every path, a failure too. The rename is
/// held part way by its own seam (<see cref="UnitWordRenamer.AfterThePlanIsRead"/>),
/// never by a timed wait.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UnitWordRenameGreysTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "ICS3U";
    private const string DayOne = "---\ntitle: Unit 1, Day 1\npublish: true\n---\n## Agenda\n";
    private const string ConfigBefore = "{\n  \"course_code\" : \"ICS3U\",\n  \"course_name\" : \"Introduction to Computer Science\",\n  \"num_sections\" : 1,\n  \"per_section_files\" : [\n\n  ],\n  \"per_section_folders\" : [\n    \"All Classes\"\n  ],\n  \"section_numbers\" : [\n    1\n  ],\n  \"shared_folders\" : [\n    \"Concepts\"\n  ]\n}";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-unit-word-rename-greys-");
    private readonly List<UndoTrailLine> _trail = [];

    // MARK: - Computed properties

    private string Folder => Path.Combine(_root, "wf");
    private string CoursesDirectory => Path.Combine(Folder, "courses");
    private string RenameRoot => Path.Combine(_root, "rename");
    private string RenameCourses => Path.Combine(RenameRoot, "courses");
    private string OldDayOne => Path.Combine(RenameCourses, Code, "section1", "All Classes", "Unit 1, Day 1.md");

    private static string Reason =>
        ContractLoader.LoadJson("shared-rules.json")["undo"]!["wording"]!["unitWordRenameUnderWayMenuReason"]!.ToString();

    private static string Refused(string noun, string course)
    {
        JsonNode refused = ContractLoader.LoadJson("shared-rules.json")["undo"]!["wording"]!["refusedForAnotherChange"]!;
        string first = refused["addClass"]!.ToString().Replace("{noun}", noun).Replace("{CODE}", course);
        return first + "\n\n" + refused["waitAMoment"]!.ToString();
    }

    // MARK: - Initializer

    public UnitWordRenameGreysTests()
    {
        CourseActivity.Reset();
        Directory.CreateDirectory(Path.Combine(CoursesDirectory, Code));
    }

    // MARK: - Functions

    public void Dispose()
    {
        UnitWordRenamer.AfterThePlanIsRead = null;
        CourseActivity.Reset();
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    /// <summary>Every reader a Rename folder greys through, asked for <paramref name="course"/> in <paramref name="folder"/>.</summary>
    private static List<string> WhatIsGreyed(string folder, string course)
    {
        var greyed = new List<string>();
        if (CourseActivity.LongChangeIsUnderWay(folder, course)) greyed.Add("long change");
        if (CourseActivity.LongChangeMenuReason(folder, course) is { } reason) greyed.Add("reason: " + reason);
        if (CourseActivity.BusyReason(folder, course) is { } busy) greyed.Add("busy: " + busy);
        foreach (SubjectMenuRules.Row row in new[] { SubjectMenuRules.Row.Course, SubjectMenuRules.Row.Section, SubjectMenuRules.Row.Backup, SubjectMenuRules.Row.Archived })
        {
            if (CourseActivity.StructuralHoldOn(row, folder, course)) greyed.Add("structural hold: " + row);
            if (CourseActivity.FolderRenameUnderWayOn(row, folder, course)) greyed.Add("folder rename on: " + row);
        }
        if (AssistSectionRestore.WaitsForARename(course, Path.Combine(folder, "courses"))) greyed.Add("put back");
        return greyed;
    }

    private static List<string> GreyedWithTheReason(string reason) =>
    [
        "long change",
        "reason: " + reason,
        "busy: " + reason,
        "structural hold: Course",
        "folder rename on: Course",
        "structural hold: Section",
        "folder rename on: Section",
        "structural hold: Backup",
        "structural hold: Archived",
        "put back",
    ];

    /// <summary>
    /// Every item a Rename folder greys (Rename Course and Restore Whole
    /// Course are the course and backup rows' structural hold; Put Back is the
    /// assistant's) is greyed with the Unit word's own reason while the claim
    /// is held, for that course only, and nothing once it is let go. MUST FAIL
    /// with <c>LongChangeIsUnderWay</c> not reading the claim.
    /// </summary>
    [Fact]
    public void WhileTheUnitWordIsRenamedEveryItemARenameFolderGreysIsGreyedWithItsReason()
    {
        Assert.Empty(WhatIsGreyed(Folder, Code));
        IDisposable claim = CourseActivity.BeginUnitWordRename(Folder, Code);

        Assert.Equal(GreyedWithTheReason(Reason), WhatIsGreyed(Folder, Code));
        Assert.Empty(WhatIsGreyed(Folder, "MPM2D"));

        claim.Dispose();
        Assert.Empty(WhatIsGreyed(Folder, Code));
    }

    /// <summary>
    /// The reason is the Unit word's, never the Rename folder's or the
    /// restore's; a Rename folder of the course is said first, as the mac's
    /// <c>longChangeHoldReason</c> orders them. MUST FAIL with the reason line
    /// the folder rename's.
    /// </summary>
    [Fact]
    public void TheReasonIsTheUnitWordsAndARenameFolderIsSaidFirst()
    {
        using IDisposable claim = CourseActivity.BeginUnitWordRename(Folder, Code);
        Assert.Equal(Reason, CourseActivity.LongChangeMenuReason(Folder, Code));
        Assert.NotEqual(SpecialNames.RenameFolderUnderWayMenuReason, Reason);

        using var folderRename = CourseActivity.BeginFolderRename(Folder, Code)!;
        // Which reason it is, not its words: those are pinned once, in SpecialFolderRenamerTests.
        string? during = CourseActivity.LongChangeMenuReason(Folder, Code);
        Assert.True(string.Equals(during, SpecialNames.RenameFolderUnderWayMenuReason, StringComparison.Ordinal), "not the Rename folder's reason: " + during);
    }

    /// <summary>
    /// Every window re-applies what a long change greys on
    /// <see cref="CourseActivity.FolderRenameChanged"/> (the assistant window's
    /// Put Back and Copy a Page listen to it alone), so a second window learns
    /// of the rename when it begins and when it ends.
    /// </summary>
    [Fact]
    public void EveryWindowIsToldWhenTheRenameBeginsAndEnds()
    {
        int told = 0;
        void Count() => told++;
        CourseActivity.FolderRenameChanged += Count;
        try
        {
            IDisposable claim = CourseActivity.BeginUnitWordRename(Folder, Code);
            Assert.Equal(1, told);
            claim.Dispose();
            Assert.Equal(2, told);
            claim.Dispose();
            Assert.Equal(2, told);
        }
        finally { CourseActivity.FolderRenameChanged -= Count; }
    }

    /// <summary>
    /// Another program on this computer knows: the claim writes this copy's
    /// build lease for the course (the mac's <c>WorkLeaseRegistry</c> for
    /// u7-19b), which holds back an outside assistant's change
    /// (<c>OutsideChangeGate</c>) and every Undo of the course elsewhere; it
    /// goes when the claim does.
    /// </summary>
    [Fact]
    public void AnotherProgramSeesTheRenamesBuildLease()
    {
        string lease = Path.Combine(CoursesDirectory, ".internal", "activity", $"{Code}.{WorkLease.Building}.{Environment.ProcessId}.lease");
        IDisposable claim = CourseActivity.BeginUnitWordRename(Folder, Code);

        Assert.True(File.Exists(lease), "another program cannot see the rename");

        claim.Dispose();
        Assert.False(File.Exists(lease), "the rename's lease outlived it");
    }

    private Course MakeRenameCourse()
    {
        Directory.CreateDirectory(Path.Combine(RenameRoot, "Plantoir"));
        Course course = SectionAdderTests.MakeCourse(RenameRoot, Code, ConfigBefore);
        Directory.CreateDirectory(Path.GetDirectoryName(OldDayOne)!);
        File.WriteAllBytes(OldDayOne, new UTF8Encoding(false).GetBytes(DayOne));
        return course;
    }

    private UnitWordRenameOutcome Rename(Course course)
    {
        var list = new UndoForThisProcess(Path.Combine(_root, "list"), _trail.Add);
        UnitWordRenamePlan plan = UnitWordRenamer.Plan("Unit", "Module", UnitWordRenamer.Facts(course));
        return UnitWordRenamer.Rename(plan, course, RenameCourses, list, list.Door());
    }

    /// <summary>
    /// A real rename, held part way by its seam: greyed with the reason and
    /// its lease on disk while it runs, let go once it ends.
    /// </summary>
    [Fact]
    public void ARealRenameGreysWhileItRunsAndLetsGoAfter()
    {
        Course course = MakeRenameCourse();
        string folder = HowITeachSettingsRow.WorkingFolderOf(course.DirectoryPath)!;
        string lease = Path.Combine(folder, "courses", ".internal", "activity", $"{Code}.{WorkLease.Building}.{Environment.ProcessId}.lease");
        List<string>? seen = null;
        bool leaseSeen = false;
        UnitWordRenamer.AfterThePlanIsRead = () =>
        {
            seen = WhatIsGreyed(folder, Code);
            leaseSeen = File.Exists(lease);
        };

        Rename(course);

        Assert.Equal(GreyedWithTheReason(Reason), seen);
        Assert.True(leaseSeen, "no lease while the rename ran");
        Assert.Empty(WhatIsGreyed(folder, Code));
        Assert.False(File.Exists(lease));
    }

    /// <summary>
    /// A rename that fails (a page changed after its plan, so the step is
    /// refused) lets the claim and the lease go too. MUST FAIL with the claim
    /// not released on a failed rename.
    /// </summary>
    [Fact]
    public void AFailedRenameLetsTheClaimGo()
    {
        Course course = MakeRenameCourse();
        string folder = HowITeachSettingsRow.WorkingFolderOf(course.DirectoryPath)!;
        string lease = Path.Combine(folder, "courses", ".internal", "activity", $"{Code}.{WorkLease.Building}.{Environment.ProcessId}.lease");
        UnitWordRenamer.AfterThePlanIsRead = () =>
            File.WriteAllBytes(OldDayOne, new UTF8Encoding(false).GetBytes("---\ntitle: Unit 1, Day 1 (changed)\n---\n"));

        Assert.Throws<UnitWordRenameProblem>(() => Rename(course));

        Assert.Empty(WhatIsGreyed(folder, Code));
        Assert.False(File.Exists(lease), "a failed rename left its lease");
    }

    // MARK: - Functions: Add Class…

    public static readonly TheoryData<string, string, string> AddClassCalls = new()
    {
        // surface, tool, the call's own arguments beyond course and section
        { "Menu", "add_next_class", """{"unit":"next"}""" },
        { "Menu", "plan_add_next_class", """{"unit":"next"}""" },
        { "Menu", "add_next_class", """{"duplicate":"section1/All Classes/Unit 1, Day 1.md"}""" },
        { "LocalWindow", "add_next_class", """{"unit":"next"}""" },
        { "LocalWindow", "plan_add_next_class", """{"duplicate":"section1/All Classes/Unit 1, Day 1.md"}""" },
        { "LocalWindow", "add_next_class", "{}" },
    };

    private static JsonObject Call(string tool, string extra)
    {
        var arguments = (JsonObject)JsonNode.Parse(extra)!;
        arguments["course"] = Code;
        arguments["section"] = 1;
        return new JsonObject
        {
            ["id"] = "call-1",
            ["function"] = new JsonObject { ["name"] = tool, ["arguments"] = arguments.ToJsonString() },
        };
    }

    private AssistToolRunner Runner(CannedTools tools, AssistSurface surface, ClassNoun noun) =>
        new(tools, Code, 1, surface) { CourseNoun = noun, WorkingFolder = Folder };

    /// <summary>
    /// Add Class… in a new unit, as a copy, and the next class, on the menu
    /// and in the assistant window, is refused before the server is called,
    /// with Round 21 number 4's sentence then the wait. MUST FAIL with the
    /// refusal on the menu surface only.
    /// </summary>
    [Theory]
    [MemberData(nameof(AddClassCalls))]
    public async Task AddClassIsRefusedOnEverySurfaceWhileTheUnitWordIsRenamed(string surface, string tool, string extra)
    {
        using IDisposable claim = CourseActivity.BeginUnitWordRename(Folder, Code);
        var tools = new CannedTools();

        var (answer, handed) = await Runner(tools, Enum.Parse<AssistSurface>(surface), ClassNoun.Class).Run(Call(tool, extra), default);

        Assert.True(handed);
        Assert.Equal(Refused("class", Code), answer.Summary);
        // With Try Again in the menu's dialog, which then saves a copy of the course (ruling 223.10).
        Assert.True(answer.SaveStopped is { IsForAnotherChange: true });
        Assert.Equal(answer.Summary, answer.SaveStopped!.AsSentences);
        Assert.Empty(tools.Calls);
    }

    /// <summary>
    /// The course's own class word (Round 27 number 2): a club's Add Meeting…
    /// says "meeting". MUST FAIL with the noun hard-coded "class".
    /// </summary>
    [Fact]
    public async Task AClubsRefusalSaysMeeting()
    {
        using IDisposable claim = CourseActivity.BeginUnitWordRename(Folder, Code);

        var (answer, _) = await Runner(new CannedTools(), AssistSurface.Menu, ClassNoun.Meeting).Run(Call("add_next_class", """{"unit":"next"}"""), default);

        Assert.Equal(Refused("meeting", Code), answer.Summary);
        Assert.Equal(Refused("class", Code), answer.Detail);   // the model's
    }

    /// <summary>Several days on the end of a unit are "The classes" (ruling 220.3), however the number is written. MUST FAIL with the count written as 1.</summary>
    [Theory]
    [InlineData("add_next_class", "{\"unit\":\"1\",\"days\":\"3\"}")]
    [InlineData("plan_add_next_class", "{\"unit\":1,\"days\":3}")]
    public async Task SeveralClassesRefusedAreCalledClasses(string tool, string extra)
    {
        using IDisposable claim = CourseActivity.BeginUnitWordRename(Folder, Code);

        var (answer, _) = await Runner(new CannedTools(), AssistSurface.LocalWindow, ClassNoun.Meeting).Run(Call(tool, extra), default);

        Assert.Equal(Refused("meetings", Code), answer.Summary);
        Assert.Equal(Refused("classes", Code), answer.Detail);   // the model's
    }

    /// <summary>Another course's rename refuses nothing here, and nothing is refused once the rename ends.</summary>
    [Fact]
    public async Task AddClassGoesAheadForAnotherCourseAndAfterTheRename()
    {
        IDisposable other = CourseActivity.BeginUnitWordRename(Folder, "MPM2D");
        var tools = new CannedTools();
        await Runner(tools, AssistSurface.Menu, ClassNoun.Class).Run(Call("add_next_class", """{"unit":"next"}"""), default);
        Assert.Single(tools.Calls);
        other.Dispose();

        IDisposable claim = CourseActivity.BeginUnitWordRename(Folder, Code);
        claim.Dispose();
        await Runner(tools, AssistSurface.LocalWindow, ClassNoun.Class).Run(Call("add_next_class", "{}"), default);
        Assert.Equal(2, tools.Calls.Count);
    }
}
