using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// The Coverage tab's rules in Core (#811): every case of
/// <c>shared-rules.json</c> → <c>coverageTab.tab</c> that needs no press,
/// <c>coverageTab.mapOfThisBuild</c>, the link the build writes, and every
/// sentence by its key, each walked as data. The mac's twin is
/// <c>CoverageTabTests.swift</c>. A press of Make the Map (Again) is
/// <see cref="SectionCoverageTests"/>.
/// </summary>
public sealed class CoverageTabTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "plantoir-coverage-tab-" + Guid.NewGuid().ToString("N"));

    public CoverageTabTests() => Directory.CreateDirectory(_root);

    public void Dispose() => ReferenceFixtures.Remove(_root);

    internal static JsonNode Coverage() => ContractLoader.LoadJson("shared-rules.json")["coverageTab"]!;

    internal static JsonNode Tab() => Coverage()["tab"]!;

    private static JsonArray Cases(string key) => Tab()[key]!.AsArray();

    private static string Name(JsonNode? testCase) => testCase!["name"]!.ToString();

    /// <summary>An answer as the contract writes it: <c>ThisBuild</c> is <c>thisBuild</c>.</summary>
    internal static string Written(Enum answer)
    {
        string name = answer.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    // ---- The bar -------------------------------------------------------------

    [Fact]
    public void TheBarIsTheContracts()
    {
        var cases = Cases("tabCases");
        Assert.True(cases.Count >= 7, $"tabCases shrank to {cases.Count}");
        foreach (var testCase in cases)
        {
            var shown = SectionTabBar.Shown(testCase!["hasCurriculum"]!.GetValue<bool>(),
                                            testCase["recordHasMaps"]!.GetValue<bool>(),
                                            testCase["hasProblems"]!.GetValue<bool>());
            var expected = testCase["expectShown"]!.AsArray().Select(tab => tab!.ToString()).ToList();
            Assert.True(expected.SequenceEqual(shown.Select(tab => Written(tab))), $"{Name(testCase)}: {string.Join(", ", shown)}");
            var chosen = Enum.Parse<SectionProblems.Tab>(testCase["chosen"]!.ToString(), ignoreCase: true);
            Assert.True(testCase["expectShowing"]!.ToString() == Written(SectionTabBar.Showing(chosen, shown)), Name(testCase));
        }
    }

    [Fact]
    public void OnlyWebsiteReachesThePreviewAndOnlyCoverageHoldsTheAlerts()
    {
        foreach (var tab in Enum.GetValues<SectionProblems.Tab>())
        {
            Assert.Equal(tab == SectionProblems.Tab.Website, SectionTabBar.PreviewTakesCommands(tab));
            Assert.Equal(tab == SectionProblems.Tab.Coverage, SectionTabBar.AlertsWait(tab));
        }
    }

    // ---- The record ------------------------------------------------------------

    [Fact]
    public void WhoseMapItIsIsTheContracts()
    {
        var cases = Coverage()["mapOfThisBuild"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 9, $"mapOfThisBuild shrank to {cases.Count}");
        int number = 0;
        foreach (var testCase in cases)
        {
            string folder = Path.Combine(_root, "map-" + number++);
            Directory.CreateDirectory(folder);
            string? text = testCase!["recordText"]?.ToString() ?? testCase["record"]?.ToJsonString();
            if (text is not null) File.WriteAllText(Path.Combine(folder, CoverageTab.RecordName), text);
            foreach (var page in testCase["pagesOnDisk"]!.AsArray()) File.WriteAllText(Path.Combine(folder, page!.ToString()), "<p>map</p>");
            var reading = CoverageTab.Read(folder, testCase["buildId"]!.ToString());
            Assert.True(testCase["expect"]!.ToString() == Written(reading.State), $"{Name(testCase)}: {reading.State}");
        }
    }

    [Fact]
    public void TheReadingTellsTheEmptyKindsApart()
    {
        CoverageTab.RecordKind Kind(string record, string? buildId = "b")
        {
            File.WriteAllText(Path.Combine(_root, CoverageTab.RecordName), record);
            return CoverageTab.Read(_root, buildId).Kind;
        }
        Assert.Equal(CoverageTab.RecordKind.NoRecord, CoverageTab.Read(_root, "b").Kind);
        Assert.Equal(CoverageTab.RecordKind.OtherVersion, Kind("""{"version": 2, "buildId": "b", "page": "m.html"}"""));
        Assert.Equal(CoverageTab.RecordKind.NoMaps, Kind("""{"version": 1, "buildId": "b", "page": null, "maps": []}"""));
        // JSON's true is not the number 1, and is no other version either.
        Assert.Equal(CoverageTab.RecordKind.NoRecord, Kind("""{"version": true, "buildId": "b", "page": null, "maps": []}"""));

        File.WriteAllText(Path.Combine(_root, "m.html"), "<p>map</p>");
        const string made = """
            {"version": 1, "buildId": "b", "page": "m.html", "startedNs": 1763000000000000000,
             "maps": [{"title": "Curriculum Coverage", "folder": "Curriculum", "expectations": 57, "notYetAddressed": 12,
                       "pages": {"A1.1": "Curriculum/A1.1.md"}}]}
            """;
        Assert.Equal(CoverageTab.RecordKind.ThisBuild, Kind(made));
        Assert.Equal(CoverageTab.RecordKind.AnotherBuild, Kind(made, buildId: null));
        var reading = CoverageTab.Read(_root, "b");
        Assert.True(reading.HasMaps);
        Assert.Equal(Path.Combine(_root, "m.html"), reading.Page);
        Assert.Equal(DateTime.UnixEpoch.AddSeconds(1_763_000_000), reading.Record!.StartedAtUtc);
        Assert.Equal("Curriculum/A1.1.md", reading.Record.Maps[0].Pages["A1.1"]);
        Assert.Equal(reading, CoverageTab.Read(_root, "b"));
    }

    [Fact]
    public void TheMapIsFoundWhereTheLaunchersBuild()
    {
        string section = BuildOutputLocation.ForSection(_root, "SNC2D", 2);
        Directory.CreateDirectory(section);
        Assert.Null(CoverageTab.SectionBuildId(_root, "SNC2D", 2));
        File.WriteAllText(Path.Combine(section, ".build-id"), "b1\n");
        Assert.Equal("b1", CoverageTab.SectionBuildId(_root, "SNC2D", 2));
        Assert.Equal(Path.Combine(section, ".coverage-tab"), CoverageTab.FolderFor(_root, "SNC2D", 2));
    }

    // ---- What the tab shows ------------------------------------------------------

    public static IEnumerable<object[]> StateCaseNames() => Cases("stateCases").Select(c => new object[] { Name(c) });

    [Fact]
    public void ThereAreAtLeastTheThirtyFiveStateCases() => Assert.True(Cases("stateCases").Count >= 35);

    [Theory]
    [MemberData(nameof(StateCaseNames))]
    public void TheTabSaysWhatTheContractSays(string name)
    {
        var testCase = Cases("stateCases").Single(c => Name(c) == name)!;
        var given = testCase["facts"]!.AsObject();
        // A fact the contract adds must be read here, never passed over.
        Assert.Equal(new[]
        {
            "browserHasThePreview", "changed", "deploying", "elsewhere", "obsidianInstalled", "otherWindow", "ownBuildBeforeItsMap",
            "ownBuildRunning", "previewIsShowing", "record", "refresh", "restartingThePreview", "rulesCompiled", "startKnown",
        }, given.Select(fact => fact.Key).OrderBy(key => key, StringComparer.Ordinal));
        bool Is(string key) => given[key]!.GetValue<bool>();
        var face = CoverageTabDisplay.For(new CoverageTabDisplay.Facts
        {
            Record = Enum.Parse<CoverageTab.RecordKind>(given["record"]!.ToString(), ignoreCase: true),
            Refresh = Enum.Parse<CoverageRefresh.Step>(given["refresh"]!.ToString(), ignoreCase: true),
            OwnBuildBeforeItsMap = Is("ownBuildBeforeItsMap"),
            OwnBuildRunning = Is("ownBuildRunning"),
            Deploying = Is("deploying"),
            Elsewhere = Is("elsewhere"),
            OtherWindow = Is("otherWindow"),
            Changed = Enum.Parse<CoverageChange>(given["changed"]!.ToString(), ignoreCase: true),
            StartKnown = Is("startKnown"),
            PreviewIsShowing = Is("previewIsShowing"),
            RestartingThePreview = Is("restartingThePreview"),
            BrowserHasThePreview = Is("browserHasThePreview"),
            CanShowThePage = Is("rulesCompiled"),
            ObsidianInstalled = Is("obsidianInstalled"),
        });

        var expect = testCase["expect"]!;
        Assert.Equal(expect["kind"]!.ToString(), Written(face.Kind));
        Assert.Equal(expect["lines"]!.AsArray().Select(line => line!.ToString()), face.Lines);
        Assert.Equal(expect["button"]?.ToString(), face.Button);
        Assert.Equal(expect["buttonEnabled"]!.GetValue<bool>(), face.ButtonEnabled);
        Assert.Equal(expect["description"]?.ToString(), face.Description);
        // Every key it answers is a sentence the tab can say.
        foreach (string key in face.Lines.Append(face.Button ?? "makeTheMap").Append(face.Description ?? "emptyDescription"))
            Assert.NotEqual("", CoverageTabWording.Sentence(key, reason: "A reason."));
    }

    /// <summary>Under "The latest build could not make a new one", the tab does not say a second time that it could not (#831); a refusal still says why.</summary>
    [Theory]
    [InlineData(CoverageRefresh.Step.DidNotFinish, new[] { "olderMap", "clickHint" })]
    [InlineData(CoverageRefresh.Step.Refused, new[] { "olderMap", "refusedReason", "clickHint" })]
    public void AnOlderMapSaysOnceThatItCouldNotBeMadeAgain(CoverageRefresh.Step refresh, string[] lines) =>
        Assert.Equal(lines, CoverageTabDisplay.For(new CoverageTabDisplay.Facts
        {
            Record = CoverageTab.RecordKind.AnotherBuild,
            Refresh = refresh,
        }).Lines);

    /// <summary>The store's half of the facts is the store's, whatever the page hands over; the page's half is left alone.</summary>
    [Fact]
    public void TheFactsAreTheEntrysAndThePages()
    {
        var page = new CoverageTabDisplay.Facts { OwnBuildRunning = true, OtherWindow = true, BrowserHasThePreview = true, ObsidianInstalled = false };
        var nothing = CoverageTabDisplay.FactsFor(new SectionCoverage.Entry(), page);
        Assert.Equal(page with { StartKnown = false }, nothing);

        var record = CoverageTabRecord.Parse("""{"version": 1, "buildId": "b", "page": "m.html", "startedNs": 1763000000000000000}""");
        var entry = new SectionCoverage.Entry
        {
            Reading = new CoverageTab.Reading(CoverageTab.RecordKind.AnotherBuild, record, @"C:\m.html", _root),
            Changed = CoverageChange.Pages, Elsewhere = true, Refresh = CoverageRefresh.Pending, RestartsThePreview = true,
        };
        Assert.Equal(page with
        {
            Record = CoverageTab.RecordKind.AnotherBuild, Refresh = CoverageRefresh.Step.Pending, Elsewhere = true,
            Changed = CoverageChange.Pages, StartKnown = true, RestartingThePreview = true,
        }, CoverageTabDisplay.FactsFor(entry, page));
        // A press that is over restarts nothing any more.
        Assert.False(CoverageTabDisplay.FactsFor(entry with { Refresh = CoverageRefresh.DidNotFinish }, page).RestartingThePreview);
    }

    [Fact]
    public void TheCautionLinesAreTheContracts()
    {
        Assert.True(CoverageTabWording.CautionLines.SetEquals(Cases("cautionLines").Select(line => line!.ToString())));
        foreach (string key in new[] { "olderMap", "olderMapNoTime" })
            Assert.Contains(CoverageTabWording.Sentence("makeTheMapAgain"), CoverageTabWording.Sentence(key));
    }

    // ---- Where a click may go -------------------------------------------------------

    /// <summary>
    /// Each case twice: with the page's address as the contract writes it, and
    /// as the view reports it on Windows, served from the guard's host.
    /// </summary>
    [Fact]
    public void EveryNavigationIsDecidedAsTheContractSays()
    {
        var cases = Cases("navigationCases");
        Assert.True(cases.Count >= 19, $"navigationCases shrank to {cases.Count}");
        string folder = @"C:\plantoir-not-on-disk\builds\SNC2D\section1\.coverage-tab";
        var disk = new LocalSiteFixtures.LinkMap().Folder(folder).File(@"C:\plantoir-not-on-disk\builds\SNC2D\section1\public\index.html");
        var guard = CoverageNavigation.GuardFor(folder, disk);
        string served = guard.AddressOf(folder)!;
        string path = new Uri(served).AbsolutePath;
        foreach (var testCase in cases)
        {
            string written = testCase!["url"]!.ToString();
            foreach (string address in new[] { written.Replace("{folder}", path), written.Replace("file://{folder}", served) })
            {
                string reported = address.Contains("/../", StringComparison.Ordinal) ? new Uri(address).AbsoluteUri : address;
                var decision = CoverageNavigation.Decide(reported, testCase["isNewWindow"]!.GetValue<bool>(),
                                                         testCase["byALinkClick"]!.GetValue<bool>(), guard);
                Assert.True(testCase["expect"]!.ToString() == Written(decision), $"{Name(testCase)}: {reported} was {decision}");
            }
        }
        Assert.Equal(LocalPageDecision.LoadHere, CoverageNavigation.Decide(served + "/map-b.html", true, true, guard));
    }

    [Fact]
    public void EveryLinkIsReadExactly()
    {
        var cases = Cases("linkCases");
        Assert.True(cases.Count >= 9, $"linkCases shrank to {cases.Count}");
        foreach (var testCase in cases)
        {
            string text = testCase!["text"]!.ToString();
            CoverageLink? expected = testCase["expect"] is { } link
                ? new CoverageLink(link["buildId"]!.ToString(), link["map"]!.GetValue<int>(), link["code"]!.ToString())
                : null;
            Assert.True(expected == CoverageLink.Parse(text), $"{text}: {CoverageLink.Parse(text)}");
        }
        foreach (var testCase in Coverage()["link"]!["cases"]!.AsArray())
            Assert.Equal(new CoverageLink(testCase!["buildId"]!.ToString(), testCase["map"]!.GetValue<int>(), testCase["code"]!.ToString()),
                         CoverageLink.Parse(testCase["expect"]!.ToString()));
    }

    // ---- What a click opens ------------------------------------------------------------

    private static CoverageTabRecord ItemRecord()
    {
        var record = Tab()["itemRecord"]!.DeepClone();
        record["version"] = 1;
        record["page"] = "map.html";
        return CoverageTabRecord.Parse(record.ToJsonString())!;
    }

    /// <summary>
    /// Every case, against a map of <c>itemLayout</c>'s files, folders and
    /// links; and on the real disk, except a case whose page is one of the
    /// layout's links, which only the map lays out.
    /// </summary>
    [Fact]
    public void EveryClickOpensWhatTheContractSays()
    {
        var layout = Tab()["itemLayout"]!;
        var record = ItemRecord();
        var cases = Cases("itemCases");
        Assert.True(cases.Count >= 13, $"itemCases shrank to {cases.Count}");

        string mapped = @"C:\plantoir-not-on-disk\items";
        var map = new LocalSiteFixtures.LinkMap();
        string At(string root, string place) => Path.Combine(root, place.Replace('/', '\\'));
        foreach (var file in layout["files"]!.AsArray())
        {
            map.File(At(mapped, file!.ToString()));
            Directory.CreateDirectory(Path.GetDirectoryName(At(_root, file.ToString()))!);
            File.WriteAllText(At(_root, file.ToString()), "A page.\n");
        }
        foreach (var folder in layout["folders"]!.AsArray())
        {
            map.Folder(At(mapped, folder!.ToString()));
            Directory.CreateDirectory(At(_root, folder.ToString()));
        }
        var linked = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (place, target) in layout["links"]!.AsObject())
        {
            map.Link(At(mapped, place), target!.ToString());
            linked.Add(place);
        }

        int onDisk = 0;
        foreach (var each in cases)
        {
            var testCase = each!;
            var click = testCase["click"]!;
            var link = new CoverageLink(click["buildId"]!.ToString(), click["map"]!.GetValue<int>(), click["code"]!.ToString());
            void Check(string root, ILocalFiles? files)
            {
                string course = Path.Combine(root, "course");
                var outcome = CoverageItem.Resolve(link, record, course, files);
                Assert.True(testCase["expect"]!.ToString() == Written(outcome.Result), $"{Name(testCase)}: {outcome}");
                Assert.Equal(testCase["place"]?.ToString(), outcome.Place);
                Assert.Equal(outcome.Place is null ? null : Path.GetFullPath(At(course, outcome.Place + ".md")), outcome.File);
            }
            Check(mapped, map);
            bool isALink = link.Map < record.Maps.Count && record.Maps[link.Map].Pages.TryGetValue(link.Code, out string? page)
                           && linked.Contains("course/" + page);
            if (isALink) continue;
            Check(_root, null);
            onDisk++;
        }
        Assert.Equal(cases.Count - linked.Count, onDisk);
        Assert.Equal(CoverageItem.Result.Reload, CoverageItem.Resolve(new CoverageLink("x", 0, "A1.1"), null, _root).Result);
    }

    /// <summary>A record's path that Windows would read as another file than it names is refused.</summary>
    [Fact]
    public void APathWindowsWouldReadAnotherWayIsRefused()
    {
        string course = Path.Combine(_root, "course");
        Directory.CreateDirectory(course);
        File.WriteAllText(Path.Combine(_root, "secret.md"), "Not in the course.");
        foreach (string path in new[] { @"..\\secret.md", @"Curriculum/..\\..\\secret.md", "C:/secret.md", "A1.1.md:stream.md", "/secret.md" })
        {
            var record = CoverageTabRecord.Parse(
                """{"version": 1, "buildId": "b", "page": "m.html", "maps": [{"pages": {"A1": "PATH"}}]}""".Replace("PATH", path))!;
            Assert.True(CoverageItem.Resolve(new CoverageLink("b", 0, "A1"), record, course).Result == CoverageItem.Result.Outside, path);
        }
    }

    // ---- The words -----------------------------------------------------------------------

    /// <summary>Back, Forward and Reload in the menu bar never reach a preview that is under another tab.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheMenusBrowserCommandsAreTheWebsiteTabs(bool websiteShows)
    {
        var enabled = SubjectMenuRules.Enabled(new SubjectMenuRules.Situation
        {
            PreviewIsShowing = true, CanGoBack = true, CanGoForward = true,
        }, previewTakesCommands: websiteShows);
        foreach (var item in new[] { SubjectMenuRules.Item.Back, SubjectMenuRules.Item.Forward, SubjectMenuRules.Item.ReloadPage })
            Assert.Equal(websiteShows, enabled.Contains(item));
    }

    private static void SameWords(JsonNode contract, IReadOnlyDictionary<string, string> here)
    {
        var words = contract.AsObject();
        Assert.Equal(words.Select(word => word.Key).OrderBy(key => key, StringComparer.Ordinal),
                     here.Keys.OrderBy(key => key, StringComparer.Ordinal));
        foreach (var (key, sentence) in words) Assert.True(sentence!.ToString() == here[key], $"{key}: \"{here[key]}\"");
    }

    [Fact]
    public void EveryWordAndTrailWordIsTheContracts()
    {
        SameWords(Tab()["words"]!, CoverageTabWording.ByKey);
        SameWords(Tab()["trailWords"]!, CoverageTabTrail.ByKey);
    }

    [Fact]
    public void ASentenceIsSaidWithItsPlacesFilled()
    {
        Assert.Equal("Obsidian is not on this PC, so clicking a code opens nothing.", CoverageTabWording.Sentence("noObsidian"));
        Assert.Contains("The page for A1.1 is", CoverageTabWording.Sentence("pageGone", code: "A1.1"));
        Assert.Equal("Why.", CoverageTabWording.Sentence(CoverageTabWording.RefusedReason, reason: "Why."));
        Assert.Equal("", CoverageTabWording.When(null));
        var moment = new DateTime(2026, 11, 12, 14, 4, 0, DateTimeKind.Local);
        Assert.Contains("2026", CoverageTabWording.When(moment.ToUniversalTime()));
        Assert.Contains(CoverageTabWording.When(moment.ToUniversalTime()),
                        CoverageTabWording.Sentence("asOf", when: CoverageTabWording.When(moment.ToUniversalTime())));
    }

    // ---- The trail ------------------------------------------------------------------------

    [Fact]
    public void TheLookedAtLineCarriesCountsAndStatesOnly()
    {
        CoverageTab.Reading Reading(CoverageTab.RecordKind kind, string? startedNs = null) => new(kind, CoverageTabRecord.Parse("""
            {"version": 1, "buildId": "b", "page": "m.html", "startedNs": STARTED,
             "maps": [{"title": "Curriculum Coverage", "folder": "Curriculum", "expectations": 57, "notYetAddressed": 12,
                       "pages": {"A1.1": "Curriculum/A1.1 Secret Words.md"}},
                      {"title": "College Board Coverage", "folder": "College Board", "expectations": 10, "notYetAddressed": 1, "pages": {}}]}
            """.Replace("STARTED", startedNs ?? "null")), null, _root);

        Assert.Equal("looked at the Coverage tab: 2 maps, 67 expectations, 13 not yet addressed if every page were published; "
                     + "made at an unknown time; pages have changed since; the latest build did not make it again",
                     CoverageTabTrail.LookedText(Reading(CoverageTab.RecordKind.AnotherBuild), CoverageChange.Pages, couldShow: true));
        var made = new DateTime(2026, 11, 12, 14, 4, 0, DateTimeKind.Local);
        string nanoseconds = ((made.ToUniversalTime() - DateTime.UnixEpoch).Ticks * 100).ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.EndsWith("; made 2026-11-12 14:04",
                        CoverageTabTrail.LookedText(Reading(CoverageTab.RecordKind.ThisBuild, nanoseconds), CoverageChange.None, couldShow: true));

        var words = Tab()["trailWords"]!;
        string Looked(CoverageTab.RecordKind kind) =>
            CoverageTabTrail.LookedText(new CoverageTab.Reading(kind, null, null, _root), CoverageChange.None, couldShow: true);
        string Expected(string key) => words["looked"]!.ToString().Replace("{what}", words[key]!.ToString());
        Assert.Equal(Expected("noMapYet"), Looked(CoverageTab.RecordKind.NoRecord));
        Assert.Equal(Expected("otherVersion"), Looked(CoverageTab.RecordKind.OtherVersion));
        Assert.Equal(Expected("noCurriculum"), Looked(CoverageTab.RecordKind.NoMaps));
        Assert.Equal(words["couldNotShow"]!.ToString(),
                     CoverageTabTrail.LookedText(Reading(CoverageTab.RecordKind.ThisBuild), CoverageChange.None, couldShow: false));
    }

    /// <summary>The click's own words go through the Obsidian route's one line; a page read from the preview keeps its own.</summary>
    [Fact]
    public void TheObsidianRouteWritesTheClicksWords()
    {
        var page = new PreviewedPageSource.Page(@"C:\c\Curriculum\A1.1.md", "Curriculum/A1.1", Hidden: false);
        Assert.Equal("clicked", PreviewedPageSource.TrailWords(page with { ChosenTrailWords = "clicked" }));
        Assert.Equal(PreviewedPageSource.TrailOpened.Replace("{place}", "Curriculum/A1.1"), PreviewedPageSource.TrailWords(page));
    }

    [Fact]
    public void AClicksLineSaysWhatWasAskedOrWhyNothingOpened()
    {
        var words = Tab()["trailWords"]!;
        string DidNot(string why) => words["didNotOpen"]!.ToString().Replace("{code}", "A1.2").Replace("{why}", words[why]!.ToString());
        string Line(CoverageItem.Result result) => CoverageTabTrail.ClickText(new CoverageItem.Outcome(result), "A1.2");
        Assert.Equal(DidNot("whyGone"), Line(CoverageItem.Result.Gone));
        Assert.Equal(DidNot("whyOutside"), Line(CoverageItem.Result.Outside));
        Assert.Equal(DidNot("whyOlder"), Line(CoverageItem.Result.Reload));
        Assert.Equal(DidNot("whyNotListed"), Line(CoverageItem.Result.NotListed));
        Assert.Equal(DidNot("whyNoObsidian"), CoverageTabTrail.DidNotOpenText("A1.2", "whyNoObsidian"));
        Assert.Equal("asked Obsidian to open Curriculum/A1.1, curriculum expectation A1.1, from the Coverage tab",
                     CoverageTabTrail.ClickText(new CoverageItem.Outcome(CoverageItem.Result.Open, @"C:\c\Curriculum\A1.1.md", "Curriculum/A1.1"), "A1.1"));
    }

    // ---- The keyboard, and the names at the top of the course (#811) -------------

    /// <summary>A button that can no longer be pressed never keeps the keyboard; one that still can is left alone.</summary>
    [Theory]
    [InlineData(false, false, CoverageTabDisplay.FaceKind.Map, false, CoverageTabDisplay.KeyboardGoes.Nowhere)]
    [InlineData(false, true, CoverageTabDisplay.FaceKind.Map, true, CoverageTabDisplay.KeyboardGoes.Nowhere)]
    [InlineData(true, false, CoverageTabDisplay.FaceKind.Empty, true, CoverageTabDisplay.KeyboardGoes.Nowhere)]
    [InlineData(false, true, CoverageTabDisplay.FaceKind.Map, false, CoverageTabDisplay.KeyboardGoes.ToTheCoverageTab)]
    [InlineData(true, false, CoverageTabDisplay.FaceKind.Empty, false, CoverageTabDisplay.KeyboardGoes.ToTheCoverageTab)]
    [InlineData(true, false, CoverageTabDisplay.FaceKind.Map, true, CoverageTabDisplay.KeyboardGoes.ToTheOtherButton)]
    [InlineData(false, true, CoverageTabDisplay.FaceKind.Empty, true, CoverageTabDisplay.KeyboardGoes.ToTheOtherButton)]
    [InlineData(true, false, CoverageTabDisplay.FaceKind.Map, false, CoverageTabDisplay.KeyboardGoes.ToTheCoverageTab)]
    [InlineData(false, true, CoverageTabDisplay.FaceKind.CannotShow, false, CoverageTabDisplay.KeyboardGoes.ToTheCoverageTab)]
    public void AGreyedButtonNeverKeepsTheKeyboard(bool onMakeTheMap, bool onMakeAgain, CoverageTabDisplay.FaceKind shows,
                                                   bool canBePressed, CoverageTabDisplay.KeyboardGoes goes) =>
        Assert.Equal(goes, CoverageTabDisplay.KeyboardAfter(onMakeTheMap, onMakeAgain, shows, canBePressed));

    /// <summary>The names are read as written; anything but a list of text is a record without them.</summary>
    [Theory]
    [InlineData("""["Welcome.md", "Caf\u00e9"]""", new[] { "Welcome.md", "Caf\u00e9" })]
    [InlineData("[]", new string[0])]
    [InlineData("null", null)]
    [InlineData("""["Welcome.md", 3]""", null)]
    [InlineData("\"Welcome.md\"", null)]
    public void TheNamesAtTheTopAreReadAsWritten(string written, string[]? names)
    {
        var record = CoverageTabRecord.Parse("""{"version": 1, "buildId": "b", "page": "m.html", "topNames": NAMES}""".Replace("NAMES", written))!;
        Assert.Equal(names, record.TopNames);
    }
}
