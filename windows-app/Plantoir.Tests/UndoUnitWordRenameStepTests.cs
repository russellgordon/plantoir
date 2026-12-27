using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #899 Win-17 (the Windows copy of the mac's U4d-3,
/// <c>UndoUnitWordRenameStepTests.swift</c>): the unit-word rename keeps its
/// plan and writes nothing until ONE step is made (action
/// <c>renameUnitWord</c>, made by the sheet, holds the course, no section):
/// each class page a file <c>move</c>, first in the step's ops, its new text
/// named at the NEW name; each other linking page a change planned from the
/// bytes read; <c>unit_word</c> an <c>editJSON</c> member. The record is
/// written before the step, removed after it is made, put back byte for byte
/// after a refusal; the trail line only after the step.
///
/// <para>Every test runs on its own list, LIVE, in folders under the temporary folder only.</para>
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoUnitWordRenameStepTests : IDisposable
{
    // ---- Stored properties -----------------------------------------------------------

    private const string DayOne = "---\ntitle: Unit 1, Day 1\npublish: true\n---\n## Agenda\n";
    private const string DayTwo = "---\ntitle: Unit 1, Day 2\npublish: true\n---\nSee [[Unit 1, Day 1]].\n";
    private const string LoopsBefore = "---\ntitle: Loops\n---\nFirst met in [[Unit 1, Day 2]].\n";
    private const string ConfigBefore = "{\n  \"course_code\" : \"ICS3U\",\n  \"course_name\" : \"Introduction to Computer Science\",\n  \"num_sections\" : 1,\n  \"per_section_files\" : [\n\n  ],\n  \"per_section_folders\" : [\n    \"All Classes\"\n  ],\n  \"section_numbers\" : [\n    1\n  ],\n  \"shared_folders\" : [\n    \"Concepts\"\n  ]\n}";

    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-undo-unit-word").FullName;
    private readonly List<UndoTrailLine> _trail = [];

    // ---- Computed properties ---------------------------------------------------------

    private string ListFolder => Path.Combine(_root, "list");
    private string CoursesFolder => Path.Combine(_root, "courses");
    private string CourseFolder => Path.Combine(CoursesFolder, "ICS3U");
    private string ClassFolder => Path.Combine(CourseFolder, "section1", "All Classes");
    private string OldDayOne => Path.Combine(ClassFolder, "Unit 1, Day 1.md");
    private string OldDayTwo => Path.Combine(ClassFolder, "Unit 1, Day 2.md");
    private string Loops => Path.Combine(CourseFolder, "Concepts", "Loops.md");
    private string ConfigFile => Path.Combine(CourseFolder, "course_config.json");
    private string RecordFile => UnitWordRenamer.RenameMarkerPath(CourseFolder);
    private string TrailPath => Path.Combine(_root, "activity.txt");

    // ---- Initializer -----------------------------------------------------------------

    public UndoUnitWordRenameStepTests()
    {
        ActivityTrail.SetCustomLogPathForTesting(TrailPath);
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        UnitWordRenamer.AfterThePlanIsRead = null;
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private UndoForThisProcess List() => new(ListFolder, _trail.Add);

    /// <summary>The mac's recording: two class pages in section 1 (the second links to the first) and one course-level page linking to the second.</summary>
    private Course MakeCourse()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Plantoir"));
        Course course = SectionAdderTests.MakeCourse(_root, "ICS3U", ConfigBefore);
        WriteText(OldDayOne, DayOne);
        WriteText(OldDayTwo, DayTwo);
        WriteText(Loops, LoopsBefore);
        return course;
    }

    private static void WriteText(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new UTF8Encoding(false).GetBytes(text));
    }

    private UnitWordRenameOutcome Rename(Course course, UndoForThisProcess list, string newWord = "Module")
    {
        UnitWordRenamePlan plan = UnitWordRenamer.Plan("Unit", newWord, UnitWordRenamer.Facts(course));
        return UnitWordRenamer.Rename(plan, course, CoursesFolder, list, list.Door());
    }

    /// <summary>Every op of the newest step as "kind path" (a move as "move from -> to").</summary>
    private List<string> NewestStepOps()
    {
        var ops = new List<string>();
        JsonObject begin = WindowsActionsOnTheMacFixture.NewestBegin(ListFolder)!;
        foreach (JsonNode? op in begin["step"]!["ops"]!.AsArray())
        {
            string kind = (string)op!["kind"]!;
            if (kind == "move") ops.Add("move " + (string)op["from"]! + " -> " + (string)op["to"]!);
            else ops.Add(kind + " " + (string?)op["path"]);
        }
        return ops;
    }

    private int RenamedLines()
    {
        if (!File.Exists(TrailPath)) return 0;
        int count = 0;
        foreach (string line in File.ReadAllLines(TrailPath))
        {
            if (line.Contains("renamed the word for a unit from", StringComparison.Ordinal)) count++;
        }
        return count;
    }

    private static List<string> NamesIn(string folder)
    {
        var names = new List<string>();
        foreach (string file in Directory.GetFiles(folder)) names.Add(Path.GetFileName(file));
        names.Sort(StringComparer.Ordinal);
        return names;
    }

    /// <summary>
    /// 1. The rename is ONE step, <c>renameUnitWord</c> made by the sheet,
    /// holding the course: each class page a move, the moves first, its new
    /// text at the new name, the linking page, and <c>unit_word</c>. MUST
    /// FAIL before Win-17 (no step).
    /// </summary>
    [Fact]
    public void TheRenameIsOneStep()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();

        UnitWordRenameOutcome outcome = Rename(course, list);

        Assert.Equal(new[] { "renameUnitWord" }, WindowsActionsOnTheMacFixture.BeginKeys(ListFolder));
        JsonObject begin = WindowsActionsOnTheMacFixture.NewestBegin(ListFolder)!;
        Assert.StartsWith("sheet", (string)begin["step"]!["madeBy"]!, StringComparison.Ordinal);
        List<string> ops = NewestStepOps();
        string all = string.Join(", ", ops);
        Assert.StartsWith("move courses/ICS3U/section1/All Classes/Unit 1, Day 1.md -> courses/ICS3U/section1/All Classes/Module 1, Day 1.md", ops[0], StringComparison.Ordinal);
        Assert.StartsWith("move courses/ICS3U/section1/All Classes/Unit 1, Day 2.md -> courses/ICS3U/section1/All Classes/Module 1, Day 2.md", ops[1], StringComparison.Ordinal);
        bool titleAtTheNewName = ops.Contains("editLine courses/ICS3U/section1/All Classes/Module 1, Day 1.md")
            || ops.Contains("writeFile courses/ICS3U/section1/All Classes/Module 1, Day 1.md");
        Assert.True(titleAtTheNewName, "the new title is not named at the new name: " + all);
        bool loopsInTheStep = ops.Contains("editLine courses/ICS3U/Concepts/Loops.md") || ops.Contains("writeFile courses/ICS3U/Concepts/Loops.md");
        Assert.True(loopsInTheStep, "the linking page is not in the step: " + all);
        Assert.Contains("editJSON courses/ICS3U/course_config.json", ops);
        Assert.Equal("---\ntitle: Module 1, Day 1\npublish: true\n---\n## Agenda\n", File.ReadAllText(Path.Combine(ClassFolder, "Module 1, Day 1.md")));
        Assert.Equal("---\ntitle: Module 1, Day 2\npublish: true\n---\nSee [[Module 1, Day 1]].\n", File.ReadAllText(Path.Combine(ClassFolder, "Module 1, Day 2.md")));
        Assert.Equal("---\ntitle: Loops\n---\nFirst met in [[Module 1, Day 2]].\n", File.ReadAllText(Loops));
        Assert.False(File.Exists(OldDayOne));
        Assert.Equal("Module", course.Configuration.UnitWord);
        Assert.Contains("\"Module\"", File.ReadAllText(ConfigFile), StringComparison.Ordinal);
        Assert.Equal(2, outcome.PagesRenamed);
        Assert.Equal(2, outcome.LinksRewritten);
        Assert.Equal(0, outcome.PagesNotWritten);
    }

    /// <summary>
    /// 2. Nothing is on disk until the step: once every page is read and the
    /// step planned, the pages are at their old names, the settings as they
    /// were, the record written, and no trail line. MUST FAIL before Win-17.
    /// </summary>
    [Fact]
    public void NothingChangesUntilTheStepAndTheRecordIsWrittenFirst()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        bool looked = false;
        UnitWordRenamer.AfterThePlanIsRead = () =>
        {
            looked = true;
            Assert.Equal(DayOne, File.ReadAllText(OldDayOne));
            Assert.Equal(DayTwo, File.ReadAllText(OldDayTwo));
            Assert.Equal(LoopsBefore, File.ReadAllText(Loops));
            Assert.Equal(ConfigBefore, File.ReadAllText(ConfigFile));
            Assert.True(File.Exists(RecordFile), "the record is not written before the step");
            Assert.Equal(0, RenamedLines());
        };

        Rename(course, list);

        Assert.True(looked, "the rename has no point between the plan and the step");
        Assert.False(File.Exists(RecordFile), "the record outlived a whole rename");
        Assert.Equal(1, RenamedLines());
    }

    /// <summary>
    /// 3. A class page changed (its title line) after the plan: the step is
    /// refused, nothing moves, the settings stay, the record is gone (there
    /// was none), and no trail line. MUST FAIL before Win-17.
    /// </summary>
    [Fact]
    public void AClassPageChangedAfterThePlanChangesNothing()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        const string Changed = "---\ntitle: Unit 1, Day 1 (changed)\npublish: true\n---\n## Agenda\n";
        UnitWordRenamer.AfterThePlanIsRead = () => WriteText(OldDayOne, Changed);

        Assert.Throws<UnitWordRenameProblem>(() => Rename(course, list));

        Assert.Equal(Changed, File.ReadAllText(OldDayOne));
        Assert.Equal(DayTwo, File.ReadAllText(OldDayTwo));
        Assert.Equal(new[] { "Unit 1, Day 1.md", "Unit 1, Day 2.md" }, NamesIn(ClassFolder));
        Assert.Equal(LoopsBefore, File.ReadAllText(Loops));
        Assert.Equal(ConfigBefore, File.ReadAllText(ConfigFile));
        Assert.Equal("Unit", course.Configuration.UnitWord);
        Assert.False(File.Exists(RecordFile), "a refused rename left its record");
        Assert.Equal(0, RenamedLines());
    }

    /// <summary>
    /// 4. A linking page changed after the plan: refused, nothing changes. MUST
    /// FAIL before Win-17 (the old walk read the page after the moves).
    /// </summary>
    [Fact]
    public void ALinkingPageChangedAfterThePlanChangesNothing()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        const string Changed = "---\ntitle: Loops\n---\nFirst met in [[Unit 1, Day 2]], changed.\n";
        UnitWordRenamer.AfterThePlanIsRead = () => WriteText(Loops, Changed);

        Assert.Throws<UnitWordRenameProblem>(() => Rename(course, list));

        Assert.Equal(Changed, File.ReadAllText(Loops));
        Assert.Equal(new[] { "Unit 1, Day 1.md", "Unit 1, Day 2.md" }, NamesIn(ClassFolder));
        Assert.Equal(ConfigBefore, File.ReadAllText(ConfigFile));
    }

    /// <summary>
    /// 5. A record already there (a rename of the same word that stopped) is
    /// put back byte for byte after a refused step. MUST FAIL before Win-17
    /// (the old code wrote its own record over it and moved the pages).
    /// </summary>
    [Fact]
    public void ARefusedStepPutsTheEarlierRecordBackByteForByte()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        byte[] earlier = Encoding.UTF8.GetBytes("{ \"from\" : \"Unit\", \"to\" : \"Module\" }\r\n");
        Directory.CreateDirectory(Path.GetDirectoryName(RecordFile)!);
        File.WriteAllBytes(RecordFile, earlier);
        UnitWordRenamer.AfterThePlanIsRead = () => WriteText(OldDayOne, "---\ntitle: Unit 1, Day 1 (changed)\n---\n");

        Assert.Throws<UnitWordRenameProblem>(() => Rename(course, list));

        Assert.Equal(earlier, File.ReadAllBytes(RecordFile));
    }

    /// <summary>#1037: a record already there that another program holds refuses the rename, and is never written over as if there were none.</summary>
    [Fact]
    public void ARecordThatCannotBeReadRefusesTheRenameAndIsKept()
    {
        Course course = MakeCourse();
        byte[] earlier = Encoding.UTF8.GetBytes("{ \"from\" : \"Unit\", \"to\" : \"Module\" }\r\n");
        Directory.CreateDirectory(Path.GetDirectoryName(RecordFile)!);
        File.WriteAllBytes(RecordFile, earlier);
        UndoForThisProcess list = List();
        UnitWordRenamePlan plan = UnitWordRenamer.Plan("Unit", "Module", UnitWordRenamer.Facts(course));

        UnitWordRenameProblem refused;
        // The holder lets others write and replace the file but not read it: were the read's refusal ignored,
        // the write that follows would go through, and this test would see the record written over.
        using (new FileStream(RecordFile, FileMode.Open, FileAccess.Read, FileShare.Write | FileShare.Delete))
        using (HeldFiles.PausingWith(_ => { }))
            refused = Assert.Throws<UnitWordRenameProblem>(() => UnitWordRenamer.Rename(plan, course, CoursesFolder, list, list.Door()));

        Assert.Equal(UnitWordRenameWording.ProblemRecordNotWritten, refused.Message);
        Assert.False(refused.ChangedTheCourse);
        Assert.Equal(earlier, File.ReadAllBytes(RecordFile));
        Assert.True(File.Exists(OldDayOne));
        Assert.Contains("the word for a unit was not renamed: ", File.ReadAllText(TrailPath));
    }

    /// <summary>
    /// A folder of pages that takes no new file: the accepted sentence (ruling
    /// 211.25E), the step's own report in the activity record, and nothing changed.
    /// </summary>
    [Fact]
    public void AFolderThatCannotBeWrittenSaysTheAcceptedSentenceAndIsRecorded()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        var folder = new DirectoryInfo(ClassFolder);
        var deny = new System.Security.AccessControl.FileSystemAccessRule(System.Security.Principal.WindowsIdentity.GetCurrent().User!,
            System.Security.AccessControl.FileSystemRights.CreateFiles, System.Security.AccessControl.AccessControlType.Deny);
        var rules = folder.GetAccessControl();
        rules.AddAccessRule(deny);
        folder.SetAccessControl(rules);
        UnitWordRenameProblem refused;
        try { refused = Assert.Throws<UnitWordRenameProblem>(() => Rename(course, list)); }
        finally
        {
            rules.RemoveAccessRule(deny);
            folder.SetAccessControl(rules);
        }

        Assert.Equal(UnitWordRenameWording.ProblemRecordNotWritten, refused.Message);
        Assert.False(refused.ChangedTheCourse);
        Assert.Equal(DayOne, File.ReadAllText(OldDayOne));
        Assert.Equal(ConfigBefore, File.ReadAllText(ConfigFile));
        Assert.Equal(0, RenamedLines());
        Assert.Contains("the word for a unit was not renamed: ", File.ReadAllText(TrailPath));
    }

    // ---- A full disk and a page in use have a message of their own (#1182, rulings 224.3 and 224.G5) ----

    private static JsonNode Problems => ContractLoader.LoadJson("shared-rules.json")["specialNames"]!["renameUnitWord"]!["problems"]!;

    private static IOException Win32(int code) => new("what Windows says", unchecked((int)0x80070000) | code);

    /// <summary>Refuses a rename because the backup made first stopped for <paramref name="error"/>.</summary>
    private UnitWordRenameProblem StoppedAtTheBackup(Exception error, Course course, UndoForThisProcess list, IProgramUsingAFile programs)
    {
        var hooks = new Plantoir.Core.SharedMedia.SharedMediaStore.Hooks { Reached = _ => throw error };
        CourseArchiver.StoreForTesting.Value = courses => new Plantoir.Core.SharedMedia.SharedMediaStore(courses, hooks: hooks);
        try { return Assert.Throws<UnitWordRenameProblem>(() => RenameAsked(course, list, new UndoSeams(), programs)); }
        finally { CourseArchiver.StoreForTesting.Value = null; }
    }

    /// <summary>Refuses a rename where <paramref name="stoppedAt"/> says, by a full disk (112) or for want of permission.</summary>
    private UnitWordRenameProblem StoppedAt(string stoppedAt, bool diskIsFull, Course course, UndoForThisProcess list)
    {
        switch (stoppedAt)
        {
            case "theBackup":
                return StoppedAtTheBackup(Win32(diskIsFull ? 112 : 5), course, list, new Says(null));
            case "theUndoList":
                var noList = new UndoSeams { OnceTheContentIsKept = () => throw Win32(diskIsFull ? 112 : 5) };
                return Assert.Throws<UnitWordRenameProblem>(() => RenameThrough(course, list, DoorWith(list, noList, Environment.ProcessId)));
            case "aPage" when diskIsFull:
                var noRoom = new UndoSeams { RenameAnswers = (from, _) => string.Equals(from, OldDayTwo, StringComparison.OrdinalIgnoreCase) ? 112 : null };
                return Assert.Throws<UnitWordRenameProblem>(() => RenameThrough(course, list, DoorWith(list, noRoom, Environment.ProcessId)));
            case "aPage":
                var folder = new DirectoryInfo(ClassFolder);
                var deny = new System.Security.AccessControl.FileSystemAccessRule(System.Security.Principal.WindowsIdentity.GetCurrent().User!,
                    System.Security.AccessControl.FileSystemRights.CreateFiles, System.Security.AccessControl.AccessControlType.Deny);
                var rules = folder.GetAccessControl();
                rules.AddAccessRule(deny);
                folder.SetAccessControl(rules);
                try { return Assert.Throws<UnitWordRenameProblem>(() => Rename(course, list)); }
                finally
                {
                    rules.RemoveAccessRule(deny);
                    folder.SetAccessControl(rules);
                }
            case "theRecord":
                // No seam fills the disk at this one write: the answer is asked
                // for here, and that the write asks it is read from the source.
                string renamer = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Core", "Models", "UnitWordRenamer.cs"));
                int write = renamer.IndexOf("try { RecordRenameStarting(plan.From", StringComparison.Ordinal);
                string whenItFails = renamer[write..renamer.IndexOf("var step = new UndoActionStep(", write, StringComparison.Ordinal)];
                Assert.Contains("PutTheRecordBack(facts.DirectoryPath, earlierRecord);", whenItFails);
                Assert.Contains("throw CouldNotWrite(course.Code, error);", whenItFails);
                return UnitWordRenamer.CouldNotWrite(course.Code, Win32(diskIsFull ? 112 : 5));
            default:
                throw new InvalidOperationException("the contract stops a rename at a place this test does not know: " + stoppedAt);
        }
    }

    private void AssertNothingChanged()
    {
        Assert.Equal(DayOne, File.ReadAllText(OldDayOne));
        Assert.Equal(DayTwo, File.ReadAllText(OldDayTwo));
        Assert.Equal(LoopsBefore, File.ReadAllText(Loops));
        Assert.Equal(ConfigBefore, File.ReadAllText(ConfigFile));
        Assert.False(File.Exists(RecordFile));
        Assert.Equal(0, RenamedLines());
    }

    public static TheoryData<string, bool, string> FullDiskCases()
    {
        var cases = new TheoryData<string, bool, string>();
        foreach (JsonNode? one in Problems["aFullDisk"]!["cases"]!.AsArray())
        {
            if ((string?)one!["onlyOn"] is null or "windows") cases.Add((string)one["stoppedAt"]!, (bool)one["diskIsFull"]!, (string)one["says"]!);
        }
        return cases;
    }

    /// <summary>
    /// Wherever the disk fills, the message says so, with its two buttons in
    /// order, and nothing is changed; a backup stopped by anything else says
    /// the backup's own message (ruling 225.2), and any other cause keeps its
    /// line. MUST FAIL before #1182 (the record's sentence, or the backup's).
    /// </summary>
    [Theory]
    [MemberData(nameof(FullDiskCases))]
    public void AFullDiskIsSaidWhereverItFilled(string stoppedAt, bool diskIsFull, string says)
    {
        Course course = MakeCourse();

        UnitWordRenameProblem refused = StoppedAt(stoppedAt, diskIsFull, course, List());

        if (says == "aFullDisk")
        {
            JsonNode words = Problems["aFullDisk"]!;
            FactsQuestion message = Assert.IsType<FactsQuestion>(refused.OwnMessage);
            Assert.Equal((string)words["title"]!["windows"]!, message.Title);
            Assert.Equal((string)words["sentence"]!, message.Message);
            Assert.Empty(message.Rows);
            Assert.Equal((string)words["buttons"]!["windows"]![0]!, message.Action);
            Assert.Equal((string)words["buttons"]!["windows"]![1]!, message.Cancel);
        }
        else if (says == "stoppedByTheBackup")
        {
            FactsQuestion message = Assert.IsType<FactsQuestion>(refused.OwnMessage);
            Assert.Equal(BackupTitle, message.Title);
            Assert.Equal((string)BackupWording["anyOther"]!, message.Message);
            Assert.Empty(message.Rows);
            Assert.Equal((string)BackupWording["tryAgainButton"]!, message.Action);
            Assert.Equal((string)BackupWording["cancelButton"]!, message.Cancel);
        }
        else
        {
            Assert.Null(refused.OwnMessage);
            Assert.Equal((string)Problems[says]!, refused.Message);
        }
        Assert.False(refused.ChangedTheCourse);
        AssertNothingChanged();
        // The backup writes a line of its own, and no second one follows it.
        if (stoppedAt == "theBackup") Assert.DoesNotContain("the word for a unit was not renamed: ", File.ReadAllText(TrailPath));
        else Assert.Contains("the word for a unit was not renamed: ", File.ReadAllText(TrailPath));
    }

    private static JsonNode StoppedByTheBackup => ContractLoader.LoadJson("course-management.json")["backups"]!["stoppedByTheBackup"]!;
    private static JsonNode BackupWording => StoppedByTheBackup["wording"]!;
    private static string BackupTitle => ((string)BackupWording["title"]!).Replace("{CODE}", "ICS3U", StringComparison.Ordinal)
        .Replace("{NOT_DONE}", (string)BackupWording["notDone"]!["nothingRenamed"]!, StringComparison.Ordinal);

    /// <summary>
    /// Every case of the backup's own message, met by this rename: a file that
    /// is no page is named with its program, and a hidden one never is. MUST
    /// FAIL before ruling 225.2 (the red line in the Rename dialog).
    /// </summary>
    [Fact]
    public void AHeldFileThatIsNoPageSaysTheBackupsOwnMessage()
    {
        Course course = MakeCourse();
        foreach (JsonNode? one in StoppedByTheBackup["cases"]!.AsArray())
        {
            string file = Path.Combine(CourseFolder, ((string)one!["file"]!).Replace('/', Path.DirectorySeparatorChar));
            WriteText(file, "held");

            UnitWordRenameProblem refused = StoppedAtTheBackup(new FileHeldOpenException(file, Win32(32)), course, List(), new Says((string?)one["program"]));

            FactsQuestion message = Assert.IsType<FactsQuestion>(refused.OwnMessage);
            Assert.Equal(BackupTitle, message.Title);
            Assert.Equal((string)BackupWording[(string)one["sentence"]!]!, message.Message);
            if (one["row"] is { } row) Assert.Equal(new FactsQuestionRow((string)row["label"]!, (string)row["value"]!), Assert.Single(message.Rows));
            else Assert.Empty(message.Rows);
            AssertNothingChanged();
        }
    }

    private sealed class Says(string? program) : IProgramUsingAFile
    {
        public FileHolders WhoHolds(string fullPath) =>
            program is null ? FileHolders.NoneOrCannotTell : new FileHolders(FileHoldersKind.OneName, program);
    }

    /// <summary>Every case of <c>aPageInUse</c>: the page without <c>.md</c>, the front page as "index" (ruling 225.12), the one program as a row, and nothing for a file that is no page.</summary>
    [Fact]
    public void AHeldPageIsNamedAsObsidianShowsItWithItsProgram()
    {
        foreach (JsonNode? one in Problems["aPageInUse"]!["cases"]!.AsArray())
        {
            string file = Path.Combine(_root, ((string)one!["file"]!).Replace('/', Path.DirectorySeparatorChar));
            var plan = new UnitWordRenamePlan("ICS3U", "Unit", "Module", [], new Dictionary<string, string>(), 0, [], []);
            FactsQuestion? message = UnitWordRenamer.PageInUse(plan, _root, file, new Says((string?)one["program"]))?.OwnMessage;
            Assert.Equal((string?)one["title"], message?.Title);
            if (message is null) continue;
            Assert.Equal(Plantoir.Core.Assist.BackupStopped.CloseThatFile, message.Message);
            Assert.Equal((string)Problems["aPageInUse"]!["buttons"]![0]!, message.Action);
            Assert.Equal((string)Problems["aPageInUse"]!["buttons"]![1]!, message.Cancel);
            if (one["row"] is { } row) Assert.Equal(new FactsQuestionRow((string)row["label"]!, (string)row["value"]!), Assert.Single(message.Rows));
            else Assert.Empty(message.Rows);
        }
    }

    private UnitWordRenameOutcome RenameAsked(Course course, UndoForThisProcess list, UndoSeams seams, IProgramUsingAFile programs)
    {
        UnitWordRenamePlan plan = UnitWordRenamer.Plan("Unit", "Module", UnitWordRenamer.Facts(course));
        return UnitWordRenamer.Rename(plan, course, CoursesFolder, list, DoorWith(list, seams, Environment.ProcessId), programs);
    }

    /// <summary>
    /// A class page held as it is renamed: asked again for a moment, then
    /// named by the name it still has; let go in that moment, the rename is
    /// made. MUST FAIL before #1182 (the line with <c>.md</c> in it).
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APageHeldAsItIsRenamedIsAskedAgainThenNamed(bool isLetGo)
    {
        Course course = MakeCourse();
        bool held = true;
        int pauses = 0;
        var seams = new UndoSeams { RenameAnswers = (from, _) => held && string.Equals(from, OldDayTwo, StringComparison.OrdinalIgnoreCase) ? 32 : null };
        using IDisposable pausing = HeldFiles.PausingWith(_ => { pauses++; if (isLetGo) held = false; });

        if (isLetGo)
        {
            Assert.Equal(2, RenameAsked(course, List(), seams, new Says("Microsoft OneDrive")).PagesRenamed);
            Assert.Equal(1, pauses);
            return;
        }
        UnitWordRenameProblem refused = Assert.Throws<UnitWordRenameProblem>(() => RenameAsked(course, List(), seams, new Says("Microsoft OneDrive")));

        FactsQuestion message = Assert.IsType<FactsQuestion>(refused.OwnMessage);
        Assert.Equal("Nothing was renamed, because “Unit 1, Day 2” is in use.", message.Title);
        Assert.Equal(new FactsQuestionRow("In use by", "Microsoft OneDrive"), Assert.Single(message.Rows));
        Assert.True(pauses > 1, "the page was not asked for again");
        AssertNothingChanged();
    }

    /// <summary>A page held whole is met first as the pages are read, and any other page at the backup, the front page by the name File Explorer shows: the same message for all.</summary>
    [Theory]
    [InlineData("section1/All Classes/Unit 1, Day 1.md", "Nothing was renamed, because “Unit 1, Day 1” is in use.")]
    [InlineData("Concepts/Loops.md", "Nothing was renamed, because “Loops” is in use.")]
    [InlineData("section1/index.md", "Nothing was renamed, because “index” is in use.")]
    public void APageHeldBeforeAnythingIsWrittenIsNamed(string page, string title)
    {
        Course course = MakeCourse();
        WriteText(Path.Combine(CourseFolder, "section1", "index.md"), "---\ntitle: Section 1\n---\n![[Unit 1, Day 2]]\n");
        UnitWordRenamePlan plan = UnitWordRenamer.Plan("Unit", "Module", UnitWordRenamer.Facts(course));
        UndoForThisProcess list = List();
        UnitWordRenameProblem refused;
        using (new FileStream(Path.Combine(CourseFolder, page.Replace('/', Path.DirectorySeparatorChar)), FileMode.Open, FileAccess.Read, FileShare.None))
        using (HeldFiles.PausingWith(_ => { }))
            refused = Assert.Throws<UnitWordRenameProblem>(() => UnitWordRenamer.Rename(plan, course, CoursesFolder, list, list.Door(), new Says(null)));

        Assert.Equal(title, refused.OwnMessage?.Title);
        AssertNothingChanged();
    }

    /// <summary>A drive that is gone is neither a full disk nor a page in use.</summary>
    [Fact]
    public void ADriveThatIsGoneIsNeitherAFullDiskNorAPageInUse()
    {
        Course course = MakeCourse();
        var seams = new UndoSeams { RenameAnswers = (from, _) => string.Equals(from, OldDayTwo, StringComparison.OrdinalIgnoreCase) ? 21 : null };
        using IDisposable pausing = HeldFiles.PausingWith(_ => { });

        Assert.Null(Assert.Throws<UnitWordRenameProblem>(() => RenameAsked(course, List(), seams, new Says(null))).OwnMessage);
        AssertNothingChanged();
    }

    /// <summary>
    /// 6. Undo puts every page, link and the word back; Redo makes them again.
    /// MUST FAIL before Win-17 (nothing to undo).
    /// </summary>
    [Fact]
    public void UndoPutsEveryPageLinkAndTheWordBack()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        Rename(course, list);

        UndoOutcome undone = list.Door().Undo();

        Assert.True(undone.Kind == UndoOutcomeKind.Undone, "undo: " + undone.Kind);
        Assert.Equal(new[] { "Unit 1, Day 1.md", "Unit 1, Day 2.md" }, NamesIn(ClassFolder));
        Assert.Equal(DayOne, File.ReadAllText(OldDayOne));
        Assert.Equal(DayTwo, File.ReadAllText(OldDayTwo));
        Assert.Equal(LoopsBefore, File.ReadAllText(Loops));
        Assert.Equal(ConfigBefore, File.ReadAllText(ConfigFile));

        UndoOutcome redone = list.Door().Redo();

        Assert.True(redone.Kind == UndoOutcomeKind.Redone, "redo: " + redone.Kind);
        Assert.Equal(new[] { "Module 1, Day 1.md", "Module 1, Day 2.md" }, NamesIn(ClassFolder));
        Assert.Equal("---\ntitle: Loops\n---\nFirst met in [[Module 1, Day 2]].\n", File.ReadAllText(Loops));
    }

    /// <summary>
    /// 7. An accented word lands, undoes and redoes with exactly the bytes
    /// typed, in either spelling. MUST FAIL before Win-17 (nothing to undo).
    /// </summary>
    [Theory]
    [InlineData("Unité")]
    [InlineData("Unité")]
    public void AnAccentedWordIsNamedAsGiven(string word)
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();

        Rename(course, list, word);

        Assert.Equal(new[] { word + " 1, Day 1.md", word + " 1, Day 2.md" }, NamesIn(ClassFolder));
        Assert.True(list.Door().Undo().Kind == UndoOutcomeKind.Undone, "the accented rename did not undo");
        Assert.Equal(new[] { "Unit 1, Day 1.md", "Unit 1, Day 2.md" }, NamesIn(ClassFolder));
        Assert.True(list.Door().Redo().Kind == UndoOutcomeKind.Redone, "the accented rename did not redo");
        Assert.Equal(new[] { word + " 1, Day 1.md", word + " 1, Day 2.md" }, NamesIn(ClassFolder));
    }

    /// <summary>
    /// 8. A capitalisation-only rename names the move's <c>to</c>, and the
    /// edit there, with the new word's own spelling, and the disk lists it so.
    /// MUST FAIL before Win-17 (no step).
    /// </summary>
    [Fact]
    public void ACapitalisationOnlyRenameIsNamedWithTheNewSpelling()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();

        Rename(course, list, "unit");

        List<string> ops = NewestStepOps();
        Assert.Equal("move courses/ICS3U/section1/All Classes/Unit 1, Day 1.md -> courses/ICS3U/section1/All Classes/unit 1, Day 1.md", ops[0]);
        bool editAtTheNewSpelling = ops.Contains("editLine courses/ICS3U/section1/All Classes/unit 1, Day 1.md")
            || ops.Contains("writeFile courses/ICS3U/section1/All Classes/unit 1, Day 1.md");
        Assert.True(editAtTheNewSpelling, "the edit is not named with the new spelling: " + string.Join(", ", ops));
        Assert.Equal(new[] { "unit 1, Day 1.md", "unit 1, Day 2.md" }, NamesIn(ClassFolder));
        Assert.Equal("---\ntitle: unit 1, Day 1\npublish: true\n---\n## Agenda\n", File.ReadAllText(Path.Combine(ClassFolder, "unit 1, Day 1.md")));
    }

    // ---- The record and the trail line after a kill and a step left part way (review of Win-17) ----

    /// <summary>A door over the test's list with a test's seams, as the process <paramref name="pid"/> (one that is gone, so recovery settles what it left).</summary>
    private static UndoDoor DoorWith(UndoForThisProcess list, UndoSeams seams, long pid) =>
        new(list.Journal, list.Maintainers, seams,
            new JsonObject { ["host"] = Environment.MachineName, ["pid"] = pid, ["name"] = "plantoir-mcp", ["started"] = "1.000000" },
            trail: list.Trail);

    private UnitWordRenameOutcome RenameThrough(Course course, UndoForThisProcess list, UndoDoor door)
    {
        UnitWordRenamePlan plan = UnitWordRenamer.Plan("Unit", "Module", UnitWordRenamer.Facts(course));
        return UnitWordRenamer.Rename(plan, course, CoursesFolder, list, door);
    }

    /// <summary>The event's name as <c>shared-rules.json</c> → <c>activityTrail.mustRecord</c> gives it.</summary>
    private static string WordForAUnitRenamedEvent()
    {
        foreach (JsonNode? entry in ContractLoader.LoadJson("shared-rules.json")["activityTrail"]!["mustRecord"]!.AsArray())
        {
            string name = (string)entry!["event"]!;
            if (name == "word for a unit renamed") return name;
        }
        throw new InvalidOperationException("the contract has no \"word for a unit renamed\" event");
    }

    /// <summary>
    /// 9. The mac's 4b, at the new file move: a run killed as the second
    /// class page's move is about to swap in (the first moved already) keeps
    /// its record, as a process that died there would; recovery then leaves
    /// the pages, the links and the word whole or absent, with no staged file
    /// left beside them. MUST FAIL with the record put back (removed) after a
    /// test's stop.
    /// </summary>
    [Fact]
    public void ARunKilledAtTheNewFileMoveKeepsTheRecordAndRecoveryLeavesItWholeOrAbsent()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        var kill = new UndoSeams { StopsHere = (point, index) => point == "beforeSwap" && index == 1 };

        Assert.ThrowsAny<InvalidOperationException>(() => RenameThrough(course, list, DoorWith(list, kill, 4_000_002)));
        Assert.True(File.Exists(RecordFile), "a killed run's record was not kept");

        UndoRecoveryRun run = List().Door().Recover();

        Assert.Null(run.NotRun);
        List<string> names = NamesIn(ClassFolder);
        string config = File.ReadAllText(ConfigFile);
        if (names.Contains("Unit 1, Day 1.md"))
        {
            Assert.Equal(new[] { "Unit 1, Day 1.md", "Unit 1, Day 2.md" }, names);
            Assert.Equal(DayOne, File.ReadAllText(OldDayOne));
            Assert.Equal(DayTwo, File.ReadAllText(OldDayTwo));
            Assert.Equal(LoopsBefore, File.ReadAllText(Loops));
            Assert.Equal(ConfigBefore, config);
        }
        else
        {
            Assert.Equal(new[] { "Module 1, Day 1.md", "Module 1, Day 2.md" }, names);
            Assert.Equal("---\ntitle: Module 1, Day 2\npublish: true\n---\nSee [[Module 1, Day 1]].\n", File.ReadAllText(Path.Combine(ClassFolder, "Module 1, Day 2.md")));
            Assert.Equal("---\ntitle: Loops\n---\nFirst met in [[Module 1, Day 2]].\n", File.ReadAllText(Loops));
            Assert.Contains("\"Module\"", config, StringComparison.Ordinal);
        }
        Assert.Equal(new[] { "Loops.md" }, NamesIn(Path.GetDirectoryName(Loops)!));
        Assert.True(File.Exists(RecordFile), "recovery took the killed run's record");
    }

    /// <summary>
    /// 10. A step left part way (the linking page changed as it is swapped in,
    /// and putting the pages back fails): the record is kept, and after the
    /// step the trail holds ONE line, the ruled words (U4d-Q, round 8) under
    /// the contract's event, "may have stopped part way" with the backup and
    /// the door's sentence, never a count of class pages. MUST FAIL with the
    /// record removed, or with the old "0 of N class pages had moved" line.
    /// </summary>
    [Fact]
    public void AStepLeftPartWayKeepsTheRecordAndSaysItMayHaveStoppedPartWay()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        var partWay = new UndoSeams
        {
            BeforeEachSwap = (_, fullPath) =>
            {
                if (fullPath.EndsWith("Loops.md", StringComparison.Ordinal))
                    WriteText(fullPath, "---\ntitle: Loops\n---\nFirst met in [[Unit 1, Day 2]], changed by hand.\n");
            },
            PutBackFailsAt = _ => true,
        };

        UnitWordRenameProblem problem = Assert.Throws<UnitWordRenameProblem>(
            () => RenameThrough(course, list, DoorWith(list, partWay, Environment.ProcessId)));

        Assert.True(problem.ChangedTheCourse, "the step was not left part way: " + problem.Message);
        Assert.True(File.Exists(RecordFile), "the record was not kept after a step left part way");
        // The line is noted under the contract's event (the trail writes no event name in the line itself).
        Assert.Equal(WordForAUnitRenamedEvent(), ActivityTrail.KeyFor(ActivityTrail.Event.WordForAUnitRenamed));
        var lines = new List<string>();
        foreach (string line in File.ReadAllLines(TrailPath))
        {
            if (line.Contains("the word for a unit", StringComparison.Ordinal)) lines.Add(line);
        }
        string only = Assert.Single(lines);
        string opening = "ICS3U · started renaming the word for a unit in ICS3U from Unit to Module and may have stopped part way (backup ";
        Assert.Contains(opening, only, StringComparison.Ordinal);
        Assert.EndsWith(") — " + problem.Message, only, StringComparison.Ordinal);
        Assert.DoesNotContain("class pages had moved", only, StringComparison.Ordinal);
    }

    /// <summary>
    /// 11. The part-way line itself, letter for letter as ruled (U4d-Q, round
    /// 8; the mac's <c>testTheStoppedLineSaysItMayHaveStoppedPartWay</c>).
    /// MUST FAIL with any count of class pages in it.
    /// </summary>
    [Fact]
    public void TheStoppedLineSaysItMayHaveStoppedPartWay()
    {
        string line = UnitWordRenamer.StoppedTrailLine("ICS3U", "Unit", "Module", "ICS3U 2026-12-12 10.30.zip", "The disk is full.");

        Assert.Equal("started renaming the word for a unit in ICS3U from Unit to Module and may have stopped part way"
                     + " (backup ICS3U 2026-12-12 10.30.zip) — The disk is full.", line);
    }
}
