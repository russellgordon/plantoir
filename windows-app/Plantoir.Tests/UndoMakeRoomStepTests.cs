using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #899 W7b2-1: Make Room for Classes (<c>ApplyInsertClasses</c>, the step
/// <c>makeRoomForClasses</c>) is ONE step through the door, all or none, run
/// on the mac's recorded fixture (<c>undo-action-steps.json</c>) with the
/// mac's arguments (<c>make_room_for_classes</c>, unit 1, at day 2).
/// </summary>
public sealed class UndoMakeRoomStepTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string StepName = "makeRoomForClasses";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-make-room-");

    // ---- Computed properties ---------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string ListFolder => Path.Combine(_root, "state", "undo");
    private static JsonElement Recorded => WindowsActionsOnTheMacFixture.Recorded(StepName);

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private AssistWorkspace Workspace(UndoSeams? seams = null) => new(Folder, new FakeLauncher())
    {
        Surface = AssistSurface.LocalWindow,
        UndoList = new UndoForThisProcess(ListFolder, null),
        UndoSeams = seams,
    };

    private string Page(string title) =>
        Path.Combine(Folder, "courses", "ICS3U", "section1", "All Classes", title + ".md");

    private static List<string> RecordedPaths()
    {
        var paths = new List<string>();
        foreach (JsonElement file in Recorded.GetProperty("files").EnumerateArray()) paths.Add(file.GetProperty("path").GetString()!);
        return paths;
    }

    private static List<string> OpPaths(JsonObject begin)
    {
        var paths = new List<string>();
        foreach (JsonNode? op in begin["step"]!["ops"]!.AsArray())
        {
            string path = (string)op!["path"]!;
            if (!paths.Contains(path)) paths.Add(path);
        }
        return paths;
    }

    /// <summary>One step, the recorded key, its files in the mac's order (the new page, then each rename's pages, then the linked later class), and every after the mac's.</summary>
    [Fact]
    public void MakingRoomIsOneStepInTheMacsFileOrder()
    {
        WindowsActionsOnTheMacFixture.Lay(Folder, Recorded);

        string answered = WindowsActionsOnTheMacFixture.Run(StepName, Workspace());

        JsonObject begin = Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
        Assert.Equal(StepName, (string?)begin["step"]!["action"]!["key"]);
        Assert.Equal(RecordedPaths(), OpPaths(begin));
        foreach (JsonElement file in Recorded.GetProperty("files").EnumerateArray())
        {
            string full = UndoDoor.FullPath(Folder, file.GetProperty("path").GetString()!);
            Assert.Equal(file.GetProperty("after").GetString(), File.ReadAllText(full));
        }
        Assert.Contains("Renamed 2,", answered, StringComparison.Ordinal);
        Assert.Single(WindowsActionsOnTheMacFixture.BeginKeys(ListFolder));
    }

    /// <summary>
    /// Making room among pages that differ only in their title and date
    /// (review 1, L3; the shape of blank pages, the one Make Room is most used
    /// on; named for that shape since W7b2-1's review 2, L2), so a renamed and
    /// re-dated page can come out byte for byte the page that stood at its
    /// new name. That file is not in the step at all; every other is, in the
    /// planned order, and every page reads as the plan meant.
    /// </summary>
    [Fact]
    public void AmongPagesThatDifferOnlyInTitleAndDateAPageThatComesOutUnchangedIsNotInTheStep()
    {
        WindowsActionsOnTheMacFixture.Lay(Folder, Recorded);
        // Day 2 carries Day 3's lesson, so renamed to Day 3 and re-dated it is Day 3 exactly.
        string day3 = File.ReadAllText(Page("Unit 1, Day 3"));
        File.WriteAllText(Page("Unit 1, Day 2"), day3.Replace("Unit 1, Day 3", "Unit 1, Day 2").Replace("2026-09-14", "2026-09-10"));

        WindowsActionsOnTheMacFixture.Run(StepName, Workspace());

        JsonObject begin = Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
        var expected = new List<string>(RecordedPaths());
        expected.Remove("courses/ICS3U/section1/All Classes/Unit 1, Day 3.md");
        Assert.Equal(expected, OpPaths(begin));
        Assert.Equal(day3, File.ReadAllText(Page("Unit 1, Day 3")));
        foreach (JsonElement file in Recorded.GetProperty("files").EnumerateArray())
        {
            string path = file.GetProperty("path").GetString()!;
            if (path.EndsWith("Unit 1, Day 3.md", StringComparison.Ordinal)) continue;
            Assert.Equal(file.GetProperty("after").GetString(), File.ReadAllText(UndoDoor.FullPath(Folder, path)));
        }
    }

    /// <summary>No new page and no renamed page is ever left Hidden (the swap hides only what it keeps aside).</summary>
    [Fact]
    public void NoNewOrRenamedPageIsEverHidden()
    {
        WindowsActionsOnTheMacFixture.Lay(Folder, Recorded);

        WindowsActionsOnTheMacFixture.Run(StepName, Workspace());

        foreach (string path in RecordedPaths())
        {
            FileAttributes attributes = File.GetAttributes(UndoDoor.FullPath(Folder, path));
            Assert.False(attributes.HasFlag(FileAttributes.Hidden), $"{path} is Hidden");
        }
        string classes = Path.GetDirectoryName(Page("Unit 1, Day 2"))!;
        Assert.Empty(Directory.GetFiles(classes, ".*plantoir-undo-*"));
    }

    /// <summary>
    /// A rename onto a name a teacher's page took after the plan was shown is
    /// carried past and named at plan time, the teacher's page never written
    /// over; the rest is made, in ONE step.
    /// </summary>
    [Fact]
    public void ARenameOntoATakenNameIsCarriedPastNamedAndTheRestMade()
    {
        WindowsActionsOnTheMacFixture.Lay(Folder, Recorded);
        var workspace = Workspace();
        var plan = workspace.PlanInsertClasses("ICS3U", 1, unit: 1, atDay: 2, count: 1);
        const string teachers = "---\ntitle: Unit 1, Day 4\npublish: false\n---\nMy own page.\n";
        File.WriteAllText(Page("Unit 1, Day 4"), teachers);

        var result = workspace.ApplyInsertClasses(plan);

        Assert.Equal(teachers, File.ReadAllText(Page("Unit 1, Day 4")));
        Assert.StartsWith("Renamed 0,", result.Message);
        // No page was made, so the answer speaks of none (ruling 221.8).
        Assert.DoesNotContain("hidden", result.Message, StringComparison.Ordinal);
        Assert.Contains(AssistWording.PagesAChangeCouldNotFinish(new[] { "Unit 1, Day 3", "Unit 1, Day 2" }), result.Message);
        // The re-dates still planned are made together, as one step.
        JsonObject begin = Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
        Assert.DoesNotContain("courses/ICS3U/section1/All Classes/Unit 1, Day 4.md", OpPaths(begin));
    }

    private sealed class AtTheLinks(Action then) : IProgress<string>
    {
        public void Report(string value) { if (value.StartsWith("Following the links", StringComparison.Ordinal)) then(); }
    }

    /// <summary>
    /// A page read only for its links, which another program holds so that it
    /// cannot be read, is passed over as the mac passes it over: the rest is
    /// made, its links are not counted, and the step holds only what changed
    /// (#1068, review 218-C L2).
    /// </summary>
    [Fact]
    public void APageWhoseLinksCannotBeReadIsPassedOverAndTheRestMade()
    {
        WindowsActionsOnTheMacFixture.Lay(Folder, Recorded);
        string held = Path.Combine(Folder, "courses", "ICS3U", "section1", "Held.md");
        const string words = "---\npublish: false\n---\nAfter [[Unit 1, Day 2]].\n";
        File.WriteAllText(held, words);
        var workspace = Workspace();
        var plan = workspace.PlanInsertClasses("ICS3U", 1, unit: 1, atDay: 2, count: 1);

        FileStream? hold = null;
        AssistResult result;
        try
        {
            // Held once the backup is made, which reads every file.
            result = workspace.ApplyInsertClasses(plan, new AtTheLinks(
                () => hold = new FileStream(held, FileMode.Open, FileAccess.Read, FileShare.None)));
        }
        finally { hold?.Dispose(); }

        Assert.NotNull(hold);
        Assert.Contains($"updated {plan.LinksToRewrite - 1} link", result.Message, StringComparison.Ordinal);
        Assert.Equal(words, File.ReadAllText(held));
        JsonObject begin = Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
        Assert.Equal(RecordedPaths(), OpPaths(begin));
    }

    /// <summary>
    /// A page that cannot be written (read-only) changes nothing: every page's
    /// bytes as before, no step applied, said "Nothing was changed" — never
    /// carried past with the rest written (#550's old trail).
    /// </summary>
    [Fact]
    public void APageThatCannotBeWrittenChangesNothing()
    {
        WindowsActionsOnTheMacFixture.Lay(Folder, Recorded);
        string later = Page("Unit 2, Day 1");
        File.SetAttributes(later, FileAttributes.ReadOnly);
        try
        {
            var workspace = Workspace();
            var plan = workspace.PlanInsertClasses("ICS3U", 1, unit: 1, atDay: 2, count: 1);
            // Every page of the section (the backup taken before the step is
            // elsewhere, and is the action's own).
            string section = Path.Combine(Folder, "courses", "ICS3U", "section1");
            List<string> before = WindowsActionsOnTheMacFixture.EveryFileBut(section, ListFolder);

            var refused = Assert.Throws<AssistRefusal>(() => workspace.ApplyInsertClasses(plan));

            Assert.Equal("Room was not made for classes. Nothing was changed. " + SaveThatStoppedTests.AskAgainWhenReadOnly("Unit 2, Day 1"), refused.Message);
            Assert.Equal(before, WindowsActionsOnTheMacFixture.EveryFileBut(section, ListFolder));
            Assert.Empty(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
            Assert.False(workspace.TakeWhetherTheCallChangedAnything(workspace.TopOfTheUndoList));
        }
        finally { File.SetAttributes(later, FileAttributes.Normal); }
    }

    /// <summary>
    /// The door leaves the step part way (another program writes into a page
    /// as it is swapped, and putting it back fails): room was only partly
    /// made (#1068, ruling 223.8), the hidden file never named, and never
    /// "Nothing was changed", "saved" or "couldn’t be read".
    /// </summary>
    [Fact]
    public void APartWayStopSaysRoomWasOnlyPartlyMade()
    {
        WindowsActionsOnTheMacFixture.Lay(Folder, Recorded);
        var workspace = Workspace(new UndoSeams
        {
            BetweenKeepingAndRenaming = (index, fullPath) =>
            {
                if (index != 1) return;
                using var inPlace = new FileStream(fullPath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                byte[] edit = Encoding.UTF8.GetBytes("written by hand\n");
                inPlace.Write(edit);
                inPlace.SetLength(edit.Length);
            },
            PutBackFailsAt = index => index == 1,
        });

        string answered = WindowsActionsOnTheMacFixture.Run(StepName, workspace);

        Assert.StartsWith("Room was only partly made for classes. " + ChangeLeftPartWay.CanPutBackOrFinish, answered);
        string classes = Path.GetDirectoryName(Page("Unit 1, Day 3"))!;
        Assert.Single(Directory.GetFiles(classes, ".*.plantoir-undo-*-orig"));
        Assert.DoesNotContain(".plantoir-undo-", answered, StringComparison.Ordinal);
        Assert.DoesNotContain("Nothing was changed", answered, StringComparison.Ordinal);
        Assert.DoesNotContain("couldn’t be read", answered, StringComparison.Ordinal);
    }

    /// <summary>Reports a progress line SYNCHRONOUSLY, so a test can change the folder at the moment a stage of the planning begins.</summary>
    private sealed class AtTheStage(string stage, Action then) : IProgress<string>
    {
        public void Report(string value) { if (value.StartsWith(stage, StringComparison.Ordinal)) then(); }
    }

    /// <summary>
    /// Makes room at Unit 1, Day 2 while another program holds one page so
    /// that it cannot be read: held once the backup is made, which reads
    /// every file.
    /// </summary>
    private AssistResult MakeRoomWhileHeld(string held)
    {
        var workspace = Workspace();
        var plan = workspace.PlanInsertClasses("ICS3U", 1, unit: 1, atDay: 2, count: 1);
        FileStream? hold = null;
        try
        {
            var result = workspace.ApplyInsertClasses(plan, new AtTheStage("Renaming the classes",
                () => hold = new FileStream(held, FileMode.Open, FileAccess.Read, FileShare.None)));
            Assert.NotNull(hold);
            return result;
        }
        finally { hold?.Dispose(); }
    }

    /// <summary>
    /// A class to be renamed that cannot be read keeps its name and its day,
    /// and is named; the rest is made, in ONE step, as on the mac
    /// (<c>ClassInsertionPlanner.apply</c>, <c>notRenamed</c>).
    /// </summary>
    [Fact]
    public void AClassToBeRenamedThatCannotBeReadIsNamedAndTheRestMade()
    {
        WindowsActionsOnTheMacFixture.Lay(Folder, Recorded);
        string held = Page("Unit 1, Day 2");
        string words = File.ReadAllText(held);

        var result = MakeRoomWhileHeld(held);

        // The new page's place is still that class's, so none is made and it is named once.
        Assert.StartsWith("Renamed 1, moved 2 onto later class days, and updated 0 links.", result.Message, StringComparison.Ordinal);
        Assert.Contains(AssistWording.PagesAChangeCouldNotFinish(new[] { "Unit 1, Day 2" }), result.Message, StringComparison.Ordinal);
        Assert.Equal(words, File.ReadAllText(held));
        Assert.True(File.Exists(Page("Unit 1, Day 4")), "the class after it was not renamed");
        Assert.False(File.Exists(Page("Unit 1, Day 3")), "a class was left under its old name as well");
        JsonObject begin = Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
        Assert.Equal(new[] { "Unit 1, Day 4", "Unit 1, Day 3", "Unit 2, Day 1" }.Select(title => $"courses/ICS3U/section1/All Classes/{title}.md"), OpPaths(begin));
    }

    /// <summary>
    /// A class only to be given another day that cannot be read keeps its day,
    /// is not counted as moved, and is named (ruling 223.11); the rest is
    /// made, in ONE step.
    /// </summary>
    [Fact]
    public void AClassOnlyToBeReDatedThatCannotBeReadIsNamedAndTheRestMade()
    {
        WindowsActionsOnTheMacFixture.Lay(Folder, Recorded);
        string held = Page("Unit 2, Day 1");
        string words = File.ReadAllText(held);

        var result = MakeRoomWhileHeld(held);

        Assert.Contains("Renamed 2, moved 2 onto later class days, and updated 0 links.", result.Message, StringComparison.Ordinal);
        Assert.Contains(AssistWording.PagesAChangeCouldNotFinish(new[] { "Unit 2, Day 1" }), result.Message, StringComparison.Ordinal);
        Assert.Equal(words, File.ReadAllText(held));
        JsonObject begin = Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
        Assert.Equal(RecordedPaths().Where(path => !path.EndsWith("/Unit 2, Day 1.md", StringComparison.Ordinal)), OpPaths(begin));
    }

    /// <summary>
    /// Every before is read at plan time: another program edits the later
    /// class (its link already planned) while the new page is being planned,
    /// and the step is refused rather than written over it. The edit is kept,
    /// no class is renamed, and nothing is applied.
    /// </summary>
    [Fact]
    public void AnEditMadeWhileItPlansIsNeverWrittenOver()
    {
        WindowsActionsOnTheMacFixture.Lay(Folder, Recorded);
        var workspace = Workspace();
        var plan = workspace.PlanInsertClasses("ICS3U", 1, unit: 1, atDay: 2, count: 1);
        string later = Page("Unit 2, Day 1");
        const string byHand = "---\ntitle: Unit 2, Day 1\n---\n\nWritten by hand while it planned.\n";

        Assert.Throws<AssistRefusal>(() =>
            workspace.ApplyInsertClasses(plan, new AtTheStage("Adding the new", () => File.WriteAllText(later, byHand))));

        Assert.Equal(byHand, File.ReadAllText(later));
        Assert.False(File.Exists(Page("Unit 1, Day 4")), "a class was renamed");
        Assert.Empty(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
    }

    /// <summary>A plan that changes nothing makes no step and writes nothing, a backup included.</summary>
    [Fact]
    public void APlanThatChangesNothingMakesNoStepAndNoWrite()
    {
        WindowsActionsOnTheMacFixture.Lay(Folder, Recorded);
        var workspace = Workspace();
        var real = workspace.PlanInsertClasses("ICS3U", 1, unit: 1, atDay: 2, count: 1);
        var nothing = new InsertPlan
        {
            CourseCode = real.CourseCode, SectionNumber = real.SectionNumber, Unit = real.Unit, AtDay = real.AtDay,
            Naming = real.Naming, Added = [], Renames = [], Moves = [], LinksToRewrite = 0, Problems = [],
        };
        List<string> before = WindowsActionsOnTheMacFixture.EveryFileBut(Folder, ListFolder);

        var result = workspace.ApplyInsertClasses(nothing);

        Assert.Equal("Nothing needed moving.", result.Message);
        Assert.Equal(0, WindowsActionsOnTheMacFixture.Begins(ListFolder));
        Assert.Equal(before, WindowsActionsOnTheMacFixture.EveryFileBut(Folder, ListFolder));
    }

    /// <summary>
    /// A later class page that is a symbolic link (#949 W0: one mode, the
    /// Mac's rule since M0): Insert Class never follows the link and is refused
    /// before anything changes. The link stays a link, the file it leads to is
    /// untouched, and no step is applied. For a link to a file outside the
    /// working folder and one inside it alike.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALinkedLaterClassRefusesBeforeAnythingChanges(bool insideTheWorkingFolder)
    {
        WindowsActionsOnTheMacFixture.Lay(Folder, Recorded);
        string linked = Page("Unit 1, Day 3");
        string outside = insideTheWorkingFolder ? Path.Combine(Folder, "elsewhere") : Path.Combine(_root, "elsewhere");
        Directory.CreateDirectory(outside);
        string target = Path.Combine(outside, "Unit 1, Day 3.md");
        byte[] targetBytes = File.ReadAllBytes(linked);
        File.WriteAllBytes(target, targetBytes);
        File.Delete(linked);
        File.CreateSymbolicLink(linked, target);

        string answered = WindowsActionsOnTheMacFixture.Run(StepName, Workspace());

        Assert.DoesNotContain("Renamed", answered, StringComparison.Ordinal);
        Assert.Equal(targetBytes, File.ReadAllBytes(target));
        Assert.Equal(target, new FileInfo(linked).LinkTarget);
        Assert.Empty(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
    }
}
