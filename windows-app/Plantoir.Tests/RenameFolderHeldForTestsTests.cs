using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #899 W8b-19a4a: a Debug build's hold on a Rename folder, for the UI test
/// that sees a rename under way from a second window. The hook
/// (<c>SpecialFolderRenamer.HoldsItsPlanForTestsUntil</c>) holds every
/// <c>Rename</c> after its claim is taken and before its plan reads
/// anything, until a release file exists; it waits on the file's creation,
/// never a sleep or a poll. It and the app's argument that sets it exist only
/// in a Debug build.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class RenameFolderHeldForTestsTests : IDisposable
{
    // MARK: - Stored properties

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-rename-held-");

    private const string Settings =
        "{\"course_code\":\"ICS3U\",\"num_sections\":2,\"section_numbers\":[1,2],\"per_section_folders\":[\"All Classes\",\"Tasks\"],"
        + "\"shared_folders\":[\"Concepts\"],\"hidden\":[],\"expandable\":[\"Concepts\",\"Tasks\"]}";

    // MARK: - Computed properties

    private string Folder => Path.Combine(_root, "wf");
    private string CourseFolder => Path.Combine(Folder, "courses", "ICS3U");
    private string ConfigPath => Path.Combine(CourseFolder, "course_config.json");
    private string ListFolder => Path.Combine(_root, "state", "undo");
    private string ReleaseFile => Path.Combine(_root, "release", "go");

    // MARK: - Initializer

    public RenameFolderHeldForTestsTests()
    {
        CourseActivity.Reset();
        Directory.CreateDirectory(CourseFolder);
        Directory.CreateDirectory(Path.GetDirectoryName(ReleaseFile)!);
        File.WriteAllText(Path.Combine(Folder, Workspace.MarkerLauncher), "");
        File.WriteAllText(ConfigPath, Settings);
        Directory.CreateDirectory(Path.Combine(CourseFolder, "section1", "Tasks"));
        File.WriteAllText(Path.Combine(CourseFolder, "section1", "Tasks", "Quiz 1.md"), "Quiz one.\n");
        Directory.CreateDirectory(Path.Combine(CourseFolder, "section2", "Tasks"));
    }

    // MARK: - Functions

    public void Dispose()
    {
#if DEBUG
        // However the test ends, nothing stays held.
        if (!File.Exists(ReleaseFile)) File.WriteAllText(ReleaseFile, "");
        SpecialFolderRenamer.HoldsItsPlanForTestsUntil = null;
        SpecialFolderRenamer.HoldsItsSwapForTestsUntil = null;
#endif
        CourseActivity.Reset();
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static string Source(params string[] parts) =>
        File.ReadAllText(Path.Combine(new[] { ContractLoader.RepositoryRoot, "windows-app" }.Concat(parts).ToArray()));

    /// <summary>Every place <paramref name="name"/> occurs in <paramref name="source"/> lies between a <c>#if DEBUG</c> and its <c>#endif</c> (no <c>#else</c> between).</summary>
    internal static void OnlyInsideDebug(string source, string name, string file)
    {
        int found = 0;
        int at = source.IndexOf(name, StringComparison.Ordinal);
        while (at >= 0)
        {
            found++;
            int opened = source.LastIndexOf("#if DEBUG", at, StringComparison.Ordinal);
            Assert.True(opened >= 0, $"{name} in {file} at {at} is not inside #if DEBUG");
            string between = source.Substring(opened, at - opened);
            Assert.False(between.Contains("#endif", StringComparison.Ordinal) || between.Contains("#else", StringComparison.Ordinal),
                         $"{name} in {file} at {at} is outside its #if DEBUG block");
            at = source.IndexOf(name, at + name.Length, StringComparison.Ordinal);
        }
        Assert.True(found > 0, $"{name} is not in {file}");
    }

    /// <summary>
    /// The rename as the sheet runs it, through a test's own list and door, asking the claim's swap question.
    /// <paramref name="swapSawTheRelease"/> is told, as the swap question is asked (after the hold and the
    /// plan, on the rename's own thread), whether the release file existed then.
    /// </summary>
    private RenameOutcome RenameAsTheSheetDoes(CourseActivity.FolderRenameClaim claim, Action<bool>? swapSawTheRelease = null)
    {
        var list = new UndoForThisProcess(ListFolder, null);
        var door = new UndoDoor(list.Journal, list.Maintainers, null, trail: list.Trail);
        return SpecialFolderRenamer.Rename("Tasks", "Assessments", FolderScope.PerSection, CourseFolder, new[] { 1, 2 },
                                           null, false, list, door, () =>
                                           {
                                               swapSawTheRelease?.Invoke(File.Exists(ReleaseFile));
                                               return CourseActivity.RenameSwapBegins(claim);
                                           });
    }

#if DEBUG
    // (a) The hold.

    [Fact]
    public async Task AHeldRenameReadsNothingAndKeepsItsClaimUntilTheReleaseFileExists()
    {
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Held() => held.TrySetResult();
        SpecialFolderRenamer.HoldsItsPlanForTestsUntil = ReleaseFile;
        SpecialFolderRenamer.PlanIsHeldForTests += Held;
        try
        {
            // Read on the rename's thread as the swap is asked: a hold that did not wait reaches the
            // swap before this test writes the release file, so the plan ran on without it.
            bool? releaseExistedAtTheSwap = null;
            Task<RenameOutcome> rename = Task.Run(() => SpecialFolderRenamer.RenameHoldingTheCourse(Folder, "ICS3U", claim =>
                Task.FromResult(RenameAsTheSheetDoes(claim, existed => releaseExistedAtTheSwap = existed))));

            // The probe: the hold says it has begun; nothing has moved and the claim holds.
            await held.Task.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.False(rename.IsCompleted, "the plan ran on");
            Assert.True(Directory.Exists(Path.Combine(CourseFolder, "section1", "Tasks")), "the plan did not move the folder");
            Assert.False(Directory.Exists(Path.Combine(CourseFolder, "section1", "Assessments")));
            string sentence = ContractLoader.LoadJson("shared-rules.json")["undo"]!["wording"]!["renameFolderUnderWay"]!.ToString();
            Assert.Equal(sentence.Replace("{course}", "ICS3U"), CourseActivity.FolderRenameRefusal(Folder, "ICS3U"));

            File.WriteAllText(ReleaseFile, "");
            await rename.WaitAsync(TimeSpan.FromSeconds(60));

            Assert.True(releaseExistedAtTheSwap == true, "the held rename reached its swap before the release file existed: the hold did not wait");
            Assert.True(Directory.Exists(Path.Combine(CourseFolder, "section1", "Assessments")), "the rename finished once let go");
            Assert.Null(CourseActivity.FolderRenameRefusal(Folder, "ICS3U"));
        }
        finally
        {
            SpecialFolderRenamer.PlanIsHeldForTests -= Held;
        }
    }

    // (c) The swap's hold (#899 W8b-20b2): after the swap is marked, before the door's swap.

    [Fact]
    public async Task AHeldSwapHasBegunWritesNothingAndFinishesWholeOnceTheReleaseFileExists()
    {
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Held() => held.TrySetResult();
        SpecialFolderRenamer.HoldsItsSwapForTestsUntil = ReleaseFile;
        SpecialFolderRenamer.SwapIsHeldForTests += Held;
        try
        {
            Task<RenameOutcome> rename = Task.Run(() => SpecialFolderRenamer.RenameHoldingTheCourse(Folder, "ICS3U", claim =>
                Task.FromResult(RenameAsTheSheetDoes(claim))));

            // The probe: the swap is marked (Cancel would grey) and nothing has moved yet.
            await held.Task.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.False(rename.IsCompleted, "the swap ran on");
            Assert.True(CourseActivity.AnyFolderRenameSwapIsUnderWay(), "the swap was held before it was marked");
            Assert.True(Directory.Exists(Path.Combine(CourseFolder, "section1", "Tasks")), "the held swap moved the folder");
            Assert.False(Directory.Exists(Path.Combine(CourseFolder, "section1", "Assessments")));

            File.WriteAllText(ReleaseFile, "");
            await rename.WaitAsync(TimeSpan.FromSeconds(60));

            Assert.True(Directory.Exists(Path.Combine(CourseFolder, "section1", "Assessments")), "the swap finished once let go");
            Assert.False(Directory.Exists(Path.Combine(CourseFolder, "section1", "Tasks")));
            Assert.False(CourseActivity.AnyFolderRenameSwapIsUnderWay());
        }
        finally
        {
            SpecialFolderRenamer.SwapIsHeldForTests -= Held;
        }
    }
#endif

    // (b) A Debug build only.

    [Fact]
    public void TheArgumentAndTheHookExistOnlyInADebugBuild()
    {
        // Spelled in two halves so the argument's name stays in the app and the UI class only.
        string argument = "--rename-folder-holds-its-plan" + "-for-tests";
        OnlyInsideDebug(Source("Plantoir", "App.xaml.cs"), argument, "App.xaml.cs");
        string renamer = Source("Plantoir.Core", "Models", "SpecialFolderRenamer.cs");
        OnlyInsideDebug(renamer, "HoldsItsPlanForTestsUntil", "SpecialFolderRenamer.cs");
        OnlyInsideDebug(renamer, "HoldThePlanForTests", "SpecialFolderRenamer.cs");
        OnlyInsideDebug(renamer, "PlanIsHeldForTests", "SpecialFolderRenamer.cs");
    }

    /// <summary>#1070: the argument that makes a change of the Curriculum connections stop part way, and what it calls.</summary>
    [Fact]
    public void TheConnectionsArgumentAndHookExistOnlyInADebugBuild()
    {
        OnlyInsideDebug(Source("Plantoir", "App.xaml.cs"), "--connections-change-stops-part-way" + "-for-tests", "App.xaml.cs");
        OnlyInsideDebug(Source("Plantoir.Core", "Assist", "AssistWorkspace.cs"), "public static void AWholeCoursesChangeStopsPartWayForUiTests", "AssistWorkspace.cs");
    }

    [Fact]
    public void TheSwapsArgumentAndHookExistOnlyInADebugBuildAndHoldAfterTheMarkBeforeTheMake()
    {
        string argument = "--rename-folder-holds-its-swap" + "-for-tests";
        OnlyInsideDebug(Source("Plantoir", "App.xaml.cs"), argument, "App.xaml.cs");
        string renamer = Source("Plantoir.Core", "Models", "SpecialFolderRenamer.cs");
        OnlyInsideDebug(renamer, "HoldsItsSwapForTestsUntil", "SpecialFolderRenamer.cs");
        OnlyInsideDebug(renamer, "HoldTheSwapForTests", "SpecialFolderRenamer.cs");
        OnlyInsideDebug(renamer, "SwapIsHeldForTests", "SpecialFolderRenamer.cs");

        // In Rename: the swap question answered true, then the hold, then the door's swap.
        int asked = renamer.IndexOf("if (!swapBegins())", StringComparison.Ordinal);
        Assert.True(asked >= 0, "the swap question is not in Rename");
        int hold = renamer.IndexOf("HoldTheSwapForTests();", asked, StringComparison.Ordinal);
        int make = renamer.IndexOf("step.Make()", asked, StringComparison.Ordinal);
        Assert.True(hold > asked, "the swap's hold is not after the swap question");
        Assert.True(make > hold, "the swap's hold is not before the door's swap");
    }
}
