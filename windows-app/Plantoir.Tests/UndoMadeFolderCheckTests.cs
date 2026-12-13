using System.Security.Cryptography;
using System.Text;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #899 Win-14 (the Windows copy of the mac's U4c-8,
/// <c>UndoMadeFolderCheckTests.swift</c>): one check answers, for the step
/// Undo would take next, whether taking out a folder it made would remove
/// content made since (Win-13's <see cref="UndoAsMade.IsAsMade"/> false).
/// Russell's ruling of 2026-12-11: "Refusals should be a last resort. In this
/// case we know the undo would remove content. So it should be greyed out:
/// unable to even be invoked." The Edit menu (W11b, held) reads it; nothing
/// here is offered. Its answer is exactly the plan's for Undo: every fixture
/// ends by taking the Undo and checking the two agree.
///
/// <para>Every step is made LIVE, in folders under the temporary folder only.</para>
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoMadeFolderCheckTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-made-check-");
    private readonly List<UndoTrailLine> _trail = [];
    private string? _deniedFolder;

    private const string Code = "ICS3U";
    private const string PlacePath = "courses/ICS3U";
    private const string AddedFolderPath = "courses/ICS3U/Unit 2";
    private const string Appearance = ".obsidian/appearance.json";

    /// <summary>The course a setup would build: pages and the default <c>.obsidian</c> files (Win-13's fixture).</summary>
    private static readonly Dictionary<string, byte[]> CourseFiles = new(StringComparer.Ordinal)
    {
        ["course_config.json"] = Encoding.UTF8.GetBytes("{\"course_code\": \"ICS3U\"}\n"),
        ["section1/index.md"] = Encoding.UTF8.GetBytes("# Section 1\n"),
        ["Concepts/Loops.md"] = Encoding.UTF8.GetBytes("Loops repeat.\n"),
        [".obsidian/app.json"] = Encoding.UTF8.GetBytes("{\n  \"livePreview\": false\n}\n"),
        [Appearance] = Encoding.UTF8.GetBytes("{\n  \"cssTheme\": \"Minimal\"\n}\n"),
        [".obsidian/core-plugins.json"] = Encoding.UTF8.GetBytes("{\n  \"file-explorer\": true,\n  \"properties\": false\n}\n"),
        [".obsidian/workspace.json"] = Encoding.UTF8.GetBytes("{\"main\": {}}\n"),
        [".obsidian/hotkeys.json"] = Encoding.UTF8.GetBytes("{}\n"),
    };

    /// <summary>What a bare first open in Obsidian wrote, as measured (Win-13's test 1).</summary>
    private static readonly Dictionary<string, byte[]> FirstOpen = new(StringComparer.Ordinal)
    {
        [".obsidian/workspace.json"] = Encoding.UTF8.GetBytes("{\n  \"main\": {\"id\": \"a1\", \"type\": \"split\"},\n  \"active\": \"a1\"\n}"),
        [".obsidian/core-plugins.json"] = Encoding.UTF8.GetBytes("{\n  \"file-explorer\": true,\n  \"properties\": false,\n  \"footnotes\": false,\n  \"bases\": true\n}"),
        [Appearance] = Encoding.UTF8.GetBytes("{\n  \"cssTheme\": \"Minimal\",\n  \"showRibbon\": true\n}"),
    };

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string Place => UndoTreeReading.Under(Folder, PlacePath);
    private string Staged => Path.Combine(Folder, "courses", "." + Code + ".setup-staging");
    private string ListFolder => Path.Combine(_root, "state", Code);

    // ---- Initializer ---------------------------------------------------------------

    public UndoMadeFolderCheckTests()
    {
        Directory.CreateDirectory(Path.Combine(Folder, "courses"));
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        if (_deniedFolder is { } denied) ListDenyBitesFactAttribute.Allow(denied);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private UndoForThisProcess List() => new(ListFolder, UndoMode.Live, _trail.Add);

    private static void Write(Dictionary<string, byte[]> files, string folder)
    {
        foreach ((string path, byte[] bytes) in files)
        {
            string full = UndoTreeReading.Under(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllBytes(full, bytes);
        }
    }

    private void WriteInTheCourse(string path, string text) =>
        Write(new Dictionary<string, byte[]> { [path] = Encoding.UTF8.GetBytes(text) }, Place);

    /// <summary>The course taken in from its staged folder as one step.</summary>
    private UndoForThisProcess TakeInTheCourse()
    {
        Write(CourseFiles, Staged);
        UndoForThisProcess list = List();
        var step = new UndoActionStep(new UndoStepMaker("sheet", "newCourse"), Folder, Code, null, holds: "course", undo: list);
        step.TakeInTree(Staged, Place);
        step.Make();
        return list;
    }

    /// <summary>A course already there, then an Add folder step making <c>Unit 2</c> inside it.</summary>
    private UndoForThisProcess AddAFolder()
    {
        Write(new Dictionary<string, byte[]> { ["course_config.json"] = Encoding.UTF8.GetBytes("{}\n") }, Place);
        UndoForThisProcess list = List();
        var step = new UndoActionStep(new UndoStepMaker("sheet", "addFolder"), Folder, Code, null, holds: "course", undo: list);
        step.MakeTree(UndoTreeReading.Under(Folder, AddedFolderPath), [],
                      new Dictionary<string, byte[]>(StringComparer.Ordinal) { ["index.md"] = Encoding.UTF8.GetBytes("# Unit 2\n") });
        step.Make();
        return list;
    }

    private static UndoMadeFolderCheck.Answer? AnswerAt(UndoForThisProcess list, string path)
    {
        IReadOnlyList<UndoMadeFolderCheck.OpAnswer> found = UndoMadeFolderCheck.Answers(list.Journal);
        Assert.True(found.Count == 1, "one createTree, answers: " + found.Count);
        Assert.Equal(path, found[0].Path);
        return found[0].Answer;
    }

    /// <summary>
    /// The agreement with the plan, read off the Undo itself: nothing made
    /// since exactly where the Undo takes the folder out; content made since
    /// where it does not (refused as changed since for a folder or file still
    /// there; for a folder gone, nothing there to take); cannot tell now where
    /// it refuses as cannot tell now. Taken last in each test (it acts).
    /// </summary>
    private void AssertTheUndoAgrees(UndoForThisProcess list, UndoMadeFolderCheck.Answer checkedAnswer, string path = PlacePath)
    {
        string full = UndoTreeReading.Under(Folder, path);
        bool somethingThere = Directory.Exists(full) || File.Exists(full);
        UndoOutcome result = list.Door().Undo();
        switch (checkedAnswer)
        {
            case UndoMadeFolderCheck.Answer.NothingMadeSince:
                Assert.True(result.Kind == UndoOutcomeKind.Undone, "nothing made since; the Undo: " + result.Kind + " " + result.Refusal?.Kind);
                Assert.False(Directory.Exists(full), "nothing made since; the Undo left the folder");
                break;
            case UndoMadeFolderCheck.Answer.ContentMadeSince:
                Assert.False(result.Refusal?.Kind == UndoRefusalKind.CannotTellNow, "content made since; the plan cannot tell");
                if (somethingThere)
                {
                    Assert.True(result.Kind == UndoOutcomeKind.Refused && result.Refusal!.Kind == UndoRefusalKind.ChangedSince,
                                "content made since and something there; the Undo: " + result.Kind + " " + result.Refusal?.Kind);
                    Assert.True(Directory.Exists(full) || File.Exists(full), "content made since; the Undo took it out");
                }
                break;
            case UndoMadeFolderCheck.Answer.CannotTellNow:
                Assert.True(result.Kind == UndoOutcomeKind.Refused && result.Refusal!.Kind == UndoRefusalKind.CannotTellNow,
                            "cannot tell now; the Undo: " + result.Kind + " " + result.Refusal?.Kind);
                break;
        }
    }

    /// <summary>Every file under <paramref name="folder"/> with the hash of its bytes, and every folder.</summary>
    private static SortedDictionary<string, string> Snapshot(string folder)
    {
        var found = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string entry in Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(folder, entry);
            found[relative] = Directory.Exists(entry) ? "folder" : Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(entry)));
        }
        return found;
    }

    // ---- A course just made ------------------------------------------------------------

    /// <summary>1. A course just landed: nothing made since.</summary>
    [Fact]
    public void ACourseJustLandedHasNothingMadeSince()
    {
        UndoForThisProcess list = TakeInTheCourse();

        Assert.Equal(UndoMadeFolderCheck.Answer.NothingMadeSince, AnswerAt(list, PlacePath));
        AssertTheUndoAgrees(list, UndoMadeFolderCheck.Answer.NothingMadeSince);
    }

    /// <summary>2. A page added inside: content made since.</summary>
    [Fact]
    public void APageAddedIsContentMadeSince()
    {
        UndoForThisProcess list = TakeInTheCourse();
        WriteInTheCourse("section1/lesson.md", "# A lesson written since\n");

        Assert.Equal(UndoMadeFolderCheck.Answer.ContentMadeSince, AnswerAt(list, PlacePath));
        AssertTheUndoAgrees(list, UndoMadeFolderCheck.Answer.ContentMadeSince);
    }

    /// <summary>2. A page changed, the same number of files: content made since.</summary>
    [Fact]
    public void APageChangedIsContentMadeSince()
    {
        UndoForThisProcess list = TakeInTheCourse();
        WriteInTheCourse("Concepts/Loops.md", "Loops repeat, and here is why.\n");

        Assert.Equal(UndoMadeFolderCheck.Answer.ContentMadeSince, AnswerAt(list, PlacePath));
        AssertTheUndoAgrees(list, UndoMadeFolderCheck.Answer.ContentMadeSince);
    }

    /// <summary>3. The built site made inside the course: nothing made since (a course's own folder leaves it out).</summary>
    [Fact]
    public void ABuiltSiteInsideIsNothingMadeSince()
    {
        UndoForThisProcess list = TakeInTheCourse();
        WriteInTheCourse(".merged_output/index.html", "<html></html>\n");

        Assert.Equal(UndoMadeFolderCheck.Answer.NothingMadeSince, AnswerAt(list, PlacePath));
        AssertTheUndoAgrees(list, UndoMadeFolderCheck.Answer.NothingMadeSince);
    }

    // ---- Russell's answers (a) and (b) -------------------------------------------------

    /// <summary>4. Answer (a): Obsidian's measured first open is nothing made since.</summary>
    [Fact]
    public void ObsidiansFirstOpenIsNothingMadeSince()
    {
        UndoForThisProcess list = TakeInTheCourse();
        Write(FirstOpen, Place);

        Assert.Equal(UndoMadeFolderCheck.Answer.NothingMadeSince, AnswerAt(list, PlacePath));
        AssertTheUndoAgrees(list, UndoMadeFolderCheck.Answer.NothingMadeSince);
    }

    /// <summary>4. Answer (a): a theme chosen is content made since.</summary>
    [Fact]
    public void AThemeChosenIsContentMadeSince()
    {
        UndoForThisProcess list = TakeInTheCourse();
        Write(FirstOpen, Place);
        WriteInTheCourse(Appearance, "{\n  \"cssTheme\": \"Things\",\n  \"showRibbon\": true\n}");

        Assert.Equal(UndoMadeFolderCheck.Answer.ContentMadeSince, AnswerAt(list, PlacePath));
        AssertTheUndoAgrees(list, UndoMadeFolderCheck.Answer.ContentMadeSince);
    }

    /// <summary>5. Answer (b): a page removed with nothing added is content made since.</summary>
    [Fact]
    public void APageRemovedIsContentMadeSince()
    {
        UndoForThisProcess list = TakeInTheCourse();
        File.Delete(UndoTreeReading.Under(Place, "Concepts/Loops.md"));

        Assert.Equal(UndoMadeFolderCheck.Answer.ContentMadeSince, AnswerAt(list, PlacePath));
        AssertTheUndoAgrees(list, UndoMadeFolderCheck.Answer.ContentMadeSince);
    }

    /// <summary>5. The folder gone: content made since (never nothing made since; the plan takes nothing out).</summary>
    [Fact]
    public void TheFolderGoneIsContentMadeSince()
    {
        UndoForThisProcess list = TakeInTheCourse();
        Directory.Delete(Place, recursive: true);

        Assert.Equal(UndoMadeFolderCheck.Answer.ContentMadeSince, AnswerAt(list, PlacePath));
        AssertTheUndoAgrees(list, UndoMadeFolderCheck.Answer.ContentMadeSince);
    }

    /// <summary>5. A file where the folder was: content made since, and the plan refuses it as changed since.</summary>
    [Fact]
    public void AFileAtThePlaceIsContentMadeSince()
    {
        UndoForThisProcess list = TakeInTheCourse();
        Directory.Delete(Place, recursive: true);
        File.WriteAllText(Place, "a file\n");

        Assert.Equal(UndoMadeFolderCheck.Answer.ContentMadeSince, AnswerAt(list, PlacePath));
        AssertTheUndoAgrees(list, UndoMadeFolderCheck.Answer.ContentMadeSince);
    }

    // ---- Cannot tell now -----------------------------------------------------------------

    /// <summary>6. A folder inside that cannot be listed: cannot tell now.</summary>
    [ListDenyBitesFact]
    public void AnUnreadableFolderInsideIsCannotTellNow()
    {
        UndoForThisProcess list = TakeInTheCourse();
        string concepts = UndoTreeReading.Under(Place, "Concepts");
        _deniedFolder = concepts;
        ListDenyBitesFactAttribute.Deny(concepts);

        Assert.Equal(UndoMadeFolderCheck.Answer.CannotTellNow, AnswerAt(list, PlacePath));
        AssertTheUndoAgrees(list, UndoMadeFolderCheck.Answer.CannotTellNow);
    }

    /// <summary>A working folder that cannot be reached: cannot tell now.</summary>
    [Fact]
    public void AWorkingFolderThatCannotBeReachedIsCannotTellNow()
    {
        UndoForThisProcess list = TakeInTheCourse();

        IReadOnlyList<UndoMadeFolderCheck.OpAnswer> found = UndoMadeFolderCheck.Answers(list.Journal, _ => null);
        Assert.Single(found);
        Assert.Equal(new UndoMadeFolderCheck.OpAnswer(PlacePath, UndoMadeFolderCheck.Answer.CannotTellNow), found[0]);
    }

    // ---- Other steps ---------------------------------------------------------------------

    /// <summary>8. An Add folder step (a <c>createTree</c> inside a course): the same op, the same rule.</summary>
    [Fact]
    public void AnAddedFolderIsJudgedTheSameWay()
    {
        UndoForThisProcess list = AddAFolder();

        Assert.Equal(UndoMadeFolderCheck.Answer.NothingMadeSince, AnswerAt(list, AddedFolderPath));
        AssertTheUndoAgrees(list, UndoMadeFolderCheck.Answer.NothingMadeSince, AddedFolderPath);
    }

    /// <summary>8. An added folder with a page written in it since: content made since.</summary>
    [Fact]
    public void AnAddedFolderWithAPageWrittenIsContentMadeSince()
    {
        UndoForThisProcess list = AddAFolder();
        Write(new Dictionary<string, byte[]> { ["lesson.md"] = Encoding.UTF8.GetBytes("# Written since\n") },
              UndoTreeReading.Under(Folder, AddedFolderPath));

        Assert.Equal(UndoMadeFolderCheck.Answer.ContentMadeSince, AnswerAt(list, AddedFolderPath));
        AssertTheUndoAgrees(list, UndoMadeFolderCheck.Answer.ContentMadeSince, AddedFolderPath);
    }

    /// <summary>9. A step with no <c>createTree</c> (a Course Settings save): no answers.</summary>
    [Fact]
    public void AStepWithNoMadeFolderHasNoAnswers()
    {
        UndoForThisProcess list = TakeInTheCourse();
        var step = new UndoActionStep(new UndoStepMaker("sheet", "courseSettings"), Folder, Code, null, holds: "course", undo: list);
        step.Write(UndoTreeReading.Under(Place, "course_config.json"), "{\"course_code\": \"ICS3U\", \"title\": \"Computer Science\"}\n");
        step.Make();

        Assert.Empty(UndoMadeFolderCheck.Answers(list.Journal));
    }

    /// <summary>No step to undo at all: no answers.</summary>
    [Fact]
    public void NoStepToUndoHasNoAnswers()
    {
        UndoForThisProcess list = TakeInTheCourse();
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);

        Assert.Empty(UndoMadeFolderCheck.Answers(list.Journal));
    }

    // ---- It writes nothing ---------------------------------------------------------------

    /// <summary>10. The list's files and the course's files are byte for byte the same before and after two calls.</summary>
    [Fact]
    public void TheCheckWritesNothing()
    {
        UndoForThisProcess list = TakeInTheCourse();
        WriteInTheCourse("section1/lesson.md", "# A lesson written since\n");
        SortedDictionary<string, string> listBefore = Snapshot(ListFolder);
        SortedDictionary<string, string> courseBefore = Snapshot(Place);
        Assert.NotEmpty(listBefore);

        UndoMadeFolderCheck.Answers(list.Journal);
        UndoMadeFolderCheck.Answers(list.Journal);

        Assert.Equal(listBefore, Snapshot(ListFolder));
        Assert.Equal(courseBefore, Snapshot(Place));
    }

    /// <summary>
    /// The reader's file calls no writer and takes no lock, and nothing in the
    /// app or Core calls it yet (W11b, the Edit menu's greying, is held).
    /// </summary>
    [Fact]
    public void TheReaderWritesNothingAndNothingCallsIt()
    {
        string windowsApp = Path.Combine(ContractLoader.RepositoryRoot, "windows-app");
        string own = Path.Combine(windowsApp, "Plantoir.Core", "Undo", "UndoMadeFolderCheck.cs");
        string source = File.ReadAllText(own);
        string[] writers = ["WithLock", "File.Write", "File.Delete", "File.Move", "Directory.Delete", "Directory.Move",
                            "Directory.CreateDirectory", "FileMode.Create", "FileAccess.Write", "UndoJournalWriter", ".Prune(", "UndoSwap."];
        foreach (string writer in writers) Assert.False(source.Contains(writer, StringComparison.Ordinal), "the reader names " + writer);

        foreach (string project in new[] { "Plantoir", "Plantoir.Core" })
        {
            foreach (string file in Directory.EnumerateFiles(Path.Combine(windowsApp, project), "*.cs", SearchOption.AllDirectories))
            {
                if (string.Equals(Path.GetFullPath(file), Path.GetFullPath(own), StringComparison.OrdinalIgnoreCase)) continue;
                if (file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal)) continue;
                if (file.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal)) continue;
                Assert.False(File.ReadAllText(file).Contains("UndoMadeFolderCheck", StringComparison.Ordinal), "called from " + file);
            }
        }
    }

    // ---- The decision alone --------------------------------------------------------------

    /// <summary>The pure decision: unreadable is cannot tell now; none there or a file there is content made since; the made tree is nothing made since.</summary>
    [Fact]
    public void TheDecisionForEachKindOfReading()
    {
        var made = new UndoTreeListing([], []);
        var none = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        string folder = UndoTreeReading.Under(Folder, PlacePath);
        UndoListingRule rule = UndoListingRules.ForPlace(PlacePath);

        Assert.Equal(UndoMadeFolderCheck.Answer.CannotTellNow, UndoMadeFolderCheck.Decide(made, none, new UndoTreeReading.CannotRead(), folder, rule));
        Assert.Equal(UndoMadeFolderCheck.Answer.ContentMadeSince, UndoMadeFolderCheck.Decide(made, none, new UndoTreeReading.Absent(), folder, rule));
        Assert.Equal(UndoMadeFolderCheck.Answer.ContentMadeSince, UndoMadeFolderCheck.Decide(made, none, new UndoTreeReading.NotATree(), folder, rule));
        Assert.Equal(UndoMadeFolderCheck.Answer.NothingMadeSince, UndoMadeFolderCheck.Decide(made, none, new UndoTreeReading.Tree(made, none), folder, rule));
    }
}
