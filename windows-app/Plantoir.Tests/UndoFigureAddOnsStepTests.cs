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
        ObsidianFigureAddOnsThisRun.Forget();
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        ObsidianFigureAddOns.AfterThePassHasRead = null;
        ObsidianFigureAddOnsThisRun.Forget();
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private UndoForThisProcess List() => new(ListFolder, _trail.Add);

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

    // ---- #949 E9: one press of "Add Them" is one Undo step ---------------------------

    private string StoreFile => Path.Combine(_root, "settings.json");

    /// <summary>Settings of the test's own, in a file of its own, whose steps and door go to <paramref name="list"/>.</summary>
    private AppSettings PressSettings(UndoForThisProcess list)
    {
        var settings = new AppSettings();
        settings.Save(StoreFile);
        settings.StepList = list;
        settings.StepDoor = () => new UndoDoor(list.Journal, list.Maintainers, trail: list.Trail, places: new UndoAppSettingsPlaces(StoreFile, () => settings));
        return settings;
    }

    /// <summary>A course using functionplot, closed in Obsidian, and a world whose answer is <paramref name="settings"/>'.</summary>
    private (ObsidianOpenRouteTests.FakeWorld World, Course Course) PressWorld(AppSettings settings, string code = "MPM2D", bool mismatched = false)
    {
        string course = Path.Combine(_root, "courses", code);
        Directory.CreateDirectory(Path.Combine(course, ".obsidian"));
        File.WriteAllText(Path.Combine(course, ".obsidian", "app.json"), "{}");
        File.WriteAllText(Path.Combine(course, "course_config.json"), "{}");
        File.WriteAllText(Path.Combine(course, "Graphs.md"), "```functionplot\ny = x^2\n```\n", new UTF8Encoding(false));
        var (addOns, carried) = ObsidianFigureAddOnsTests.FakeAddOns(Path.Combine(_root, "carried-for-" + code), mismatched);
        var world = new ObsidianOpenRouteTests.FakeWorld { Carried = carried, Defaults = ObsidianFigureAddOnsTests.Defaults, FakeAddOns = addOns, Settings = settings };
        return (world, new Course(code, course, CourseConfiguration.Load(Path.Combine(course, "course_config.json"))));
    }

    /// <summary>Every step the list holds, oldest first.</summary>
    private List<JsonObject> Steps()
    {
        var steps = new List<JsonObject>();
        if (!Directory.Exists(ListFolder)) return steps;
        var segments = new List<string>(Directory.EnumerateFiles(ListFolder, "journal-*.jsonl"));
        segments.Sort(StringComparer.Ordinal);
        foreach (string segment in segments)
        {
            foreach (string line in File.ReadAllLines(segment))
            {
                if (JsonNode.Parse(line) is JsonObject read && (string?)read["event"] == "begin") steps.Add(read["step"]!.AsObject());
            }
        }
        return steps;
    }

    /// <summary>The step's external ops as "target before after".</summary>
    private static List<string> Externals(JsonObject step)
    {
        var externals = new List<string>();
        foreach (JsonNode? op in step["ops"]!.AsArray())
        {
            if ((string?)op!["kind"] == "external")
                externals.Add((string?)op["target"] + " " + op["before"]?.ToJsonString() + " " + op["after"]?.ToJsonString());
        }
        return externals;
    }

    private const string AnswerCarried = "preference:ObsidianFigureAddOns \"notAsked\" \"yes\"";

    private string StoredAnswer() => (string)Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(StoreFile))["ObsidianFigureAddOns"]!;

    private bool Added(Course course) => File.Exists(Path.Combine(course.DirectoryPath, ".obsidian", "plugins", "obsidian-functionplot", "manifest.json"));

    /// <summary>
    /// E9 1. A press of Add Them that adds is ONE step, the pass's
    /// addFigureAddOns, carrying the answer as an external op; its Undo takes
    /// back the add-ons and the answer. MUST FAIL with the answer stored as a
    /// step of its own (two steps).
    /// </summary>
    [Fact]
    public async Task APressThatAddsIsOneStepAndItsUndoTakesBackBoth()
    {
        UndoForThisProcess list = List();
        AppSettings settings = PressSettings(list);
        var (world, course) = PressWorld(settings);

        await new ObsidianOpenRoute(world).OpenAsync(course, course.DirectoryPath);

        List<JsonObject> steps = Steps();
        Assert.True(steps.Count == 1, "steps: " + string.Join(", ", WindowsActionsOnTheMacFixture.BeginKeys(ListFolder)));
        Assert.Equal(ObsidianFigureAddOns.AddFigureAddOnsActionKey, (string?)steps[0]["action"]?["key"]);
        Assert.Equal(new[] { AnswerCarried }, Externals(steps[0]));
        Assert.True(Added(course));
        Assert.Equal("yes", StoredAnswer());
        Assert.False(settings.HoldsAFigureAddOnsAnswer, "the hold is let go when the press ends");

        UndoOutcome undone = settings.StepDoor!().Undo();

        Assert.True(undone.Kind == UndoOutcomeKind.Undone, "undo: " + undone.Kind);
        Assert.False(Added(course));
        Assert.Equal("notAsked", StoredAnswer());
        Assert.Equal(ObsidianFigureAddOnsAnswer.NotAsked, settings.ObsidianFigureAddOnsAnswer);
    }

    /// <summary>
    /// E9 2. A press that adds nothing (the add-ons came while the offer was
    /// up) is one changeSetting step of the answer alone. MUST FAIL with the
    /// hold never let go as a step (no step).
    /// </summary>
    [Fact]
    public async Task APressThatAddsNothingIsOneSettingsStep()
    {
        UndoForThisProcess list = List();
        AppSettings settings = PressSettings(list);
        var (world, course) = PressWorld(settings);
        var elsewhere = new UndoForThisProcess(Path.Combine(_root, "other-list"), null);
        world.WhileOfferIsUp = () => ObsidianFigureAddOns.Install(world.FakeAddOns, course.DirectoryPath, world.Carried, world.Defaults, elsewhere, elsewhere.Door());

        await new ObsidianOpenRoute(world).OpenAsync(course, course.DirectoryPath);

        JsonObject step = Assert.Single(Steps());
        Assert.Equal(AppSettings.ChangeSettingActionKey, (string?)step["action"]?["key"]);
        Assert.Equal(new[] { AnswerCarried }, Externals(step));
        Assert.Equal("yes", StoredAnswer());
        Assert.False(settings.HoldsAFigureAddOnsAnswer);
    }

    /// <summary>
    /// E9 3. The course opened in Obsidian while the offer was up, and the
    /// reopen question answered no: one changeSetting step, nothing added. The
    /// answer is shown at once, from the press on, while the file still holds
    /// the old one. MUST FAIL with the answer shown only when the press ends.
    /// </summary>
    [Fact]
    public async Task AReopenAnsweredNoIsOneStepAndTheAnswerShowsAtOnce()
    {
        UndoForThisProcess list = List();
        AppSettings settings = PressSettings(list);
        var (world, course) = PressWorld(settings);
        world.ReopenAnswer = false;
        world.WhileOfferIsUp = () => { world.Running = true; world.Registry = ObsidianFigureAddOnsTests.Registry((course.DirectoryPath, true)); };
        ObsidianFigureAddOnsAnswer shownWhileAsked = ObsidianFigureAddOnsAnswer.NotAsked;
        int stepsWhileAsked = -1;
        string? storedWhileAsked = null;
        world.WhileReopenIsUp = () =>
        {
            shownWhileAsked = settings.ObsidianFigureAddOnsAnswer;
            stepsWhileAsked = Steps().Count;
            // Another setting's save while the answer is held writes the old answer.
            settings.Save(StoreFile);
            storedWhileAsked = StoredAnswer();
            return Task.CompletedTask;
        };

        await new ObsidianOpenRoute(world).OpenAsync(course, course.DirectoryPath);

        Assert.Equal(ObsidianFigureAddOnsAnswer.Yes, shownWhileAsked);
        Assert.Equal(0, stepsWhileAsked);
        Assert.Equal("notAsked", storedWhileAsked);
        JsonObject step = Assert.Single(Steps());
        Assert.Equal(AppSettings.ChangeSettingActionKey, (string?)step["action"]?["key"]);
        Assert.Equal(new[] { AnswerCarried }, Externals(step));
        Assert.False(Added(course));
        Assert.Equal("yes", StoredAnswer());
    }

    /// <summary>
    /// E9 4. The pass refused (the carried copy is not there): the answer is
    /// one changeSetting step, and the hold is let go. MUST FAIL with the hold
    /// kept after a refused pass.
    /// </summary>
    [Fact]
    public async Task TheHoldIsLetGoAfterARefusedPass()
    {
        UndoForThisProcess list = List();
        AppSettings settings = PressSettings(list);
        var (world, course) = PressWorld(settings);
        world.Carried = Path.Combine(_root, "no-carried-copy");

        await new ObsidianOpenRoute(world).OpenAsync(course, course.DirectoryPath);

        JsonObject step = Assert.Single(Steps());
        Assert.Equal(AppSettings.ChangeSettingActionKey, (string?)step["action"]?["key"]);
        Assert.False(Added(course));
        Assert.False(settings.HoldsAFigureAddOnsAnswer, "the hold is let go after a refused pass");
        Assert.Equal("yes", StoredAnswer());
    }

    /// <summary>
    /// E9 5. Two presses whose offers are up at once: the one answered first
    /// carries the answer in its pass's step; the other's pass carries
    /// nothing, as its answer changed nothing. Its Undo leaves the answer.
    /// </summary>
    [Fact]
    public async Task ASecondPressCarriesOnlyItsOwnAnswer()
    {
        UndoForThisProcess list = List();
        AppSettings settings = PressSettings(list);
        var (first, firstCourse) = PressWorld(settings, "MPM2D");
        var (second, secondCourse) = PressWorld(settings, "ICS3U");
        var firstAnswered = new TaskCompletionSource();
        first.OfferAnsweredWhen = firstAnswered.Task;
        var firstIsUp = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        first.WhileOfferIsUp = () => firstIsUp.TrySetResult();

        Task firstPress = new ObsidianOpenRoute(first).OpenAsync(firstCourse, firstCourse.DirectoryPath);
        // Its scan is off this thread: the second press comes only once the first's offer is up.
        await Task.WhenAny(firstIsUp.Task, firstPress).WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(firstIsUp.Task.IsCompleted, "the first press ended with no offer");
        await new ObsidianOpenRoute(second).OpenAsync(secondCourse, secondCourse.DirectoryPath);
        firstAnswered.SetResult();
        await firstPress;

        List<JsonObject> steps = Steps();
        Assert.True(steps.Count == 2, "steps: " + string.Join(", ", WindowsActionsOnTheMacFixture.BeginKeys(ListFolder))
                                      + $"; added to {firstCourse.Code}: {Added(firstCourse)}, to {secondCourse.Code}: {Added(secondCourse)}");
        Assert.Equal(new[] { AnswerCarried }, Externals(steps[0]));
        Assert.Empty(Externals(steps[1]));
        Assert.Equal(ObsidianFigureAddOns.AddFigureAddOnsActionKey, (string?)steps[1]["action"]?["key"]);

        UndoOutcome undone = settings.StepDoor!().Undo();

        Assert.True(undone.Kind == UndoOutcomeKind.Undone, "undo: " + undone.Kind);
        Assert.Equal("yes", StoredAnswer());
    }

    /// <summary>
    /// E9 6, the mac's #1075: the Settings switch turned off while the answer
    /// is held wins. Its own step stands; the pass carries nothing and the
    /// press's end writes no "yes" back.
    /// </summary>
    [Fact]
    public async Task TheSettingsSwitchWinsOverAHeldAnswer()
    {
        UndoForThisProcess list = List();
        AppSettings settings = PressSettings(list);
        var (world, course) = PressWorld(settings);
        world.WhileOfferIsUp = () => { world.Running = true; world.Registry = ObsidianFigureAddOnsTests.Registry((course.DirectoryPath, true)); };
        world.WhileReopenIsUp = async () => Assert.True(await settings.ChangeObsidianFigureAddOnsAsync(false));

        await new ObsidianOpenRoute(world).OpenAsync(course, course.DirectoryPath);

        List<JsonObject> steps = Steps();
        Assert.True(steps.Count == 2, "steps: " + string.Join(", ", WindowsActionsOnTheMacFixture.BeginKeys(ListFolder)));
        Assert.Equal(AppSettings.ChangeSettingActionKey, (string?)steps[0]["action"]?["key"]);
        Assert.Equal(new[] { "preference:ObsidianFigureAddOns \"notAsked\" \"no\"" }, Externals(steps[0]));
        Assert.Empty(Externals(steps[1]));
        Assert.True(Added(course));
        Assert.Equal("no", StoredAnswer());
        Assert.Equal(ObsidianFigureAddOnsAnswer.No, settings.ObsidianFigureAddOnsAnswer);
    }
}
