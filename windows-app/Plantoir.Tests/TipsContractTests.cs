using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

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
    private DateTime _now = new(2027, 2, 1, 14, 30, 0, DateTimeKind.Utc);

    public TipsContractTests()
    {
        Directory.CreateDirectory(_folder);
        AppSettings.PathOverride = Path.Combine(_folder, "settings.json");
        ActivityTrail.SetCustomLogPathForTesting(TrailPath);
    }

    public void Dispose()
    {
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

    private TipsModel ModelOver(AppSettings settings, string running = "2.0.0", bool held = false) =>
        new(() => settings, running, held, () => _now);

    /// <summary>Settings as an earlier run left them on the disk, read back.</summary>
    private AppSettings Kept(bool tipsAreOn, string firstRelease, JsonNode? seen, int? hoursSinceLastTip)
    {
        new AppSettings
        {
            TipsAreOn = tipsAreOn,
            LastLaunchedVersion = "2.0.0",
            TipsKept = new TipsKept
            {
                FirstRelease = firstRelease,
                Seen = Strings(seen),
                LastShownAtUtc = hoursSinceLastTip is { } hours ? _now.AddHours(-hours) : null,
            },
        }.Save();
        return AppSettings.Load();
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
        Assert.Equal(new[] { "firstRelease", "heldForThisRun", "hoursSinceLastTip", "placesReady", "runningRelease", "seen", "tipsAreOn" },
                     defaults.Select(fact => fact.Key).Order(StringComparer.Ordinal));
        var cases = Contract["cases"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (JsonNode? one in cases)
        {
            string name = (string)one!["name"]!;
            JsonObject given = one["given"]!.AsObject();
            foreach (var fact in given) Assert.True(defaults.ContainsKey(fact.Key), $"{name}: {fact.Key} is no fact");
            JsonNode? Fact(string key) => given.ContainsKey(key) ? given[key] : defaults[key];

            AppSettings settings = Kept((bool)Fact("tipsAreOn")!, (string)Fact("firstRelease")!, Fact("seen"), (int?)Fact("hoursSinceLastTip"));
            TipsModel model = ModelOver(settings, (string)Fact("runningRelease")!, (bool)Fact("heldForThisRun")!);

            var shown = model.ToShow(Strings(Fact("placesReady"))).Select(tip => tip.Id);
            Assert.True(Strings(one["expect"]).SequenceEqual(shown), $"{name}: shows [{string.Join(", ", shown)}]");
        }
        Assert.Empty(TrailLines());
    }

    /// <summary>A whole day, to the minute: an hour begun is not an hour gone.</summary>
    [Fact]
    public void ADayIsTwentyFourWholeHours()
    {
        AppSettings settings = Kept(true, "1.9.3", new JsonArray(), null);
        TipsModel model = ModelOver(settings);
        model.Shown(model.ToShow(["planYourUnits"]));

        _now = _now.AddHours(24).AddMinutes(-1);
        Assert.Empty(model.ToShow(["seeWhatYourCourseCovers"]));
        _now = _now.AddMinutes(1);
        Assert.Equal("seeWhatYourCourseCovers", Assert.Single(model.ToShow(["seeWhatYourCourseCovers"])).Id);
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
    public void EveryActionLeavesWhatTheContractSays()
    {
        var cases = Contract["actionCases"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (JsonNode? one in cases)
        {
            string name = (string)one!["name"]!;
            JsonNode before = one["before"]!;
            AppSettings settings = Kept((bool)before["tipsAreOn"]!, "1.9.3", before["seen"], (int?)before["hoursSinceLastTip"]);
            TipsModel model = ModelOver(settings);

            var action = Assert.Single(one["action"]!.AsObject());
            switch (action.Key)
            {
                case "shown": model.Shown(TipsOf(action.Value)); break;
                case "closed": foreach (Tip tip in TipsOf(action.Value)) model.Closed(tip, withItsButton: false); break;
                case "turnedOff": model.TurnedOffInSettings(); break;
                case "updatedTo": settings.NoteThisLaunch((string)action.Value!); break;
                case "showTipsAgain": model.ShowTipsAgain(); break;
                default: Assert.Fail($"{name}: {action.Key} is an action this test does not know"); break;
            }

            JsonNode after = one["after"]!;
            AppSettings read = AppSettings.Load();
            Assert.True((bool)after["tipsAreOn"]! == read.TipsAreOn, name);
            Assert.True(Strings(after["seen"]).SequenceEqual(read.TipsKept.Seen), $"{name}: seen [{string.Join(", ", read.TipsKept.Seen)}]");
            DateTime? lastShown = (int?)after["hoursSinceLastTip"] is { } hours ? _now.AddHours(-hours) : null;
            Assert.True(lastShown == read.TipsKept.LastShownAtUtc, $"{name}: last shown {read.TipsKept.LastShownAtUtc:o}");
            Assert.True(read.TipsKept.FirstRelease == "1.9.3", $"{name}: the first release is never written again");
        }
    }

    /// <summary>Help ▸ Show Tips Again with tips off: the first tip can come at once, and brings the one about turning tips off again.</summary>
    [Fact]
    public void AfterShowTipsAgainTheFirstTipCanComeAtOnce()
    {
        AppSettings settings = Kept(false, "1.9.3", new JsonArray("planYourUnits", "tipsCanBeTurnedOff"), 2);
        TipsModel model = ModelOver(settings);
        string[] places = ["newToPlantoir", "planYourUnits"];
        Assert.Empty(model.ToShow(places));

        model.ShowTipsAgain();

        Assert.Equal(new[] { "planYourUnits", "tipsCanBeTurnedOff" }, model.ToShow(places).Select(tip => tip.Id));
    }

    /// <summary>What a teacher's settings hold before tips: on, and nothing seen; and no tip until a launch has settled the first release.</summary>
    [Fact]
    public void SettingsFromBeforeTipsHaveThemOn()
    {
        File.WriteAllText(AppSettings.DefaultPath, """{ "LastLaunchedVersion": "1.9.3" }""");
        AppSettings settings = AppSettings.Load();
        TipsModel model = ModelOver(settings);
        Assert.True(settings.TipsAreOn);
        Assert.Empty(model.ToShow(["planYourUnits"]));

        settings.NoteThisLaunch("2.0.0");
        Assert.Equal(new[] { "planYourUnits", "tipsCanBeTurnedOff" }, model.ToShow(["planYourUnits"]).Select(tip => tip.Id));
    }

    private static string TrailRow(string tipEvent) =>
        (string)Rules["activityTrail"]!["mustRecord"]!.AsArray().Single(row => (string?)row!["event"] == tipEvent)!["line"]!;

    [Fact]
    public void EachThingThatHappensLeavesTheContractsLine()
    {
        Assert.Equal(Strings(Contract["trail"]!["events"]),
                     new[] { ActivityTrail.Event.TipShown, ActivityTrail.Event.TipClosed,
                             ActivityTrail.Event.TipsTurnedOffOrOn, ActivityTrail.Event.TipsShownAgain }.Select(ActivityTrail.KeyFor));
        TipsModel model = ModelOver(Kept(true, "1.9.3", new JsonArray(), null));
        Tip units = TipOf("planYourUnits");
        Tip offTip = TipOf("tipsCanBeTurnedOff");

        model.Shown([units, offTip]);
        model.Shown([units]);
        model.Closed(units, withItsButton: false);
        model.Closed(offTip, withItsButton: true);
        model.TurnedOffInSettings();
        model.TurnedOffInSettings();
        model.ShowTipsAgain();

        string shown = TrailRow("tip shown");
        string closed = TrailRow("tip closed");
        const string second = "[ and “{title}”]";
        const string button = "[, with {button}]";
        Assert.EndsWith(second, shown);
        Assert.EndsWith(button, closed);
        string shownOne = shown[..^second.Length].Replace("{title}", units.Title);
        Assert.Equal(new[]
        {
            shownOne + second.Trim('[', ']').Replace("{title}", offTip.Title),
            shownOne,
            closed[..^button.Length].Replace("{title}", units.Title),
            closed[..^button.Length].Replace("{title}", offTip.Title) + button.Trim('[', ']').Replace("{button}", offTip.Button),
            // One line a change: the second time nothing changed.
            TrailRow("tips turned off or on").Replace("{off | on}", "off"),
            TrailRow("tips shown again"),
        }, TrailLines());
    }

    /// <summary>
    /// The questions still open are exactly those <see cref="TipsOwed"/> names.
    /// Red when one is answered in the contract, in part or whole, or another
    /// tip loses its place: build the answer then. The two tips about menus are
    /// owed a place on the Mac alone, whose menu bar is not in a window.
    /// </summary>
    [Fact]
    public void WhatIsNotRuledIsStillMarkedOwed()
    {
        Assert.NotNull(Contract[TipsOwed.FeatureAlreadyUsed]);
        string[] switchPath = TipsOwed.TheSwitchInSettings.Split('.');
        Assert.Equal(new[] { "rule", switchPath[1] }, Contract[switchPath[0]]!.AsObject().Select(entry => entry.Key));

        JsonArray tips = Contract["tips"]!.AsArray();
        Assert.Equal(new[] { "findAnswersInHelp", "revisePagesWithAnAssistant", TipsOwed.TipWithNoPlaceOnWindows },
                     tips.Where(tip => tip!["placeOwed"] is not null).Select(tip => (string)tip!["id"]!));
        Assert.Null(tips.Single(tip => (string?)tip!["id"] == TipsOwed.TipWithNoPlaceOnWindows)!["pointsAt"]);
    }
}
