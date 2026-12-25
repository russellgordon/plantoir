using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #851: tips against <c>contracts/shared-rules.json</c> → <c>tips</c>. Every
/// word; every case of which tip shows, through the model the app asks, kept
/// in a settings file and read back; every first release and every action; and
/// the four lines of the activity trail.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class TipsContractTests : IDisposable
{
    private static JsonNode Rules => ContractLoader.LoadJson("shared-rules.json");
    private static JsonNode Contract => Rules["tips"]!;

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "plantoir-851-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly string? _settingsPathBefore = AppSettings.PathOverride;
    private readonly UndoScribe _scribe = new();
    private readonly UndoForThisProcess _stepList;
    private readonly object _window = new();
    private DateTime _now = new(2027, 2, 1, 14, 30, 0, DateTimeKind.Utc);

    public TipsContractTests()
    {
        Directory.CreateDirectory(_folder);
        AppSettings.PathOverride = Path.Combine(_folder, "settings.json");
        ActivityTrail.SetCustomLogPathForTesting(TrailPath);
        _stepList = new UndoForThisProcess(_scribe.JournalFolder, trail: null);
    }

    public void Dispose()
    {
        _scribe.Dispose();
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        AppSettings.PathOverride = _settingsPathBefore;
        try { Directory.Delete(_folder, recursive: true); } catch (IOException) { }
    }

    private string TrailPath => Path.Combine(_folder, "activity.txt");

    private List<string> TrailLines() => File.Exists(TrailPath)
        ? File.ReadAllLines(TrailPath).Select(line => line[(line.IndexOf(" · ", StringComparison.Ordinal) + 3)..]).ToList()
        : new List<string>();

    private static List<string> Strings(JsonNode? list) => list!.AsArray().Select(one => (string)one!).ToList();

    private static Tip TipOf(string id) => TipRules.All.Single(tip => tip.Id == id);

    private static List<Tip> TipsOf(JsonNode? ids) => Strings(ids).Select(TipOf).ToList();

    /// <summary>The model, hearing the switch at once: no thread of its own to be told on.</summary>
    private TipsModel ModelOver(AppSettings settings, string running = "2.0.0", bool held = false)
    {
        TipsModel? model = null;
        ListeningFromNoThread.Add(() => model = new TipsModel(() => settings, running, held, () => _now));
        return model!;
    }

    /// <summary>Settings as an earlier run left them on the disk, read back, with the scribe's Undo list for their steps.</summary>
    private AppSettings Kept(bool tipsAreOn, string firstRelease, JsonNode? seen, int? hoursSinceLastTip, JsonNode? used = null)
    {
        new AppSettings
        {
            TipsAreOn = tipsAreOn,
            LastLaunchedVersion = "2.0.0",
            TipsKept = new TipsKept
            {
                FirstRelease = firstRelease,
                Seen = Strings(seen),
                Used = used is null ? [] : Strings(used),
                LastShownAtUtc = hoursSinceLastTip is { } hours ? _now.AddHours(-hours) : null,
            },
        }.Save();
        AppSettings settings = AppSettings.Load();
        settings.StepList = _stepList;
        settings.StepDoor = () => DoorOver(settings);
        return settings;
    }

    private UndoDoor DoorOver(AppSettings settings) =>
        _scribe.Door(places: new UndoAppSettingsPlaces(AppSettings.DefaultPath, () => settings));

    /// <summary>How many steps the Undo list was given.</summary>
    private int StepsMade()
    {
        if (!Directory.Exists(_scribe.JournalFolder)) return 0;
        return Directory.EnumerateFiles(_scribe.JournalFolder, "journal-*.jsonl").SelectMany(File.ReadAllLines)
            .Count(line => (string?)JsonNode.Parse(line)?["event"] == "begin");
    }

    /// <summary>The ids a window whose places these are is given now.</summary>
    private List<string> Shown(TipsModel model, params string[] placesReady)
    {
        model.ShowWhatIsDue(_window, placesReady);
        return model.ShowingIn(_window).Select(tip => tip.Id).ToList();
    }

    [Fact]
    public void EveryTipAndItsWordsAreTheContracts()
    {
        var tips = Contract["tips"]!.AsArray();
        Assert.Equal(tips.Select(tip => (string)tip!["id"]!), TipRules.All.Select(tip => tip.Id));
        foreach (JsonNode? row in tips)
        {
            Tip tip = TipOf((string)row!["id"]!);
            string audience = tip.Audience switch
            {
                TipAudience.New => "new",
                TipAudience.Earlier => "earlier",
                _ => "withTheFirst",
            };
            Assert.Equal((string?)row["audience"], audience);
            Assert.Equal((string?)row["title"], tip.Title);
            Assert.Equal((string?)row["text"], tip.Text);
            Assert.Equal((string?)row["button"], tip.Button);
            Assert.Equal((string?)row["buttonOpens"]?["helpPage"], tip.ButtonOpensHelpPage);
            Assert.Equal(row["buttonOpens"]?["settings"] is not null, tip.ButtonOpensSettings);
        }
        Assert.Equal((string?)Contract["release"], TipRules.Release);
    }

    [Fact]
    public void EveryCaseShowsWhatTheContractSays()
    {
        JsonObject defaults = Contract["factDefaults"]!.AsObject();
        Assert.Equal(new[] { "firstRelease", "heldForThisRun", "hoursSinceLastTip", "placesReady", "runningRelease", "seen", "tipsAreOn", "used" },
                     defaults.Select(fact => fact.Key).Order(StringComparer.Ordinal));
        var cases = Contract["cases"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (JsonNode? one in cases)
        {
            string name = (string)one!["name"]!;
            JsonObject given = one["given"]!.AsObject();
            foreach (var fact in given) Assert.True(defaults.ContainsKey(fact.Key), $"{name}: {fact.Key} is no fact");
            JsonNode? Fact(string key) => given.ContainsKey(key) ? given[key] : defaults[key];

            AppSettings settings = Kept((bool)Fact("tipsAreOn")!, (string)Fact("firstRelease")!, Fact("seen"), (int?)Fact("hoursSinceLastTip"), Fact("used"));
            TipsModel model = ModelOver(settings, (string)Fact("runningRelease")!, (bool)Fact("heldForThisRun")!);

            var shown = Shown(model, [.. Strings(Fact("placesReady"))]);
            Assert.True(Strings(one["expect"]).SequenceEqual(shown), $"{name}: shows [{string.Join(", ", shown)}]");
        }
        Assert.Equal(cases.Count(one => one!["expect"]!.AsArray().Count > 0), TrailLines().Count);
    }

    private void CloseAll(TipsModel model)
    {
        foreach (Tip tip in model.ShowingIn(_window)) model.Close(tip, withItsButton: false);
    }

    /// <summary>A whole day, to the minute: an hour begun is not an hour gone.</summary>
    [Fact]
    public void ADayIsTwentyFourWholeHours()
    {
        AppSettings settings = Kept(true, "1.9.3", new JsonArray(), null);
        TipsModel model = ModelOver(settings);
        Assert.NotEmpty(Shown(model, "planYourUnits"));
        CloseAll(model);

        _now = _now.AddHours(24).AddMinutes(-1);
        Assert.Empty(Shown(model, "seeWhatYourCourseCovers"));
        _now = _now.AddMinutes(1);
        Assert.Equal("seeWhatYourCourseCovers", Assert.Single(Shown(model, "seeWhatYourCourseCovers")));
    }

    [Fact]
    public void TheFirstReleaseIsSettledOnceBeforeTheLaunchWritesItsOwn()
    {
        var cases = Contract["firstReleaseCases"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (JsonNode? one in cases)
        {
            string name = (string)one!["name"]!;
            string running = (string)one["running"]!;
            new AppSettings
            {
                LastLaunchedVersion = (string?)one["lastLaunched"],
                TipsKept = new TipsKept { FirstRelease = (string?)one["recorded"] },
            }.Save();

            AppSettings.Load().NoteThisLaunch(running);

            AppSettings read = AppSettings.Load();
            Assert.True((string?)one["expect"] == read.TipsKept.FirstRelease, $"{name}: {read.TipsKept.FirstRelease}");
            Assert.Equal(running, read.LastLaunchedVersion);
        }
    }

    /// <summary>The app's launch goes through the one method that keeps the order, and nothing in it writes the version by itself.</summary>
    [Fact]
    public void TheAppsLaunchSettlesTheFirstRelease()
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "App.xaml.cs"));
        int updatedLine = source.IndexOf("AppUpdatedLine(Settings.LastLaunchedVersion", StringComparison.Ordinal);
        int settled = source.IndexOf("Settings.NoteThisLaunch(running);", StringComparison.Ordinal);
        Assert.True(updatedLine >= 0 && settled > updatedLine, "the launch is noted after the app updated line has read the version before it");
        Assert.DoesNotContain("LastLaunchedVersion = ", source);
    }

    [Fact]
    public async Task EveryActionLeavesWhatTheContractSays()
    {
        var cases = Contract["actionCases"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (JsonNode? one in cases)
        {
            string name = (string)one!["name"]!;
            JsonNode before = one["before"]!;
            JsonNode Unsaid(JsonNode state, string key) => state[key] ?? Contract["actionStateDefaults"]![key]!;
            AppSettings settings = Kept((bool)before["tipsAreOn"]!, "1.9.3", before["seen"], (int?)before["hoursSinceLastTip"], Unsaid(before, "used"));
            TipsModel model = ModelOver(settings);

            var action = Assert.Single(one["action"]!.AsObject());
            switch (action.Key)
            {
                case "shown": Assert.Equal(Strings(action.Value), Shown(model, [.. Strings(action.Value)])); break;
                case "closed": foreach (Tip tip in TipsOf(action.Value)) model.Close(tip, withItsButton: false); break;
                case "turnedOff": Assert.True(await model.TurnAsync(false), name); break;
                case "turnedOn": Assert.True(await model.TurnAsync(true), name); break;
                case "used": foreach (string id in Strings(action.Value)) model.Used(id); break;
                case "updatedTo": settings.NoteThisLaunch((string)action.Value!); break;
                case "showTipsAgain": await model.ShowTipsAgainAsync(); break;
                default: Assert.Fail($"{name}: {action.Key} is an action this test does not know"); break;
            }

            JsonNode after = one["after"]!;
            AppSettings read = AppSettings.Load();
            Assert.True((bool)after["tipsAreOn"]! == read.TipsAreOn, name);
            Assert.True(Strings(after["seen"]).SequenceEqual(read.TipsKept.Seen), $"{name}: seen [{string.Join(", ", read.TipsKept.Seen)}]");
            Assert.True(Strings(Unsaid(after, "used")).SequenceEqual(read.TipsKept.Used), $"{name}: used [{string.Join(", ", read.TipsKept.Used)}]");
            DateTime? lastShown = (int?)after["hoursSinceLastTip"] is { } hours ? _now.AddHours(-hours) : null;
            Assert.True(lastShown == read.TipsKept.LastShownAtUtc, $"{name}: last shown {read.TipsKept.LastShownAtUtc:o}");
            Assert.True(read.TipsKept.FirstRelease == "1.9.3", $"{name}: the first release is never written again");
        }
    }

    /// <summary>Help ▸ Show Tips Again with tips off: the first tip can come at once, and brings the one about turning tips off again.</summary>
    [Fact]
    public async Task AfterShowTipsAgainTheFirstTipCanComeAtOnce()
    {
        AppSettings settings = Kept(false, "1.9.3", new JsonArray("planYourUnits", "tipsCanBeTurnedOff"), 2);
        TipsModel model = ModelOver(settings);
        string[] places = ["newToPlantoir", "planYourUnits"];
        Assert.Empty(Shown(model, places));

        await model.ShowTipsAgainAsync();

        Assert.Equal(new[] { "planYourUnits", "tipsCanBeTurnedOff" }, Shown(model, places));
    }

    /// <summary>What a teacher's settings hold before tips: on, and nothing seen; and no tip until a launch has settled the first release.</summary>
    [Fact]
    public void SettingsFromBeforeTipsHaveThemOn()
    {
        File.WriteAllText(AppSettings.DefaultPath, """{ "LastLaunchedVersion": "1.9.3" }""");
        AppSettings settings = AppSettings.Load();
        TipsModel model = ModelOver(settings);
        Assert.True(settings.TipsAreOn);
        Assert.Empty(Shown(model, "planYourUnits"));

        settings.NoteThisLaunch("2.0.0");
        Assert.Equal(new[] { "planYourUnits", "tipsCanBeTurnedOff" }, Shown(model, "planYourUnits"));
    }

    /// <summary>
    /// A tip that came stays, in the one window it came in, until it is closed:
    /// not when a day has gone, not when another place is ready, and another
    /// window is given none meanwhile. MUST FAIL with a tip due shown over one showing.
    /// </summary>
    [Fact]
    public void ATipStaysUntilItIsClosedAndNoOtherComesMeanwhile()
    {
        TipsModel model = ModelOver(Kept(true, "1.9.3", new JsonArray("tipsCanBeTurnedOff"), null));
        object otherWindow = new();
        int changes = 0;
        ListeningFromNoThread.Add(() => model.Changed += () => changes++);
        Assert.True(model.ShowWhatIsDue(_window, ["planYourUnits"]));

        _now = _now.AddDays(3);
        Assert.False(model.ShowWhatIsDue(_window, ["seeWhatYourCourseCovers"]));
        Assert.False(model.ShowWhatIsDue(otherWindow, ["findAnswersInHelp"]));
        Assert.Equal("planYourUnits", Assert.Single(model.ShowingIn(_window)).Id);
        Assert.Empty(model.ShowingIn(otherWindow));

        model.Close(TipOf("planYourUnits"), withItsButton: false);
        Assert.Equal(1, changes);
        Assert.Empty(model.ShowingIn(_window));
        Assert.True(model.ShowWhatIsDue(otherWindow, ["findAnswersInHelp"]));
    }

    /// <summary>The first two are closed one at a time: the other stays.</summary>
    [Fact]
    public void ClosingOneOfTheFirstTwoLeavesTheOther()
    {
        TipsModel model = ModelOver(Kept(true, "1.9.3", new JsonArray(), null));
        Assert.Equal(new[] { "planYourUnits", "tipsCanBeTurnedOff" }, Shown(model, "planYourUnits"));

        model.Close(TipOf("planYourUnits"), withItsButton: false);

        Assert.Equal("tipsCanBeTurnedOff", Assert.Single(model.ShowingIn(_window)).Id);
    }

    /// <summary>
    /// The switch is one Settings step each way: Undo turns tips back on, Redo
    /// off again, a tip showing goes, and what was seen stays. MUST FAIL with
    /// the switch written outside the step.
    /// </summary>
    [Fact]
    public async Task TheSwitchIsOneStepUndoTakesBack()
    {
        AppSettings settings = Kept(true, "1.9.3", new JsonArray(), null);
        TipsModel model = ModelOver(settings);
        Shown(model, "planYourUnits");

        Assert.True(await model.TurnAsync(false));
        Assert.False(await model.TurnAsync(false), "off already");
        Assert.Equal(1, StepsMade());
        Assert.Empty(model.ShowingIn(_window));

        Assert.Equal(UndoOutcomeKind.Undone, DoorOver(settings).Undo().Kind);
        Assert.True(settings.TipsAreOn);
        Assert.Equal(new[] { "planYourUnits", "tipsCanBeTurnedOff" }, settings.TipsKept.Seen);
        Assert.Equal(UndoOutcomeKind.Redone, DoorOver(settings).Redo().Kind);
        Assert.False(settings.TipsAreOn);
        Assert.Equal(1, StepsMade());
    }

    /// <summary>
    /// Show Tips Again makes the step only when tips were off, and Undo of it
    /// turns them off, takes the tip showing away and brings nothing forgotten
    /// back. MUST FAIL with the step made while tips are on.
    /// </summary>
    [Fact]
    public async Task ShowTipsAgainIsAStepOnlyWhenTipsWereOff()
    {
        AppSettings settings = Kept(true, "1.9.3", new JsonArray("planYourUnits", "tipsCanBeTurnedOff"), 2, new JsonArray("findAnswersInHelp"));
        TipsModel model = ModelOver(settings);
        await model.ShowTipsAgainAsync();
        Assert.Equal(0, StepsMade());

        Assert.True(await model.TurnAsync(false));
        await model.ShowTipsAgainAsync();
        Assert.Equal(2, StepsMade());
        Assert.Equal(new[] { "findAnswersInHelp", "tipsCanBeTurnedOff" }, Shown(model, "findAnswersInHelp"));

        Assert.Equal(UndoOutcomeKind.Undone, DoorOver(settings).Undo().Kind);
        Assert.False(settings.TipsAreOn);
        Assert.Empty(model.ShowingIn(_window));
        Assert.DoesNotContain("planYourUnits", settings.TipsKept.Seen);
        Assert.Empty(settings.TipsKept.Used);
    }

    /// <summary>
    /// The window that draws is told of every change, and by then nothing
    /// forgotten counts any more: it may ask at once. MUST FAIL with what was
    /// seen forgotten only after the switch is heard.
    /// </summary>
    [Fact]
    public async Task ByTheTimeTheSwitchIsHeardWhatWasSeenIsForgotten()
    {
        TipsModel model = ModelOver(Kept(false, "1.9.3", new JsonArray("planYourUnits", "tipsCanBeTurnedOff"), 2));
        var heard = new List<string>();
        ListeningFromNoThread.Add(() => model.Changed += () => heard.AddRange(Shown(model, "planYourUnits")));

        await model.ShowTipsAgainAsync();

        Assert.Equal(new[] { "planYourUnits", "tipsCanBeTurnedOff" }, heard);
    }

    /// <summary>The mac's <c>testOnlyARunMadeByATestOrForPicturesIsHeld</c>. MUST FAIL with a run that asks for tips held.</summary>
    [Fact]
    public void OnlyARunMadeByATestOrForPicturesIsHeld()
    {
        Assert.False(TipRules.IsHeld(hasStateDirectory: false, isForPictures: false, []));
        Assert.True(TipRules.IsHeld(hasStateDirectory: true, isForPictures: false, []));
        Assert.True(TipRules.IsHeld(hasStateDirectory: false, isForPictures: true, []));
        Assert.False(TipRules.IsHeld(hasStateDirectory: true, isForPictures: true, ["Plantoir.exe", TipRules.ShowTipsArgument]));
    }

    private static string TrailRow(string tipEvent) =>
        (string)Rules["activityTrail"]!["mustRecord"]!.AsArray().Single(row => (string?)row!["event"] == tipEvent)!["line"]!;

    [Fact]
    public async Task EachThingThatHappensLeavesTheContractsLine()
    {
        Assert.Equal(Strings(Contract["trail"]!["events"]),
                     new[] { ActivityTrail.Event.TipShown, ActivityTrail.Event.TipClosed,
                             ActivityTrail.Event.TipsTurnedOffOrOn, ActivityTrail.Event.TipsShownAgain }.Select(ActivityTrail.KeyFor));
        TipsModel model = ModelOver(Kept(true, "1.9.3", new JsonArray(), null));
        Tip units = TipOf("planYourUnits");
        Tip covers = TipOf("seeWhatYourCourseCovers");
        Tip offTip = TipOf("tipsCanBeTurnedOff");

        Shown(model, units.Id);
        model.Close(units, withItsButton: false);
        model.Close(units, withItsButton: false);
        model.Close(offTip, withItsButton: true);
        _now = _now.AddDays(1);
        Shown(model, covers.Id);
        await model.TurnAsync(false);
        await model.TurnAsync(false);
        await model.TurnAsync(true);
        await model.TurnAsync(false);
        await model.ShowTipsAgainAsync();

        string shown = TrailRow("tip shown");
        string closed = TrailRow("tip closed");
        const string second = "[ and “{title}”]";
        const string button = "[, with {button}]";
        Assert.EndsWith(second, shown);
        Assert.EndsWith(button, closed);
        string ShownAlone(Tip tip) => shown[..^second.Length].Replace("{title}", tip.Title);
        string Turned(string way) => TrailRow("tips turned off or on").Replace("{off | on}", way);
        Assert.Equal(new[]
        {
            ShownAlone(units) + second.Trim('[', ']').Replace("{title}", offTip.Title),
            // One line a tip: closed already, the second time says nothing.
            closed[..^button.Length].Replace("{title}", units.Title),
            closed[..^button.Length].Replace("{title}", offTip.Title) + button.Trim('[', ']').Replace("{button}", offTip.Button),
            ShownAlone(covers),
            // One line a change, and none for the tip that went with it.
            Turned("off"),
            Turned("on"),
            Turned("off"),
            TrailRow("tips shown again"),
        }, TrailLines());
    }

    /// <summary>
    /// The one question still open is the one <see cref="TipsOwed"/> names. Red
    /// when it is answered in the contract, or another is opened: build the
    /// answer then.
    /// </summary>
    [Fact]
    public void WhatIsNotRuledIsStillMarkedOwed()
    {
        var owed = new List<string>();
        foreach (JsonNode? tip in Contract["tips"]!.AsArray())
            owed.AddRange(tip!.AsObject().Where(entry => entry.Key.EndsWith("Owed", StringComparison.Ordinal)).Select(entry => $"{tip["id"]}.{entry.Key}"));
        Assert.Equal(new[] { TipsOwed.TipWhoseUseIsNotNoticed + ".usedOwed" }, owed);
        Assert.Null(Contract["owed"]);
        Assert.Null(Contract["settingsSwitch"]!["owed"]);
    }
}
