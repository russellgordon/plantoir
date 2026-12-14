using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #899 Win-21 (the Windows copy of the mac's U4d-9 with U4d-Q's rider,
/// <c>UndoFigureAddOnsStepTests.swift</c>): every pass that adds Obsidian's
/// figure add-ons decides each outcome as today, reading only, and writes
/// nothing until ONE step is made (action <c>addFigureAddOns</c>, made by the
/// sheet, holding the course): no <c>.obsidian</c>, one <c>createTree</c> of
/// it; no <c>plugins</c>, one <c>createTree</c> of that; else one per add-on;
/// and the list planned from the bytes read. A pass that adds nothing makes
/// no step; a refused step writes nothing, not the list. Plantoir's own
/// unfinished copy (the marker, no manifest) is removed before the step.
///
/// <para>Every test runs on its own list, LIVE, in folders under the temporary folder only.</para>
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoFigureAddOnsStepTests : IDisposable
{
    // ---- Stored properties -----------------------------------------------------------

    private const string ListBefore = "[\n  \"dataview\"\n]";
    private const string ListAfterBoth = "[\n  \"dataview\",\n  \"obsidian-tikzjax\",\n  \"obsidian-functionplot\"\n]";

    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-undo-figure-add-ons").FullName;
    private readonly List<UndoTrailLine> _trail = [];

    // ---- Computed properties ---------------------------------------------------------

    private string ListFolder => Path.Combine(_root, "list");
    private string CourseFolder => Path.Combine(_root, "courses", "MPM2D");
    private string Settings => Path.Combine(CourseFolder, ".obsidian");
    private string Plugins => Path.Combine(Settings, "plugins");
    private string ListFile => Path.Combine(Settings, ObsidianFigureAddOns.ListName);

    // ---- Initializer -----------------------------------------------------------------

    public UndoFigureAddOnsStepTests()
    {
        Directory.CreateDirectory(CourseFolder);
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        ObsidianFigureAddOns.AfterThePassHasRead = null;
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private UndoForThisProcess List() => new(ListFolder, UndoMode.Live, _trail.Add);

    private (List<ObsidianFigureAddOn> AddOns, string Carried) AddOns() =>
        ObsidianFigureAddOnsTests.FakeAddOns(Path.Combine(_root, "carried-here"), mismatched: false);

    private List<ObsidianFigureAddOns.Result> Install(IReadOnlyList<ObsidianFigureAddOn> addOns, string carried, string? defaults, UndoForThisProcess list) =>
        ObsidianFigureAddOns.Install(addOns, CourseFolder, carried, defaults, list, list.Door());

    /// <summary>Course defaults with a folder inside, in the test's folder.</summary>
    private string FakeDefaults()
    {
        string defaults = Path.Combine(_root, "defaults", ".obsidian");
        Directory.CreateDirectory(Path.Combine(defaults, "themes", "Minimal"));
        File.WriteAllText(Path.Combine(defaults, "app.json"), "{\"attachmentFolderPath\":\"Media\"}");
        File.WriteAllText(Path.Combine(defaults, "appearance.json"), "{}");
        File.WriteAllText(Path.Combine(defaults, "themes", "Minimal", "theme.css"), "/* theme */");
        return defaults;
    }

    /// <summary>A course with <c>.obsidian</c> (its <c>app.json</c>), and when asked a list and a <c>plugins</c> folder.</summary>
    private void MakeSettings(string? list, bool plugins)
    {
        Directory.CreateDirectory(Settings);
        File.WriteAllText(Path.Combine(Settings, "app.json"), "{}");
        if (list is not null) File.WriteAllBytes(ListFile, new UTF8Encoding(false).GetBytes(list));
        if (plugins) Directory.CreateDirectory(Plugins);
    }

    /// <summary>Every op of the newest step as "kind path", sorted.</summary>
    private List<string> NewestStepOps()
    {
        var ops = new List<string>();
        JsonObject begin = WindowsActionsOnTheMacFixture.NewestBegin(ListFolder)!;
        foreach (JsonNode? op in begin["step"]!["ops"]!.AsArray())
            ops.Add((string)op!["kind"]! + " " + (string)op["path"]!);
        ops.Sort(StringComparer.Ordinal);
        return ops;
    }

    private static void AssertEveryOutcome(List<ObsidianFigureAddOns.Result> results, ObsidianFigureAddOns.OutcomeKind kind)
    {
        Assert.NotEmpty(results);
        foreach (var result in results) Assert.True(result.Outcome.Kind == kind, result.AddOn.Id + ": " + result.Outcome.Kind + " " + result.Outcome.Reason);
    }

    /// <summary>
    /// 1. Two add-ons into a course with its <c>plugins</c> folder and a list
    /// are ONE step, <c>addFigureAddOns</c> made by the sheet, holding the
    /// course: two made folders and the list. MUST FAIL before Win-21.
    /// </summary>
    [Fact]
    public void TwoAddOnsAreOneStepOfTwoFoldersAndTheList()
    {
        MakeSettings(ListBefore, plugins: true);
        var (addOns, carried) = AddOns();
        UndoForThisProcess list = List();

        var results = Install(addOns, carried, FakeDefaults(), list);

        AssertEveryOutcome(results, ObsidianFigureAddOns.OutcomeKind.Added);
        Assert.Equal(new[] { "addFigureAddOns" }, WindowsActionsOnTheMacFixture.BeginKeys(ListFolder));
        JsonObject step = WindowsActionsOnTheMacFixture.NewestBegin(ListFolder)!["step"]!.AsObject();
        Assert.Equal("sheet", ((string)step["madeBy"]!).Split(':')[0]);
        Assert.Equal("course", (string?)step["holds"]);
        Assert.Null(step["section"]);
        Assert.Equal(new[]
        {
            "createTree courses/MPM2D/.obsidian/plugins/obsidian-functionplot",
            "createTree courses/MPM2D/.obsidian/plugins/obsidian-tikzjax",
            "writeFile courses/MPM2D/.obsidian/community-plugins.json",
        }, NewestStepOps());
        Assert.Equal(ListAfterBoth, File.ReadAllText(ListFile));
        Assert.Equal(ObsidianFigureAddOns.MarkerText("0.5.2"), File.ReadAllText(Path.Combine(Plugins, "obsidian-tikzjax", ObsidianFigureAddOns.MarkerName)));
        Assert.Equal("{\"id\":\"obsidian-functionplot\",\"version\":\"1.2.1\"}", File.ReadAllText(Path.Combine(Plugins, "obsidian-functionplot", "manifest.json")));
        Assert.Empty(Directory.EnumerateDirectories(Plugins, "*" + ObsidianFigureAddOns.PartialSuffix));
    }

    /// <summary>
    /// 2. With no <c>.obsidian</c>, the one tree is the settings folder: the
    /// defaults, the new list and each add-on. MUST FAIL before Win-21.
    /// </summary>
    [Fact]
    public void WithNoSettingsTheOneTreeIsTheSettingsFolder()
    {
        var (addOns, carried) = AddOns();
        UndoForThisProcess list = List();

        var results = Install(addOns, carried, FakeDefaults(), list);

        AssertEveryOutcome(results, ObsidianFigureAddOns.OutcomeKind.Added);
        Assert.Equal(new[] { "createTree courses/MPM2D/.obsidian" }, NewestStepOps());
        Assert.Equal("/* theme */", File.ReadAllText(Path.Combine(Settings, "themes", "Minimal", "theme.css")));
        Assert.Equal("[\n  \"obsidian-tikzjax\",\n  \"obsidian-functionplot\"\n]", File.ReadAllText(ListFile));
        Assert.True(File.Exists(Path.Combine(Plugins, "obsidian-tikzjax", "main.js")));
    }

    /// <summary>
    /// 3. With <c>.obsidian</c> and no <c>plugins</c> or list, the step is one
    /// tree of <c>plugins</c> and the list as a new file. MUST FAIL before Win-21.
    /// </summary>
    [Fact]
    public void WithNoPluginsTheOneTreeIsThePluginsFolderAndTheListIsNew()
    {
        MakeSettings(null, plugins: false);
        var (addOns, carried) = AddOns();
        UndoForThisProcess list = List();

        var results = Install(addOns, carried, FakeDefaults(), list);

        AssertEveryOutcome(results, ObsidianFigureAddOns.OutcomeKind.Added);
        Assert.Equal(new[]
        {
            "createTree courses/MPM2D/.obsidian/plugins",
            "writeFile courses/MPM2D/.obsidian/community-plugins.json",
        }, NewestStepOps());
        Assert.Equal("[\n  \"obsidian-tikzjax\",\n  \"obsidian-functionplot\"\n]", File.ReadAllText(ListFile));
    }

    /// <summary>
    /// 4. Nothing is on disk before the step: when the pass has read, the
    /// defaults are not copied in and the list is as it was. MUST FAIL with
    /// the defaults copied before the step (must-fail row 1).
    /// </summary>
    [Fact]
    public void TheDefaultsAreNotOnDiskBeforeTheStep()
    {
        var (addOns, carried) = AddOns();
        UndoForThisProcess list = List();
        bool settingsWereThere = true;
        ObsidianFigureAddOns.AfterThePassHasRead = () => settingsWereThere = Directory.Exists(Settings);

        var results = Install(addOns, carried, FakeDefaults(), list);

        Assert.False(settingsWereThere, "the defaults were copied before the step");
        AssertEveryOutcome(results, ObsidianFigureAddOns.OutcomeKind.Added);
    }

    /// <summary>
    /// 5. A step refused (another program made the add-on's place after the
    /// pass read it) writes nothing, not the list; every add-on being added
    /// is couldNotWrite with the door's words, and the other program's folder
    /// is left as it was. MUST FAIL before Win-21 (the list is written
    /// first; must-fail row 2).
    /// </summary>
    [Fact]
    public void ARefusedStepLeavesTheListUntouched()
    {
        MakeSettings(ListBefore, plugins: true);
        var (addOns, carried) = AddOns();
        UndoForThisProcess list = List();
        string theirs = Path.Combine(Plugins, "obsidian-tikzjax");
        ObsidianFigureAddOns.AfterThePassHasRead = () =>
        {
            Directory.CreateDirectory(theirs);
            File.WriteAllText(Path.Combine(theirs, "main.js"), "THEIRS");
        };

        var results = Install(addOns, carried, FakeDefaults(), list);

        AssertEveryOutcome(results, ObsidianFigureAddOns.OutcomeKind.CouldNotWrite);
        foreach (var result in results) Assert.False(string.IsNullOrEmpty(result.Outcome.Reason), result.AddOn.Id + ": no words");
        Assert.Equal(ListBefore, File.ReadAllText(ListFile));
        Assert.Equal("THEIRS", File.ReadAllText(Path.Combine(theirs, "main.js")));
        Assert.Equal(new[] { "main.js" }, Directory.GetFileSystemEntries(theirs).Select(Path.GetFileName).ToArray());
        Assert.False(Directory.Exists(Path.Combine(Plugins, "obsidian-functionplot")), "an add-on was written");
        Assert.Empty(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
    }

    /// <summary>
    /// 6. A list another program saves after the pass read it is never
    /// written over: the step is refused and the saved list stays.
    /// </summary>
    [Fact]
    public void AListSavedAfterTheReadIsNeverWrittenOver()
    {
        MakeSettings(ListBefore, plugins: true);
        var (addOns, carried) = AddOns();
        UndoForThisProcess list = List();
        const string saved = "[\n  \"dataview\",\n  \"calendar\"\n]";
        ObsidianFigureAddOns.AfterThePassHasRead = () => File.WriteAllText(ListFile, saved);

        var results = Install(addOns, carried, FakeDefaults(), list);

        AssertEveryOutcome(results, ObsidianFigureAddOns.OutcomeKind.CouldNotWrite);
        Assert.Equal(saved, File.ReadAllText(ListFile));
        Assert.False(Directory.Exists(Path.Combine(Plugins, "obsidian-tikzjax")), "an add-on was written");
    }

    /// <summary>
    /// 7. Each carried file is read ONCE and checked against its pin: a
    /// carried file changed after the pass read it is never what lands. Must
    /// fail with a carried file read a second time (must-fail row 3).
    /// </summary>
    [Fact]
    public void ACarriedFileIsReadOnce()
    {
        MakeSettings(ListBefore, plugins: true);
        var (addOns, carried) = AddOns();
        UndoForThisProcess list = List();
        string carriedMain = Path.Combine(carried, "obsidian-tikzjax", "main.js");
        string pinned = File.ReadAllText(carriedMain);
        ObsidianFigureAddOns.AfterThePassHasRead = () => File.WriteAllText(carriedMain, "changed after the read");

        var results = Install(addOns, carried, FakeDefaults(), list);

        AssertEveryOutcome(results, ObsidianFigureAddOns.OutcomeKind.Added);
        Assert.Equal(pinned, File.ReadAllText(Path.Combine(Plugins, "obsidian-tikzjax", "main.js")));
    }

    /// <summary>8. A carried file that fails its pin plans nothing: no step, nothing written.</summary>
    [Fact]
    public void ACarriedFileThatFailsItsPinPlansNothing()
    {
        MakeSettings(ListBefore, plugins: true);
        var (addOns, carried) = ObsidianFigureAddOnsTests.FakeAddOns(Path.Combine(_root, "carried-bad"), mismatched: true);
        UndoForThisProcess list = List();

        var results = Install(addOns, carried, FakeDefaults(), list);

        AssertEveryOutcome(results, ObsidianFigureAddOns.OutcomeKind.RefusedCarriedCopy);
        Assert.Empty(WindowsActionsOnTheMacFixture.BeginKeys(ListFolder));
        Assert.Equal(ListBefore, File.ReadAllText(ListFile));
        Assert.Empty(Directory.EnumerateFileSystemEntries(Plugins));
    }

    /// <summary>
    /// 9. Plantoir's own unfinished copy (the marker, no manifest) is removed
    /// first, and the add-on then lands in the ONE step. MUST FAIL before
    /// Win-21 (written in place, no step).
    /// </summary>
    [Fact]
    public void AnUnfinishedCopyIsClearedThenTheAddOnIsOneStep()
    {
        MakeSettings(ListBefore, plugins: true);
        var (addOns, carried) = AddOns();
        var tikz = addOns.Where(addOn => addOn.Id == "obsidian-tikzjax").ToList();
        string folder = Path.Combine(Plugins, "obsidian-tikzjax");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "main.js"), "half");
        File.WriteAllText(Path.Combine(folder, "left-over.txt"), "older");
        File.WriteAllText(Path.Combine(folder, ObsidianFigureAddOns.MarkerName), ObsidianFigureAddOns.MarkerText("0.5.2"));
        UndoForThisProcess list = List();

        var results = Install(tikz, carried, null, list);

        AssertEveryOutcome(results, ObsidianFigureAddOns.OutcomeKind.Added);
        Assert.Equal(new[]
        {
            "createTree courses/MPM2D/.obsidian/plugins/obsidian-tikzjax",
            "writeFile courses/MPM2D/.obsidian/community-plugins.json",
        }, NewestStepOps());
        Assert.False(File.Exists(Path.Combine(folder, "left-over.txt")), "the unfinished copy was not cleared");
        Assert.Equal("Plantoir's copy of obsidian-tikzjax/main.js", File.ReadAllText(Path.Combine(folder, "main.js")));
    }

    /// <summary>
    /// 9b. An unfinished copy that cannot be removed (a file in it held open)
    /// makes THAT add-on <c>couldNotWrite</c> with the system's words; the
    /// other add-on still lands, alone, in the ONE step (U4d-Q; Win-21's
    /// review, LOW 1).
    /// </summary>
    [Fact]
    public void AnUnfinishedCopyThatCannotBeRemovedFailsOnlyThatAddOn()
    {
        MakeSettings(ListBefore, plugins: true);
        var (addOns, carried) = AddOns();
        string folder = Path.Combine(Plugins, "obsidian-tikzjax");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, ObsidianFigureAddOns.MarkerName), ObsidianFigureAddOns.MarkerText("0.5.2"));
        File.WriteAllText(Path.Combine(folder, "main.js"), "half");
        UndoForThisProcess list = List();

        List<ObsidianFigureAddOns.Result> results;
        using (new FileStream(Path.Combine(folder, "main.js"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            results = Install(addOns, carried, null, list);
        }

        var tikz = results.Single(result => result.AddOn.Id == "obsidian-tikzjax");
        var functionPlot = results.Single(result => result.AddOn.Id == "obsidian-functionplot");
        Assert.Equal(ObsidianFigureAddOns.OutcomeKind.CouldNotWrite, tikz.Outcome.Kind);
        Assert.False(string.IsNullOrWhiteSpace(tikz.Outcome.Reason), "the failure carries no words");
        Assert.Equal(ObsidianFigureAddOns.OutcomeKind.Added, functionPlot.Outcome.Kind);
        Assert.Equal(new[] { "addFigureAddOns" }, WindowsActionsOnTheMacFixture.BeginKeys(ListFolder));
        Assert.Equal(new[]
        {
            "createTree courses/MPM2D/.obsidian/plugins/obsidian-functionplot",
            "writeFile courses/MPM2D/.obsidian/community-plugins.json",
        }, NewestStepOps());
        Assert.Equal("[\n  \"dataview\",\n  \"obsidian-functionplot\"\n]", File.ReadAllText(ListFile));
    }

    /// <summary>10. A folder without the marker is never removed: left alone, unreadable, and no step.</summary>
    [Fact]
    public void AFolderWithoutTheMarkerIsNeverRemoved()
    {
        MakeSettings(ListBefore, plugins: true);
        var (addOns, carried) = AddOns();
        var tikz = addOns.Where(addOn => addOn.Id == "obsidian-tikzjax").ToList();
        string folder = Path.Combine(Plugins, "obsidian-tikzjax");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "main.js"), "theirs");
        UndoForThisProcess list = List();

        var results = Install(tikz, carried, null, list);

        AssertEveryOutcome(results, ObsidianFigureAddOns.OutcomeKind.LeftAloneUnreadable);
        Assert.Equal("theirs", File.ReadAllText(Path.Combine(folder, "main.js")));
        Assert.Empty(WindowsActionsOnTheMacFixture.BeginKeys(ListFolder));
    }

    /// <summary>11. A pass that adds nothing makes no step. MUST FAIL before Win-21 (no step at all).</summary>
    [Fact]
    public void APassThatAddsNothingMakesNoStep()
    {
        MakeSettings(ListBefore, plugins: true);
        var (addOns, carried) = AddOns();
        UndoForThisProcess list = List();
        Install(addOns, carried, null, list);
        Assert.Single(WindowsActionsOnTheMacFixture.BeginKeys(ListFolder));

        var second = Install(addOns, carried, null, list);

        AssertEveryOutcome(second, ObsidianFigureAddOns.OutcomeKind.AlreadyThere);
        Assert.Single(WindowsActionsOnTheMacFixture.BeginKeys(ListFolder));
    }

    /// <summary>12. Undo takes the add-ons and the list back; Redo puts them again. MUST FAIL before Win-21.</summary>
    [Fact]
    public void UndoTakesTheAddOnsAndTheListBack()
    {
        MakeSettings(ListBefore, plugins: true);
        var (addOns, carried) = AddOns();
        UndoForThisProcess list = List();
        Install(addOns, carried, null, list);

        UndoOutcome undone = list.Door().Undo();

        Assert.True(undone.Kind == UndoOutcomeKind.Undone, "undo: " + undone.Kind);
        Assert.Equal(ListBefore, File.ReadAllText(ListFile));
        Assert.Empty(Directory.EnumerateFileSystemEntries(Plugins));

        UndoOutcome redone = list.Door().Redo();

        Assert.True(redone.Kind == UndoOutcomeKind.Redone, "redo: " + redone.Kind);
        Assert.Equal(ListAfterBoth, File.ReadAllText(ListFile));
        Assert.True(File.Exists(Path.Combine(Plugins, "obsidian-functionplot", "manifest.json")));
    }
}
