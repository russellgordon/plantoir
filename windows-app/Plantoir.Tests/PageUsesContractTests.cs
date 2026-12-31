using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #1194: whether a tip about something written on a page has been used, read
/// from the pages, against <c>contracts/shared-rules.json</c> →
/// <c>tips.subjectTips.usedInPages</c>, <c>videoEmbeds.cases</c>,
/// <c>modelFences</c> and <c>codeRunnerBlocks.fences</c>.
/// </summary>
public sealed class PageUsesContractTests : IDisposable
{
    // ---- Stored properties -----------------------------------------------------------

    private const string Handout = "printAPageAsAHandout";
    private const string HandoutPage = "---\nprintable: true\n---\n1. Factor x² + 5x + 6.\n";

    private static readonly DateTime CountingBegan = new(2027, 2, 1, 14, 30, 0, DateTimeKind.Utc);

    private readonly string _folder = Directory.CreateTempSubdirectory("plantoir-1194-uses-").FullName;

    // ---- Computed properties ---------------------------------------------------------

    private static JsonNode Rules => ContractLoader.LoadJson("shared-rules.json");

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch (IOException) { }
    }

    private static byte[] Bytes(string text) => new UTF8Encoding(false).GetBytes(text);

    /// <summary>A course of the working folder, with one page changed <paramref name="minutesAfter"/> counting began.</summary>
    private string CourseWithAPage(string code, string page, int minutesAfter = 5, bool isKeptForReference = false)
    {
        string course = Path.Combine(_folder, "courses", code);
        Directory.CreateDirectory(Path.Combine(course, "Concepts"));
        var settings = new JsonObject { ["course_code"] = code, ["section_numbers"] = new JsonArray(1) };
        if (isKeptForReference) settings["kept_for_reference"] = true;
        File.WriteAllText(Path.Combine(course, "course_config.json"), settings.ToJsonString());
        string path = Path.Combine(course, "Concepts", "Page.md");
        File.WriteAllBytes(path, Bytes(page));
        File.SetLastWriteTimeUtc(path, CountingBegan.AddMinutes(minutesAfter));
        return course;
    }

    private static void Record(string course, string page)
    {
        string record = PagesAsTheyCame.RecordPath(course);
        Directory.CreateDirectory(Path.GetDirectoryName(record)!);
        File.WriteAllBytes(record, PagesAsTheyCame.Adding([PagesAsTheyCame.DigestOf(Bytes(page))!], null)!);
    }

    private bool IsUsed(string tipId = Handout) => PageUses.IsUsed(new PagesToRead(tipId, _folder, CountingBegan));

    /// <summary>MUST FAIL with a formula shown as code taken for one, and with the setting for programs not asked.</summary>
    [Fact]
    public void EveryPageHoldsWhatTheContractSays()
    {
        var cases = Rules["tips"]!["subjectTips"]!["usedInPages"]!["holdsCases"]!.AsArray();
        Assert.True(cases.Count >= 19, $"{cases.Count} cases");
        foreach (JsonNode? one in cases)
        {
            byte[] page = Bytes((string)one!["page"]!);
            var held = PageUses.TipsReadFromPages.Where(id => PageUses.Holds(id, page)).Order(StringComparer.Ordinal).ToList();
            var expected = one["expect"]!.AsArray().Select(id => (string)id!).Order(StringComparer.Ordinal).ToList();
            Assert.True(expected.SequenceEqual(held), $"{(string?)one["name"]}: holds [{string.Join(", ", held)}]");
        }
    }

    /// <summary>
    /// Every tip whose use the contract reads from the pages has a reader here,
    /// but one that waits for its feature: the piece that takes
    /// <c>waitsFor</c> out adds it. MUST FAIL with a reader gone.
    /// </summary>
    [Fact]
    public void EveryTipReadFromPagesHasAReaderOnceItsFeatureIsThere()
    {
        var waiting = SubjectTips.All.Where(tip => tip.WaitsFor is not null).Select(tip => tip.Id).ToHashSet();
        var read = Rules["tips"]!["subjectTips"]!["usedInPages"]!["holds"]!.AsObject().Select(row => row.Key).ToList();
        Assert.NotEmpty(read);
        Assert.Equal(read.Where(id => !waiting.Contains(id)).Order(StringComparer.Ordinal),
                     PageUses.TipsReadFromPages.Where(id => !waiting.Contains(id)).Order(StringComparer.Ordinal));
        Assert.False(PageUses.IsReadFromPages("showDatesInFrench"));
    }

    /// <summary>
    /// Each case made as real pages of a real course (<c>countsCases</c>). Who
    /// typed the page is nowhere on it, so nothing can ask. MUST FAIL with a
    /// ready-made page as it came counting, with a page last changed before
    /// counting began counting, and with a course kept for reference counting.
    /// </summary>
    [Fact]
    public void EveryPageCountsAsTheContractSays()
    {
        JsonNode rules = Rules["tips"]!["subjectTips"]!["usedInPages"]!;
        JsonObject defaults = rules["countsDefaults"]!.AsObject();
        var cases = rules["countsCases"]!.AsArray();
        Assert.True(cases.Count >= 6, $"{cases.Count} cases");
        foreach (JsonNode? one in cases)
        {
            JsonObject given = one!["given"]!.AsObject();
            Assert.All(given, fact => Assert.True(defaults.ContainsKey(fact.Key), fact.Key));
            bool Fact(string name) => (bool)(given[name] ?? defaults[name])!;
            string course = CourseWithAPage("SCH3U", HandoutPage, Fact("changedSinceCountingBegan") ? 5 : -5, Fact("courseIsKeptForReference"));
            if (Fact("putThereByPlantoir")) Record(course, Fact("isAsItCame") ? HandoutPage : "---\ntitle: Water\n---\nWater.\n");
            Assert.True((bool)one["expect"]! == IsUsed(), (string?)one["name"]);
            Directory.Delete(course, recursive: true);
        }
    }

    /// <summary>Any course of the working folder counts, and a page that does not is passed over for one that does.</summary>
    [Fact]
    public void ThePagesOfEveryCourseAreRead()
    {
        Record(CourseWithAPage("ICS3U", HandoutPage), HandoutPage);
        Assert.False(IsUsed());
        CourseWithAPage("SCH3U", HandoutPage);
        Assert.True(IsUsed());
        Assert.False(IsUsed("addAGeoGebraSketch"));
    }

    /// <summary>Published, or given a date, a ready-made page is still as it came; one word changed, it counts.</summary>
    [Fact]
    public void PublishingAReadyMadePageIsNotUseAndChangingItIs()
    {
        const string ready = "---\ntitle: Water\npublish: false\n---\nWater is $\\ce{H2O}$.\n";
        Record(CourseWithAPage("SCH3U", ready.Replace("publish: false", "publish: true")), ready);
        Assert.False(IsUsed("writeChemicalFormulas"));
        CourseWithAPage("SCH3U", ready.Replace("Water is", "This is"));
        Assert.True(IsUsed("writeChemicalFormulas"));
    }

    /// <summary>A page that cannot be read holds nothing, and a folder with no courses is read as none.</summary>
    [Fact]
    public void APageThatCannotBeReadHoldsNothing()
    {
        Assert.False(IsUsed());
        string page = Path.Combine(CourseWithAPage("SCH3U", HandoutPage), "Concepts", "Page.md");
        using (new FileStream(page, FileMode.Open, FileAccess.Read, FileShare.None)) Assert.False(IsUsed());
        Assert.True(IsUsed());
    }

    /// <summary>
    /// A page kept online only is never opened, which would bring it down: the
    /// Offline mark, which any program may set, is one of the three that say
    /// so. MUST FAIL with the marks not asked.
    /// </summary>
    [Fact]
    public void APageKeptOnlineOnlyIsNeverOpened()
    {
        string page = Path.Combine(CourseWithAPage("SCH3U", HandoutPage), "Concepts", "Page.md");
        File.SetAttributes(page, FileAttributes.Offline);
        File.SetLastWriteTimeUtc(page, CountingBegan.AddMinutes(5));
        Assert.True(OneDriveFile.IsOnlineOnly(File.GetAttributes(page)), "the mark did not stay");
        Assert.False(IsUsed());
        File.SetAttributes(page, FileAttributes.Normal);
        Assert.True(IsUsed());
    }

    /// <summary>The website's own cases: a video is held exactly where the site makes a player. MUST FAIL with a link taken for a picture.</summary>
    [Fact]
    public void AVideoIsHeldWhereTheSiteMakesAPlayer()
    {
        var cases = Rules["videoEmbeds"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 100, $"{cases.Count} cases");
        var wrong = new List<string>();
        foreach (JsonNode? one in cases)
        {
            bool held = PageUses.Holds("putAVideoOnAPage", Bytes((string)one!["page"]!));
            if (held != one["expect"]!.AsObject().ContainsKey("player")) wrong.Add($"{(string?)one["name"]}: {held}");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        Assert.False(PageUses.Holds("putAVideoOnAPage", Bytes("Type `![](https://vimeo.com/76979871)`.\n")));
    }

    /// <summary>
    /// The website's own cases: a 3D model is held exactly where the site
    /// shows one, from its file's name or from a block. MUST FAIL with a model
    /// in a table's row, or in code, taken for one.
    /// </summary>
    [Fact]
    public void AModelIsHeldWhereTheSiteShowsOne()
    {
        JsonNode embeds = Rules["modelFences"]!["embeds"]!;
        Assert.Equal(embeds["named"]!.AsArray().Select(kind => (string)kind!), ModelEmbeds.Kinds);
        var named = embeds["cases"]!.AsArray();
        Assert.True(named.Count >= 12, $"{named.Count} cases");
        foreach (JsonNode? one in named)
        {
            bool held = PageUses.Holds("showA3DModel", Bytes((string)one!["page"]!));
            Assert.True(held == (one["becomes"] is not null), $"{(string?)one["name"]}: {held}");
        }
        var blocks = Rules["modelFences"]!["fences"]!["cases"]!.AsArray();
        Assert.True(blocks.Count >= 6, $"{blocks.Count} cases");
        foreach (JsonNode? one in blocks)
        {
            bool held = PageUses.Holds("showA3DModel", Bytes((string)one!["page"]!));
            Assert.True(held == (one["found"]!.AsArray().Count > 0), $"{(string?)one["name"]}: {held}");
        }
        Assert.False(PageUses.Holds("showA3DModel", Bytes("<!-- ![[phone-stand.stl]] -->\n")));
        Assert.False(PageUses.Holds("showA3DModel", Bytes("---\ncover: \"![[phone-stand.stl]]\"\n---\nText.\n")));
    }

    /// <summary>
    /// A music course's tip comes at last (#679's page of Help is there), and
    /// stays away once a page has a tune, under either name the site draws.
    /// MUST FAIL with the tip waiting, and with either name not read.
    /// </summary>
    [Fact]
    public void AMusicCourseGetsItsTipAndATuneOnAPageIsItsUse()
    {
        const string music = "writeMusicStudentsCanHear";
        var place = new SubjectTipPlace("AMU1O", ClassPageScheme.UnitDay, false, "en-US", SubjectTipSelection.Section, true);
        Assert.Equal(music, SubjectTips.PlaceReady(place));
        Assert.True(PageUses.IsReadFromPages(music));

        var languages = Rules["musicFences"]!["fences"]!["languages"]!.AsArray().Select(name => (string)name!).ToList();
        Assert.Equal(new[] { "abc", "music-abc" }, languages);
        foreach (string language in languages)
        {
            CourseWithAPage("AMU1O", $"```{language}\nX:1\nK:G\nG A B c|]\n```\n");
            Assert.True(IsUsed(music), language);
        }
        CourseWithAPage("AMU1O", "Bring your flute.\n");
        Assert.False(IsUsed(music));
    }

    /// <summary>The website's own cases: which blocks run, and where on a page one may sit. MUST FAIL with the word run found inside another.</summary>
    [Fact]
    public void AProgramIsHeldWhereTheSiteRunsOne()
    {
        JsonNode rules = Rules["codeRunnerBlocks"]!;
        Assert.Equal(rules["languages"]!.AsArray().Select(row => (string)row!["fence"]!), CodeRunnerBlocks.Languages);
        var fences = rules["fences"]!["cases"]!.AsArray();
        Assert.NotEmpty(fences);
        foreach (JsonNode? one in fences)
        {
            bool runs = CodeRunnerBlocks.Runs((string)one!["lang"]! + " " + (string)one["meta"]!);
            Assert.True((bool)one["runner"]! == (runs && (bool)one["optedIn"]!), (string?)one["name"]);
        }
        var shapes = rules["fences"]!["pageShapes"]!["cases"]!.AsArray();
        Assert.NotEmpty(shapes);
        foreach (JsonNode? one in shapes)
            Assert.True((int)one!["runners"]! > 0 == CodeRunnerBlocks.AreOn((string)one["page"]!), (string?)one["name"]);
    }

    /// <summary>A setting that is quoted, or off, opts nothing in (<c>pageOptIns</c>).</summary>
    [Fact]
    public void ASettingIsReadAsTheBuildReadsIt()
    {
        JsonNode optIns = ContractLoader.LoadJson("file-formats.json")["pageOptIns"]!;
        foreach ((string name, string list) in new[] { ("printable", "readingCases"), ("codeRunner", "codeRunnerReadingCases") })
        {
            var cases = optIns[list]!["cases"]!.AsArray();
            Assert.NotEmpty(cases);
            foreach (JsonNode? one in cases)
            {
                string lines = string.Join('\n', one!["lines"]!.AsArray().Select(line => (string)line!));
                Assert.True((bool)one["optsIn"]! == PagesAsTheyCame.IsOn(name, $"---\n{lines}\n---\nText.\n"), lines);
            }
        }
    }

    /// <summary>A timeline by its first line, past the diagram's own settings and comments; a word further down is not one.</summary>
    [Theory]
    [InlineData("---\ntitle: Atoms\n---\ntimeline\n    1803 : Dalton", true)]
    [InlineData("%%{init: {'theme': 'base'}}%%\ntimeline\n    1803 : Dalton", true)]
    [InlineData("%% Models of the atom\n\n  timeline\n    1803 : Dalton", true)]
    [InlineData("graph LR\n    timeline --> B", false)]
    [InlineData("---\ntitle: A timeline\n---\npie", false)]
    public void ATimelineIsKnownByItsFirstLine(string diagram, bool expected) =>
        Assert.Equal(expected, PageUses.Holds("drawATimeline", Bytes($"```mermaid\n{diagram}\n```\n")));
}
