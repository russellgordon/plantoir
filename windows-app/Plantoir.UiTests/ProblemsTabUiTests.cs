using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// A section's Problems tab, its marker and its line in the band (#734, the mac's #717),
/// driven through the real window: what no unit test can see — that the line
/// reaches the screen mid-build with the contract's words, that Show opens the
/// tab and puts the keyboard in the table, that every box, header and button
/// has a name a screen reader can say, that the covered page leaves the Tab
/// order, that the sidebar's warning says why, and that a clean build takes
/// all of it away. The rules are pinned by <c>SectionProblemsContractTests</c>
/// and <c>SectionProblemsStoreTests</c> in Plantoir.Tests.
/// </summary>
/// <remarks>
/// Two kinds of fixture. The two previews build for real (a missing Media
/// folder, and a shared page whose settings cannot be read — deterministic,
/// no engine), into the real builds root, which <c>DrivenApp</c> deletes.
/// The others SEED a record where the launchers would have written it, which
/// is how a build the window did not watch (the MCP server's, a terminal's,
/// a scheduled one) reaches it — and is quick.
/// </remarks>
[Collection("drives the real app")]
public class ProblemsTabUiTests
{
    private const string Code = "MPM2D";
    private static readonly TimeSpan LongEnough = TimeSpan.FromMinutes(10);
    private static readonly UTF8Encoding Utf8 = new(false);

    private static JsonNode Words => EndToEnd.Contract()["sectionProblems"]!["words"]!;

    private static string Word(string key, params (string, string)[] fills) => EndToEnd.Say(Words[key]!, fills);

    /// <summary>A measurement: to the console, and to PLANTOIR_UI_MEASURE_FILE when it is set (a passing test's console is not shown).</summary>
    private static void Measured(string what)
    {
        Console.WriteLine("MEASURED: " + what);
        if (Environment.GetEnvironmentVariable("PLANTOIR_UI_MEASURE_FILE") is { Length: > 0 } file)
            try { File.AppendAllText(file, $"{DateTime.Now:HH:mm:ss} {what}{Environment.NewLine}"); } catch { }
    }

    /// <summary>Read beside the app, which may be writing a line at that moment.</summary>
    private static string TrailOf(DrivenApp app) => MenuBar.Trail(app);

    /// <summary>The dialog on screen named <paramref name="title"/>; any other ordinary dialog met meanwhile is answered with Close and noted.</summary>
    private static AutomationElement WaitForDialog(DrivenApp app, string title, TimeSpan within)
    {
        AutomationElement? found = null;
        app.WaitAnsweringDialogs(() => (found = app.OpenDialog()) is { } d && d.Name == title, within, except: title);
        return found is { } dialog && dialog.Name == title
            ? dialog
            : throw new Xunit.Sdk.XunitException($"the dialog \"{title}\" never appeared." + app.AnsweredSoFar
                                                 + NewCourseWizardUiTests.ConsoleTail(app));
    }

    /// <summary>Presses Preview until it has really started (its face reads Stop Preview): a press while the folder is still being made ready does nothing.</summary>
    private static void StartThePreview(DrivenApp app)
    {
        for (int attempt = 1; attempt <= 3; attempt++)
        {
            var button = app.Find("previewButton", "the Preview button");
            if (button.IsEnabled) button.AsButton().Invoke();
            if (Retry.WhileFalse(() => app.Find("previewButton", "the Preview button").Name == "Stop Preview" || app.OpenDialog() is not null,
                                 TimeSpan.FromSeconds(20)).Result)
                return;
        }
        throw new Xunit.Sdk.XunitException("Preview never started: " + app.Find("previewButton", "the Preview button").HelpText);
    }

    private static AutomationElement Button(AutomationElement dialog, string id) =>
        dialog.FindFirstDescendant(cf => cf.ByAutomationId(id)) ?? throw new Xunit.Sdk.XunitException($"the dialog has no {id}");

    /// <summary>
    /// Whether the element is SHOWN: in the tree and on screen. A collapsed
    /// SelectorBar's items are still listed by UI Automation, marked off
    /// screen (measured here), so presence alone says nothing.
    /// </summary>
    private static bool Showing(DrivenApp app, string id)
    {
        try { return app.FindOrNull(id, TimeSpan.FromMilliseconds(200)) is { } found && !found.IsOffscreen; }
        catch { return false; }
    }

    /// <summary>An element's ItemStatus, empty when it has none (UI Automation reports an empty one as not supported).</summary>
    private static string Status(AutomationElement? element)
    {
        try { return element?.Properties.ItemStatus.ValueOrDefault ?? ""; } catch { return ""; }
    }

    /// <summary>
    /// Whether a section's row shows the glasses (#1089): by the mark's own id,
    /// or, should Windows not list a PathIcon for screen readers, by the
    /// words the row itself says.
    /// </summary>
    private static bool ShowsTheGlasses(DrivenApp app, int section)
    {
        if (app.FindOrNull($"previewOpenMark-{Code}-section{section}", TimeSpan.FromMilliseconds(200)) is not null) return true;
        try
        {
            return app.FindOrNull($"sidebar-{Code}-section{section}", TimeSpan.FromMilliseconds(200)) is { } row
                   && row.HelpText.Contains(SectionRowMarkWording.PreviewOpen, StringComparison.Ordinal);
        }
        catch { return false; }
    }

    private static bool IsSelected(DrivenApp app, string id) =>
        app.FindOrNull(id, TimeSpan.FromMilliseconds(300)) is { } item
        && item.Patterns.SelectionItem.IsSupported && item.Patterns.SelectionItem.Pattern.IsSelected.Value;

    private static string FocusedId(DrivenApp app)
    {
        try { return app.Window.Automation.FocusedElement()?.AutomationId ?? ""; } catch { return ""; }
    }

    /// <summary>The ids of the focused element and every parent above it, up to the window.</summary>
    private static List<string> FocusedAndAbove(DrivenApp app)
    {
        var ids = new List<string>();
        try
        {
            var walker = app.Window.Automation.TreeWalkerFactory.GetControlViewWalker();
            for (var node = app.Window.Automation.FocusedElement(); node is not null; node = walker.GetParent(node))
            {
                ids.Add(node.Properties.AutomationId.ValueOrDefault ?? "");
                if (ids.Count > 40) break;
            }
        }
        catch { }
        return ids;
    }

    // ---- 1. A real preview, a missing Media folder --------------------------

    /// <summary>
    /// The band's line comes up MID-build with the contract's words, and no dialog;
    /// Show opens the Problems tab with the keyboard on the row; the row, its
    /// box, its repair and the sort headers are named; Space ticks it; the
    /// sidebar's warning and the row's help say why; the covered page leaves
    /// the Tab order and is the same page when Website comes back; the repair
    /// in the row puts the folder back, Preview Again builds clean, and the
    /// tab, its bar and the warning go — with no line left.
    /// </summary>
    [UiFact]
    public void APreviewThatFindsAProblemShowsALine_ShowOpensTheTab_AndACleanBuildTakesItAway()
    {
        string front = EndToEnd.Marker("Front");
        using var app = new DrivenApp(courses =>
        {
            string dir = EndToEnd.WriteCourse(courses, Code, "Maths", new[] { "Concepts" },
                                              frontPage: $"---\ntitle: {Code}\n---\n# {front}\n");
            Directory.Delete(Path.Combine(dir, "Media"));
        });
        app.SelectSection(Code, 1);
        app.WillServe(Code, 1);
        string title = Word("bandOne", ("course", Code), ("section", "1"));

        var clock = Stopwatch.StartNew();
        StartThePreview(app);
        Assert.Equal(title, app.FindOrNull("newProblemsLine", LongEnough)?.Name);
        Measured($"the line was on screen {clock.Elapsed.TotalSeconds:0.0} s after Preview was pressed.");
        Assert.Null(app.OpenDialog());
        Assert.Equal(Word("show"), app.Find("newProblemsShow", "Show").Name);
        Assert.Equal(SectionProblemsWording.DismissNamed(title), app.Find("newProblemsDismiss", "Dismiss").Name);
        string repairTitle = SiteHealthRepair.ButtonTitle(new[] { new SiteHealthFinding("mediaFolderMissing", "", "", true, Code, 1) })!;

        app.Find("newProblemsShow", "Show").AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => IsSelected(app, "sectionTabProblems"), DrivenApp.LongEnough).Result, "Show did not select the Problems tab");
        Assert.Null(app.FindOrNull("newProblemsLine", TimeSpan.FromSeconds(1)));
        const string RowId = "problemRow-mediaFolderMissing";
        var row = app.Find(RowId, "the Media folder's row");
        Assert.Contains(SectionProblemsWording.LabelOfKind("mediaFolderMissing"), row.Name);
        Assert.Contains(Word("wholeCourse"), row.Name);
        // Chosen as the tab opens, and explained below the list (#1235).
        var explained = app.Find("problemExplanation", "the explanation");
        Assert.Contains($"The Media folder for {Code} is not there.", DrivenApp.TextsUnder(explained));
        Assert.Contains(Word("wholeCourse"), DrivenApp.TextsUnder(explained));
        Assert.True(Retry.WhileFalse(() => FocusedAndAbove(app).Contains(RowId), DrivenApp.LongEnough).Result,
                    $"after Show the keyboard is on the problem's row; it was on {string.Join(" < ", FocusedAndAbove(app))}");

        // Names a screen reader says.
        var box = app.Find("problemTick-mediaFolderMissing", "the row's box");
        Assert.StartsWith(Word("columnIncluded") + ":", box.Name);
        Assert.Contains(SectionProblemsWording.LabelOfKind("mediaFolderMissing"), box.Name);
        var repair = app.Find("problemRepair-mediaFolderMissing", "the row's repair button");
        Assert.StartsWith(repairTitle + ":", repair.Name);
        Assert.Contains(Word("wholeCourse"), repair.Name);
        foreach (string column in new[] { "Kind", "Page", "FirstFound" })
            Assert.False(string.IsNullOrWhiteSpace(app.Find("problemsSort-" + column, column + "'s header").Name));
        Assert.Equal("sorted ascending", Status(app.Find("problemsSort-Kind", "Kind's header")));
        app.Find("problemsSort-Page", "Page's header").AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => Status(app.Find("problemsSort-Page", "Page's header")) == "sorted ascending", DrivenApp.LongEnough).Result);
        Assert.Equal("", Status(app.Find("problemsSort-Kind", "Kind's header")));
        app.Find("problemsSort-Page", "Page's header").AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => Status(app.Find("problemsSort-Page", "Page's header")) == "sorted descending", DrivenApp.LongEnough).Result);

        // Space on the row flips its box and says so.
        // Focus, not a click: the middle of the row is its Problem cell, whose
        // repair button a click could press.
        app.Find(RowId, "the Media folder's row").Focus();
        Keyboard.Type(VirtualKeyShort.SPACE);
        Assert.True(Retry.WhileFalse(() => Status(app.Find(RowId, "the row")) == "not ticked", DrivenApp.LongEnough).Result, "Space unticked the row");
        Assert.Equal(ToggleState.Off, app.Find("problemTick-mediaFolderMissing", "the box").AsCheckBox().ToggleState);
        Keyboard.Type(VirtualKeyShort.SPACE);
        Assert.True(Retry.WhileFalse(() => Status(app.Find(RowId, "the row")) == "ticked", DrivenApp.LongEnough).Result, "Space ticked it again");

        // Tab from the row reaches its repair button (review item 5): a focus walk.
        string? repairReached = null;
        var walked = new List<string>();
        for (int press = 0; press < 6 && repairReached is null; press++)
        {
            app.MoveTheKeyboard(VirtualKeyShort.TAB);
            walked.Add(FocusedId(app));
            if (FocusedAndAbove(app).Contains("problemRepair-mediaFolderMissing")) repairReached = FocusedId(app);
        }
        Measured($"Tab from the row walked: {string.Join(" > ", walked)}.");
        Assert.True(repairReached is not null, $"Tab never reached the row's repair button; it walked {string.Join(" > ", walked)}");

        // The covered page: served meanwhile, out of the Tab order while
        // Problems shows, and the same page when Website comes back.
        Assert.True(app.WaitAnsweringDialogs(() => EndToEnd.ServedFrontPage(front) is not null, LongEnough),
                    "the preview was never served" + app.AnsweredSoFar);
        // The sidebar: one mark at a time (#1089), and an open preview's comes before the warning.
        Assert.True(Retry.WhileFalse(() => ShowsTheGlasses(app, 1), DrivenApp.LongEnough).Result, "Section 1's row never showed the glasses");
        Assert.False(Showing(app, $"problemsBadge-{Code}-section1"), "one mark at a time");
        Assert.Contains("Preview is open", app.Find($"sidebar-{Code}-section1", "the section's row").HelpText);
        app.ClickOnceShown("sectionTabWebsite", "the Website tab");
        Assert.True(Retry.WhileFalse(() => Status(app.FindOrNull("openInBrowserButton")).StartsWith("loaded 200", StringComparison.Ordinal),
                                     LongEnough).Result, "the preview never loaded");
        string loaded = Status(app.Find("openInBrowserButton", "Open in Browser"));
        for (int round = 1; round <= 3; round++)
        {
            app.ClickOnceShown("sectionTabProblems", "the Problems tab");
            Assert.True(Retry.WhileFalse(() => app.FindOrNull("previewWebView", TimeSpan.FromMilliseconds(200)) is null, DrivenApp.LongEnough).Result,
                        "the covered web view left the UI Automation tree");
            for (int press = 0; press < 12; press++)
            {
                app.MoveTheKeyboard(VirtualKeyShort.TAB);
                Assert.DoesNotContain("previewWebView", FocusedAndAbove(app));
            }
            app.ClickOnceShown("sectionTabWebsite", "the Website tab");
            Assert.NotNull(app.FindOrNull("previewWebView", DrivenApp.LongEnough));
            Assert.Equal(loaded, Status(app.Find("openInBrowserButton", "Open in Browser")));
        }

        // The repair in the row: the folder comes back; Preview Again builds clean.
        app.ClickOnceShown("sectionTabProblems", "the Problems tab");
        app.Find("problemRepair-mediaFolderMissing", "the row's repair button").AsButton().Invoke();
        var outcome = Retry.WhileNull(() => app.OpenDialog(), DrivenApp.LongEnough).Result
                      ?? throw new Xunit.Sdk.XunitException("the repair said nothing");
        Assert.True(Directory.Exists(Path.Combine(app.WorkspacePath, "courses", Code, "Media")), "the repair put the Media folder back");
        Button(outcome, "PrimaryButton").AsButton().Invoke();   // Preview Again
        Assert.True(app.WaitAnsweringDialogs(() => !Showing(app, "sectionTabWebsite"), LongEnough),
                    "a clean build took the tab bar away" + app.AnsweredSoFar);
        Assert.Null(app.FindOrNull("newProblemsLine", TimeSpan.FromSeconds(1)));
        Assert.True(Retry.WhileFalse(() => !Showing(app, $"problemsBadge-{Code}-section1"), DrivenApp.LongEnough).Result,
                    "the section's warning went with the clean build");

        string trail = TrailOf(app);
        Assert.Contains($"{Code}/1 · the preview found 1 new and 0 fewer problems (new: mediaFolderMissing; gone: none)", trail);
        Assert.Contains($"{Code}/1 · answered the line about new problems: Show", trail);
        Assert.Contains($"{Code}/1 · the preview found 0 new and 1 fewer problems (new: none; gone: mediaFolderMissing)", trail);
    }

    /// <summary>
    /// The page under the Problems tab keeps its place: a long front page
    /// scrolled part-way down reads the same scroll, the same page and the
    /// same Back state after Problems and Website three times each way. Read
    /// through the page's own scroll pattern, which the web view hands to UI
    /// Automation.
    /// </summary>
    [UiFact]
    public void TheCoveredPageKeepsItsPageAndItsScroll()
    {
        string front = EndToEnd.Marker("Long");
        var body = new StringBuilder($"# {front}\n\n");
        for (int paragraph = 1; paragraph <= 250; paragraph++) body.Append($"Paragraph {paragraph} of a long front page.\n\n");
        using var app = new DrivenApp(courses =>
        {
            string dir = EndToEnd.WriteCourse(courses, Code, "Maths", new[] { "Concepts" },
                                              frontPage: $"---\ntitle: {Code}\n---\n{body}");
            Directory.Delete(Path.Combine(dir, "Media"));
        });
        app.SelectSection(Code, 1);
        app.WillServe(Code, 1);
        StartThePreview(app);
        Assert.True(app.WaitAnsweringDialogs(() => Status(app.FindOrNull("openInBrowserButton", TimeSpan.FromMilliseconds(300)))
                                                       .StartsWith("loaded 200", StringComparison.Ordinal), LongEnough),
                    "the preview never loaded" + app.AnsweredSoFar);
        AutomationElement Document() =>
            Retry.WhileNull(() => app.FindOrNull("previewWebView", TimeSpan.FromSeconds(2))?
                                    .FindFirstDescendant(cf => cf.ByControlType(ControlType.Document)),
                            DrivenApp.LongEnough).Result
            ?? throw new Xunit.Sdk.XunitException("the web view hands no document to UI Automation");
        var page = Document();
        Assert.True(page.Patterns.Scroll.IsSupported, "the page's scroll is readable");
        page.Patterns.Scroll.Pattern.SetScrollPercent(-1, 60);
        double PercentDown() => Document().Patterns.Scroll.Pattern.VerticalScrollPercent.Value;
        // Part-way down AND at rest: two looks in a row that read the same.
        // A place read while the page still moves is not the place it is left at.
        double before = -1;
        DrivenApp.Until(() =>
        {
            double now = PercentDown();
            bool isAtRest = now > 30 && Math.Abs(now - before) < 0.01;
            before = now;
            return isAtRest;
        }, "the page never came to rest part-way down");
        string loaded = Status(app.Find("openInBrowserButton", "Open in Browser"));
        bool back = app.Find("previewBackButton", "Back").IsEnabled;
        for (int round = 1; round <= 3; round++)
        {
            app.ClickOnceShown("sectionTabProblems", "the Problems tab");
            Assert.True(Retry.WhileFalse(() => app.FindOrNull("previewWebView", TimeSpan.FromMilliseconds(200)) is null, DrivenApp.LongEnough).Result);
            app.ClickOnceShown("sectionTabWebsite", "the Website tab");
            Assert.NotNull(app.FindOrNull("previewWebView", DrivenApp.LongEnough));
            // The page may be put back where it was a moment after it is drawn.
            double after = -1;
            Retry.WhileFalse(() => { try { return Math.Abs((after = PercentDown()) - before) < 1; } catch { return false; } }, DrivenApp.LongEnough);
            Measured($"round {round}: the page read {after:0.0} % down after Problems and back (it was {before:0.0} %).");
            Assert.True(Math.Abs(after - before) < 1, $"round {round}: the scroll moved from {before:0.0} % to {after:0.0} %");
            DrivenApp.StaysSo(() => Math.Abs(PercentDown() - before) < 1, $"round {round}: the scroll moved again after the page was back");
            Assert.Equal(loaded, Status(app.Find("openInBrowserButton", "Open in Browser")));
            Assert.Equal(back, app.Find("previewBackButton", "Back").IsEnabled);
        }
    }

    // ---- 2. A shared page fixed and built in another section ----------------

    /// <summary>
    /// Section 1 meets a shared page whose settings cannot be read; the page
    /// is put right and Section 2 is previewed; Section 1's row then reads
    /// "fixed in the source" and its warning stays — its deployed site still
    /// carries the broken page until its own next build (#717 ruling 11).
    /// </summary>
    [UiFact]
    public void ASharedPageFixedInAnotherSectionReadsFixedInTheSource_AndKeepsTheWarning()
    {
        string front = EndToEnd.Marker("Front");
        string broken = "---\npublishForSection1: true\npublishForSection2: true\ntitle: [unclosed\n---\nBody\n";
        string page = "";
        using var app = new DrivenApp(courses =>
        {
            string dir = EndToEnd.WriteCourse(courses, Code, "Maths", new[] { "Concepts" }, config =>
            {
                config["num_sections"] = 2;
                config["section_numbers"] = new JsonArray(1, 2);
            }, frontPage: $"---\ntitle: {Code}\n---\n# {front}\n");
            Directory.CreateDirectory(Path.Combine(dir, "section2", "All Classes"));
            File.WriteAllText(Path.Combine(dir, "section2", "index.md"), $"---\ntitle: {Code}\n---\n# {front}\n", Utf8);
            page = Path.Combine(dir, "Concepts", "Broken.md");
            File.WriteAllText(page, broken, Utf8);
        });
        app.SelectSection(Code, 1);
        app.WillServe(Code, 1);
        StartThePreview(app);
        string recordOne = Path.Combine(app.RealBuildsRoot, Code, "section1", SectionProblemsRecord.FileName);
        Assert.True(app.WaitAnsweringDialogs(() => SectionProblemsRecord.Read(recordOne) is { Rows.Count: > 0 }, LongEnough),
                    "Section 1's build never wrote its problems" + app.AnsweredSoFar + NewCourseWizardUiTests.ConsoleTail(app));
        Assert.NotNull(app.FindOrNull("newProblemsLine", TimeSpan.FromSeconds(60)));
        var first = SectionProblemsRecord.Read(recordOne) ?? throw new Xunit.Sdk.XunitException("no record for Section 1");
        var row = first.Rows.Single(r => r.Kind == "pageSettingsUnreadable");

        File.WriteAllText(page, "---\npublishForSection1: true\npublishForSection2: true\ntitle: Fixed\n---\nBody\n", Utf8);
        app.SelectSection(Code, 2);
        app.WillServe(Code, 2);
        StartThePreview(app);
        string recordTwo = Path.Combine(app.RealBuildsRoot, Code, "section2", SectionProblemsRecord.FileName);
        Assert.True(app.WaitAnsweringDialogs(() => SectionProblemsRecord.Read(recordTwo) is { } r && r.PagesShown.Contains(row.Page), LongEnough),
                    "Section 2's build never wrote its record showing the page" + app.AnsweredSoFar);
        Assert.Empty(SectionProblemsRecord.Read(recordTwo)!.Rows);

        // Leaving a section ends its preview, so its warning shows again (#1089).
        app.SelectSection(Code, 1);
        var badge = app.Find($"problemsBadge-{Code}-section1", "the section's warning");
        Assert.Contains(Word("markerHelp"), badge.Name);
        Assert.Contains(Word("markerHelp"), app.Find($"sidebar-{Code}-section1", "the section's row").HelpText);
        Assert.True(Retry.WhileFalse(() => !ShowsTheGlasses(app, 2)
                                           && app.FindOrNull($"buildingThePreviewMark-{Code}-section2", TimeSpan.FromMilliseconds(200)) is null,
                                     DrivenApp.LongEnough).Result, "Section 2's preview ended as its page was left");
        Assert.False(Showing(app, $"problemsBadge-{Code}-section2"), "Section 2's warning: its own build was clean");
        app.ClickOnceShown("sectionTabProblems", "the Problems tab");
        var fixedText = app.FindOrNull("problemFixedInTheSource-" + row.Id, DrivenApp.LongEnough)
                        ?? throw new Xunit.Sdk.XunitException("Section 1's row does not read fixed in the source");
        Assert.Equal(Word("fixedInTheSource"), fixedText.Name);
    }

    // ---- 2b. A tick is told (#777) -------------------------------------------

    /// <summary>
    /// The row the keyboard is on is a toggle: it reads on, a Space turns it
    /// off, another turns it on, its box always agrees, and UI Automation is
    /// told once per press. What Narrator then says is <c>SpokenProblemRowUiTests</c>'.
    /// </summary>
    [UiFact]
    public void SpaceOnARowTellsItsNewStateOnce()
    {
        using var app = new DrivenApp(TwoSections, beforeLaunch: workspace =>
            Seed(workspace, Code, 1, SeededRecord(Code, 1, "TOGGLE", 2, DateTime.UtcNow)));
        app.SelectSection(Code, 1);
        app.Find("newProblemsShow", "Show").AsButton().Invoke();
        const string Id = "pageSettingsUnreadable|Unit 1/Lesson 1 — 50% & <more> | \"quoted\"";
        var row = app.Find("problemRow-" + Id, "the first row");
        Assert.True(row.Patterns.Toggle.IsSupported, "the row is not a toggle");
        ToggleState RowState() => app.Find("problemRow-" + Id, "the first row").Patterns.Toggle.Pattern.ToggleState.Value;
        ToggleState BoxState() => app.Find("problemTick-" + Id, "its box").AsCheckBox().ToggleState;
        Assert.Equal(ToggleState.On, RowState());

        var told = new System.Collections.Concurrent.ConcurrentQueue<string>();
        using var listener = row.RegisterPropertyChangedEvent(TreeScope.Element, (_, _, value) => told.Enqueue($"{value}"),
                                                              app.Window.Automation.PropertyLibrary.Toggle.ToggleState);
        row.Focus();
        int presses = 0;
        foreach (var expected in new[] { ToggleState.Off, ToggleState.On })
        {
            Keyboard.Type(VirtualKeyShort.SPACE);
            presses++;
            Assert.True(Retry.WhileFalse(() => RowState() == expected, DrivenApp.LongEnough).Result, $"press {presses}: the row does not read {expected}");
            Assert.Equal(expected, BoxState());
            Assert.True(Retry.WhileFalse(() => told.Count >= presses, DrivenApp.LongEnough).Result, $"press {presses}: UI Automation was told nothing");
            // A second telling would come at once behind the first: give it the chance to be seen.
            Assert.False(Retry.WhileFalse(() => told.Count > presses, TimeSpan.FromSeconds(1)).Result,
                         $"press {presses}: told more than once ({string.Join(", ", told)})");
        }
        Measured($"the row told UI Automation: {string.Join(", ", told)}.");
    }

    // ---- 3. Seeded records: a build this window did not watch ---------------

    private static string SeededRecord(string course, int section, string alertKey, int rows, DateTime builtAt)
    {
        var made = new JsonArray();
        for (int index = 0; index < rows; index++)
        {
            string place = $"Unit {index / 10 + 1}/Lesson {index % 10 + 1} — 50% & <more> | \"quoted\"";
            made.Add(new JsonObject
            {
                ["id"] = $"pageSettingsUnreadable|{place}",
                ["kind"] = "pageSettingsUnreadable",
                ["page"] = place,
                ["reason"] = "",
                ["item"] = $"“{place}”",
                ["sentence"] = $"The settings at the top of “{place}” in {course} Section {section} could not be read.",
                ["detail"] = "Check the lines between the two --- lines.",
                ["name"] = $"Can’t be read, near line {index + 2}",
                ["place"] = $"{place}, near line {index + 2}",
                ["whatWentWrong"] = "The settings of this page can’t be read, so it is hidden from students.",
                ["likelyCause"] = $"Cause {index + 1}.",
                ["whatToDo"] = "Correct the lines at the top of the page in Obsidian, then preview again.",
                ["fixable"] = false,
                ["prompt"] = "p",
                ["from"] = "build",
                ["firstSeen"] = builtAt.AddMinutes(-index).ToString("yyyy-MM-ddTHH:mm:ssZ"),
                ["lastSeen"] = builtAt.ToString("yyyy-MM-ddTHH:mm:ssZ"),
            });
        }
        var record = new JsonObject
        {
            ["version"] = 1, ["course"] = course, ["section"] = section, ["buildId"] = alertKey,
            ["builtAt"] = builtAt.ToString("yyyy-MM-ddTHH:mm:ssZ"), ["occasion"] = "preview",
            ["pagesShown"] = new JsonArray(), ["before"] = new JsonArray(), ["siteSaidComplete"] = true,
            ["alertKey"] = alertKey,
            ["changed"] = new JsonObject { ["new"] = new JsonArray(made.Select(r => (JsonNode?)JsonValue.Create(r!["id"]!.ToString())).ToArray()), ["gone"] = new JsonArray() },
            ["rows"] = made,
        };
        return record.ToJsonString();
    }

    private static void Seed(string workspace, string course, int section, string json)
    {
        string path = SectionProblemsRecord.PathFor(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Plantoir", "builds",
                         FolderContainers.FolderIdentifier(workspace)), course, section);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, json, Utf8);
    }

    private static void TwoSections(string courses) =>
        EndToEnd.WriteCourse(courses, Code, "Maths 50% & <more>", new[] { "Concepts" }, config =>
        {
            config["num_sections"] = 2;
            config["section_numbers"] = new JsonArray(1, 2);
        });

    /// <summary>
    /// Opening a section onto a record nobody has answered shows the line and no dialog;
    /// one already answered (in the answers file a relaunch reads) does not —
    /// though its tab and warning are there. And the keyboard: the bar's arrow
    /// keys change the tab, Tab reaches the table, Space ticks; awkward page
    /// names are shown as written.
    /// </summary>
    [UiFact]
    public void OpeningOntoAnUnansweredRecordShowsTheLine_AndAnAnsweredOneDoesNot()
    {
        using var app = new DrivenApp(TwoSections, beforeLaunch: workspace =>
        {
            var now = DateTime.UtcNow;
            Seed(workspace, Code, 1, SeededRecord(Code, 1, "ALERT-ONE", 2, now));
            Seed(workspace, Code, 2, SeededRecord(Code, 2, "ALERT-TWO", 1, now));
            // Section 2's line was answered yesterday: the file a relaunch reads.
            // (The harness has already pointed this process at the run's state folder.)
            var kept = ProblemsAcknowledgements.Read(workspace);
            kept.RememberAnswered("ALERT-TWO", Code, 2);
            kept.Write(workspace);
        });
        app.SelectSection(Code, 2);
        Assert.True(Retry.WhileFalse(() => Showing(app, "sectionTabWebsite"), DrivenApp.LongEnough).Result, "the tab bar shows");
        Assert.NotNull(app.FindOrNull($"problemsBadge-{Code}-section2", DrivenApp.LongEnough));
        Assert.Null(app.FindOrNull("newProblemsLine", TimeSpan.FromSeconds(3)));
        Assert.Null(app.OpenDialog());

        app.SelectSection(Code, 1);
        string several = Word("bandSeveral", ("count", "2"), ("course", Code), ("section", "1"));
        Assert.Equal(several, app.FindOrNull("newProblemsLine", DrivenApp.LongEnough)?.Name);
        Assert.Null(app.OpenDialog());
        app.Find("newProblemsDismiss", "Dismiss").AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => !Showing(app, "newProblemsLine"), DrivenApp.LongEnough).Result, "Dismiss took the line away");
        Assert.True(IsSelected(app, "sectionTabWebsite"), "Dismiss leaves the Website tab");

        // Answered now: away and back shows nothing.
        app.SelectSection(Code, 2);
        app.SelectSection(Code, 1);
        Assert.Null(app.FindOrNull("newProblemsLine", TimeSpan.FromSeconds(3)));
        Assert.Null(app.OpenDialog());
        Assert.Contains($"{Code}/1 · answered the line about new problems: Dismiss", TrailOf(app));

        // The keyboard: Right on the bar chooses Problems; Tab reaches the table; Space ticks.
        app.ClickOnceShown("sectionTabWebsite", "the Website tab");
        Measured($"after a click on Website the focus was on {string.Join(" < ", FocusedAndAbove(app).Take(4))}.");
        Keyboard.Type(VirtualKeyShort.RIGHT);
        bool followedFocus = Retry.WhileFalse(() => IsSelected(app, "sectionTabProblems"), TimeSpan.FromSeconds(2)).Result;
        Measured($"after Right the focus was on {string.Join(" < ", FocusedAndAbove(app).Take(4))}.");
        Measured($"on the tab bar, Right {(followedFocus ? "chose Problems by itself" : "moved the focus only; Space chose it")}.");
        if (!followedFocus) Keyboard.Type(VirtualKeyShort.SPACE);
        if (!Retry.WhileFalse(() => IsSelected(app, "sectionTabProblems"), TimeSpan.FromSeconds(2)).Result)
        {
            Measured("Space did not choose it either; Return did " + "(see the next line).");
            Keyboard.Type(VirtualKeyShort.RETURN);
        }
        Assert.True(Retry.WhileFalse(() => IsSelected(app, "sectionTabProblems"), DrivenApp.LongEnough).Result,
                    "the keyboard on the bar chose Problems");
        string? reached = null;
        for (int press = 0; press < 6 && reached is null; press++)
        {
            app.MoveTheKeyboard(VirtualKeyShort.TAB);
            reached = FocusedAndAbove(app).FirstOrDefault(id => id.StartsWith("problemRow-", StringComparison.Ordinal));
        }
        Assert.True(reached is not null, $"Tab never reached a row; it was on {string.Join(" < ", FocusedAndAbove(app))}");
        Keyboard.Type(VirtualKeyShort.SPACE);
        Assert.True(Retry.WhileFalse(() => Status(app.Find(reached!, "the row")) == "not ticked", DrivenApp.LongEnough).Result);

        // Shown as written, whatever a teacher typed.
        string awkward = "Unit 1/Lesson 1 — 50% & <more> | \"quoted\"";
        Assert.NotNull(app.FindOrNull("problemRow-pageSettingsUnreadable|" + awkward, DrivenApp.LongEnough));
        Assert.Contains(awkward, DrivenApp.TextsUnder(app.Find("problemsTable", "the table")));
        Assert.Contains(SectionProblemsWording.IntroFor("MPM2D", 1), DrivenApp.TextsUnder(app.Window));
    }

    /// <summary>
    /// #1235, rulings 306 and 313.4, as page forty-two draws it on a PC: the
    /// first row is chosen and explained below the list as the tab opens; the
    /// Down arrow moves the choice and the explanation follows; Tab goes on to
    /// the explanation, which Narrator is told whole; and Edit ▸ Copy and
    /// Ctrl+C copy the place and every paragraph.
    /// </summary>
    [UiFact]
    public void TheChosenProblemIsExplainedBelowTheListAndCopied()
    {
        using var app = new DrivenApp(TwoSections, beforeLaunch: workspace =>
        {
            Seed(workspace, Code, 1, SeededRecord(Code, 1, "EXPLAINED", 3, DateTime.UtcNow));
            var kept = ProblemsAcknowledgements.Read(workspace);
            kept.RememberAnswered("EXPLAINED", Code, 1);
            kept.Write(workspace);
        });
        app.SelectSection(Code, 1);
        app.ClickOnceShown("sectionTabProblems", "the Problems tab");
        static string PlaceOf(int lesson) => $"Unit 1/Lesson {lesson} — 50% & <more> | \"quoted\"";
        List<string> Explained() => DrivenApp.TextsUnder(app.Find("problemExplanation", "the explanation"));
        bool Explains(int lesson) => Retry.WhileFalse(() => Explained().Contains($"Cause {lesson}."), DrivenApp.LongEnough).Result;

        Assert.True(Explains(1), $"the first row is not explained: {string.Join(" / ", Explained())}");
        var lines = Explained();
        Assert.Equal(new[]
        {
            "The settings of this page can’t be read, so it is hidden from students.", $"{PlaceOf(1)}, near line 2", "Cause 1.",
            "Correct the lines at the top of the page in Obsidian, then preview again.",
        }, lines.Take(4));
        Assert.Equal(5, lines.Count);
        Assert.StartsWith("Last found ", lines[4]);
        var list = app.Find("problemsTable", "the table").BoundingRectangle;
        var below = app.Find("problemExplanation", "the explanation").BoundingRectangle;
        Assert.True(below.Top >= list.Bottom - 1, "the explanation is below the list");
        Assert.True(app.Find("fixWithClaudeButton", "Fix with Claude…").BoundingRectangle.Top >= below.Bottom - 1, "the buttons are below the explanation");
        Assert.Contains("Can’t be read, near line 2", DrivenApp.TextsUnder(app.Find("problemsTable", "the table")));
        WindowPicture.IfAsked(app.Window, "1235-problem-explained");

        app.Find("problemRow-pageSettingsUnreadable|" + PlaceOf(1), "the first row").Focus();
        app.MoveTheKeyboard(VirtualKeyShort.DOWN);
        Assert.True(Explains(2), $"the explanation did not follow the Down arrow: {string.Join(" / ", Explained())}");

        bool reached = false;
        for (int press = 0; press < 6 && !reached; press++)
        {
            app.MoveTheKeyboard(VirtualKeyShort.TAB);
            reached = FocusedAndAbove(app).Contains("problemExplanation");
        }
        Assert.True(reached, $"Tab never reached the explanation; it was on {string.Join(" < ", FocusedAndAbove(app))}");
        Assert.Contains("Cause 2.", app.Find("problemExplanation", "the explanation").Name);

        // Ctrl+C, with the keyboard on the explanation; then the menu, for another row, so neither copy can pass for the other.
        static string Copied(int lesson) =>
            $"{PlaceOf(lesson)}, near line {lesson + 1}\n\nThe settings of this page can’t be read, so it is hidden from students.\n\nCause {lesson}.\n\n"
            + "Correct the lines at the top of the page in Obsidian, then preview again.";
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_C);
        Assert.True(Retry.WhileFalse(() => PicturesMissingDialogUiTests.ClipboardText() == Copied(2), DrivenApp.LongEnough).Result,
                    $"Ctrl+C copied \"{PicturesMissingDialogUiTests.ClipboardText()}\"");
        app.Find("problemRow-pageSettingsUnreadable|" + PlaceOf(2), "the second row").Focus();
        app.MoveTheKeyboard(VirtualKeyShort.DOWN);
        Assert.True(Explains(3), $"the third row is not explained: {string.Join(" / ", Explained())}");
        MenuBar.Open(app, "Edit", "editCopy")["editCopy"].AsMenuItem().Invoke();
        Assert.True(Retry.WhileFalse(() => PicturesMissingDialogUiTests.ClipboardText() == Copied(3), DrivenApp.LongEnough).Result,
                    $"Edit ▸ Copy copied \"{PicturesMissingDialogUiTests.ClipboardText()}\"");

        // Sorting takes the rows out and puts them back: the chosen one stays chosen, in its old place
        // (ascending) and in a new one (descending). The keyboard is on the header, as a teacher's press leaves it.
        foreach (string direction in new[] { "ascending", "descending" })
        {
            var header = app.Find("problemsSort-Page", "Page's header").AsButton();
            header.Focus();
            header.Invoke();
            Assert.True(Retry.WhileFalse(() => Status(app.Find("problemsSort-Page", "Page's header")) == "sorted " + direction, DrivenApp.LongEnough).Result,
                        $"the Page column was never sorted {direction}");
            Assert.True(Explains(3), $"sorting ({direction}) changed the chosen row: {string.Join(" / ", Explained())}");
        }
        double TopOf(int lesson) => app.Find("problemRow-pageSettingsUnreadable|" + PlaceOf(lesson), $"row {lesson}").BoundingRectangle.Top;
        Assert.True(Retry.WhileFalse(() => TopOf(3) < TopOf(1), DrivenApp.LongEnough).Result, "sorting descending did not move the third row above the first");
        // The explanation could be left over from a row no longer chosen; Copy is greyed unless one is.
        Assert.True(MenuBar.Open(app, "Edit", "editCopy")["editCopy"].IsEnabled, "after sorting, Edit ▸ Copy is greyed: no row is chosen");
        MenuBar.Close(app);
    }

    /// <summary>
    /// The section's own front page (<c>theFrontPage</c>, ruling 274.5): "Front
    /// page" in the Page column and as Narrator reads the row, where "index"
    /// is not a name a teacher knows. The row under it keeps its page.
    /// </summary>
    [UiFact]
    public void TheFrontPageIsCalledFrontPage()
    {
        const string place = "section1/index", name = "Can’t be read, near line 3";
        using var app = new DrivenApp(TwoSections, beforeLaunch: workspace =>
        {
            var record = JsonNode.Parse(SeededRecord(Code, 1, "ALERT-FRONT", 1, DateTime.UtcNow))!;
            var row = record["rows"]![0]!;
            row["id"] = "pageSettingsUnreadable|" + place;
            row["page"] = place;
            row["name"] = name;
            row["place"] = "Front page, near line 3";
            Seed(workspace, Code, 1, record.ToJsonString());
            // Its line was answered, so no line comes over the tabs.
            var kept = ProblemsAcknowledgements.Read(workspace);
            kept.RememberAnswered("ALERT-FRONT", Code, 1);
            kept.Write(workspace);
        });
        app.SelectSection(Code, 1);
        app.ClickOnceShown("sectionTabProblems", "the Problems tab");
        var shown = app.Find("problemRow-pageSettingsUnreadable|" + place, "the front page's row");
        string kind = SectionProblemsWording.LabelOfKind("pageSettingsUnreadable");
        Assert.Equal($"{kind}, Front page, {name}, {place}", shown.Name);
        var texts = DrivenApp.TextsUnder(shown);
        Assert.Contains("Front page", texts);
        Assert.Contains(name, texts);
        Assert.DoesNotContain(place, texts);
        Assert.Equal($"{SectionProblemsWording.ColumnIncluded}: {kind}, Front page", app.Find("problemTick-pageSettingsUnreadable|" + place, "its box").Name);
        WindowPicture.IfAsked(app.Window, "274-front-page-in-problems");
    }

    /// <summary>Two sketches on one page that did not open, with one short name: UI Automation is given a name of its own for each row and each box (#1271).</summary>
    [UiFact]
    public void TwoAlikeProblemsOnOnePageHaveNamesOfTheirOwn()
    {
        const string page = "Unit 1/Circles", name = "Did not open on the website";
        static string IdOf(int sketch) => $"sketchNotOpenOnTheWebsite|{page}|{sketch}";
        using var app = new DrivenApp(TwoSections, beforeLaunch: workspace =>
        {
            var record = JsonNode.Parse(SeededRecord(Code, 1, "ALERT-ALIKE", 2, DateTime.UtcNow))!;
            for (int sketch = 1; sketch <= 2; sketch++)
            {
                var row = record["rows"]![sketch - 1]!;
                row["id"] = IdOf(sketch);
                row["kind"] = "sketchNotOpenOnTheWebsite";
                row["page"] = page;
                row["name"] = name;
                row["place"] = $"{page}, sketch {sketch}";
            }
            Seed(workspace, Code, 1, record.ToJsonString());
            // Its line was answered, so no line comes over the tabs.
            var kept = ProblemsAcknowledgements.Read(workspace);
            kept.RememberAnswered("ALERT-ALIKE", Code, 1);
            kept.Write(workspace);
        });
        app.SelectSection(Code, 1);
        app.ClickOnceShown("sectionTabProblems", "the Problems tab");
        string kind = SectionProblemsWording.LabelOfKind("sketchNotOpenOnTheWebsite");
        for (int sketch = 1; sketch <= 2; sketch++)
        {
            Assert.Equal($"{kind}, Circles, {name}, {page}, sketch {sketch}", app.Find("problemRow-" + IdOf(sketch), $"sketch {sketch}'s row").Name);
            Assert.Equal($"{SectionProblemsWording.ColumnIncluded}: {kind}, {page}, sketch {sketch}, {name}",
                         app.Find("problemTick-" + IdOf(sketch), $"sketch {sketch}'s box").Name);
        }
    }

    /// <summary>
    /// Opening a section whose last build — one this window did not watch —
    /// found a new problem and left an offer of hidden pages (#991): two
    /// lines, the problems first, and nothing opens by itself. Review… opens
    /// the list; Not Now leaves the line; Dismiss takes its own line only, and
    /// Edit ▸ Undo brings it back on this page.
    /// </summary>
    [UiFact]
    public void OpeningTheSectionShowsTwoLinesAndOpensNothing()
    {
        const string Course = LinksChecklistUiTests.Code;
        using var app = new DrivenApp(courses =>
        {
            LinksChecklistUiTests.WriteCourseWithAnOffer(courses);
        }, beforeLaunch: SeedOneNewProblem);
        app.SelectSection(Course, 1);
        Assert.Equal(Word("bandOne", ("course", Course), ("section", "1")), app.FindOrNull("newProblemsLine", DrivenApp.LongEnough)?.Name);
        string two = Plantoir.Core.Assist.LinksChecklistWording.BandLine(2)!;
        var hidden = app.FindOrNull("hiddenPagesLine", DrivenApp.LongEnough);
        Assert.Equal(two, hidden?.Name);
        Assert.True(app.Find("newProblemsLine", "the problems line").BoundingRectangle.Top < hidden!.BoundingRectangle.Top, "the problems line is first");
        // Two buttons that both read Dismiss, told apart by ear.
        Assert.Equal(SectionProblemsWording.DismissNamed(two), app.Find("hiddenPagesDismiss", "Dismiss").Name);
        Assert.NotEqual(app.Find("newProblemsDismiss", "Dismiss").Name, app.Find("hiddenPagesDismiss", "Dismiss").Name);
        string row1 = LinksChecklistUiTests.RowId(LinksChecklistUiTests.ClassPlace);
        Assert.Null(app.FindOrNull(row1, TimeSpan.FromSeconds(3)));
        Assert.Null(app.OpenDialog());

        app.Find("hiddenPagesReview", "Review…").AsButton().Invoke();
        Assert.NotNull(app.FindOrNull(row1, DrivenApp.LongEnough));
        app.Find("linksChecklistNotNow", "Not Now").AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, DrivenApp.LongEnough).Result);
        Assert.True(Showing(app, "hiddenPagesLine"), "Not Now leaves the line");
        string answered = Path.Combine(app.WorkspacePath, "courses", Course, ".publish_state", "section1.links-checklist-answered.json");
        Assert.False(File.Exists(answered), "Not Now answers nothing");

        PressAsSoonAsItCanBe(app, "hiddenPagesDismiss");
        Assert.True(Retry.WhileFalse(() => !Showing(app, "hiddenPagesLine"), DrivenApp.LongEnough).Result, "Dismiss was pressed and the line is still there");
        Assert.True(File.Exists(answered));
        Assert.True(Showing(app, "newProblemsLine"), "and only that line");

        EndToEnd.PressMenuBarItem(app, "Edit", "editUndo");
        Assert.True(Retry.WhileFalse(() => Showing(app, "hiddenPagesLine"), DrivenApp.LongEnough).Result, "Undo Dismiss brings the line back on this page");
        Assert.False(File.Exists(answered));
    }

    /// <summary>What a build leaves that found one new problem, in the course <see cref="LinksChecklistUiTests.WriteCourseWithAnOffer"/> writes: with it the section has tabs.
    /// On the class students can see: a link on a hidden page is no problem from the moment the page is hidden (#1222), and leaves no line and no tab.</summary>
    private static void SeedOneNewProblem(string workspace)
    {
        const string Course = LinksChecklistUiTests.Code;
        string id = $"linksIntoHiddenPages|{LinksChecklistUiTests.ShownClassPlace}|{LinksChecklistUiTests.WorksheetPlace}";
        var row = new JsonObject
        {
            ["id"] = id, ["kind"] = "linksIntoHiddenPages", ["page"] = LinksChecklistUiTests.ShownClassPlace, ["reason"] = "",
            ["item"] = "a link", ["sentence"] = "A page links to a hidden page.", ["detail"] = "", ["fixable"] = false,
            ["prompt"] = "p", ["from"] = "build", ["firstSeen"] = "2026-09-30T12:00:00Z", ["lastSeen"] = "2026-09-30T12:00:00Z",
        };
        var record = new JsonObject
        {
            ["version"] = 1, ["course"] = Course, ["section"] = 1, ["buildId"] = "20260930T120000Z-test",
            ["builtAt"] = "2026-09-30T12:00:00Z", ["occasion"] = "preview", ["pagesShown"] = new JsonArray(),
            ["siteSaidComplete"] = true, ["alertKey"] = "20260930T120000Z-test",
            ["changed"] = new JsonObject { ["new"] = new JsonArray(id), ["gone"] = new JsonArray() },
            ["rows"] = new JsonArray(row),
        };
        Seed(workspace, Course, 1, record.ToJsonString());
    }

    /// <summary>
    /// Presses at once, without looking first whether the button is lit: the
    /// list leaves the screen a moment before its press has ended, and a look
    /// takes long enough for that moment to pass (#1208). A greyed button
    /// refuses the press and is pressed again; the first press taken is the only one.
    /// </summary>
    private static void PressAsSoonAsItCanBe(DrivenApp app, string id)
    {
        var started = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                app.Find(id, id).AsButton().Invoke();
                return;
            }
            catch (FlaUI.Core.Exceptions.ElementNotEnabledException) when (started.Elapsed < DrivenApp.LongEnough) { }
        }
    }

    private static bool IsLitSoon(DrivenApp app, string id, bool isLit = true) =>
        Retry.WhileFalse(() => app.Find(id, id).IsEnabled == isLit, DrivenApp.LongEnough, TimeSpan.FromMilliseconds(50), ignoreException: true).Result;

    /// <summary>
    /// #1208: while a press of Review… or Dismiss is being answered, both are
    /// grey, so neither can be pressed and do nothing. The keyboard is on
    /// neither meanwhile; it comes back to Review… once the list has closed,
    /// and goes on to Preview once the line has gone. The disk's answer is held,
    /// so the greyed moment lasts until it has been looked at.
    /// </summary>
    [UiFact]
    public void WhileAPressIsAnsweredReviewAndDismissAreGrey()
    {
        string release = Path.Combine(Path.GetTempPath(), $"plantoir-disk-answers-{Guid.NewGuid():N}");
        try
        {
            using var app = new DrivenApp(LinksChecklistUiTests.WriteCourseWithAnOffer, extraArguments: ["--folder-check-holds-for-tests", release]);
            bool HasTheKeyboard(string id) => Retry.WhileFalse(() => app.Find(id, id).Properties.HasKeyboardFocus.ValueOrDefault,
                                                               DrivenApp.LongEnough, TimeSpan.FromMilliseconds(100), ignoreException: true).Result;
            void Press(string id)
            {
                Assert.True(IsLitSoon(app, id), $"{id} is grey before it is pressed");
                CopyAPageEscapeUiTests.Front(app);
                app.Find(id, id).Focus();
                Assert.True(HasTheKeyboard(id), $"{id} never had the keyboard");
                app.Find(id, id).AsButton().Invoke();
                Assert.True(IsLitSoon(app, "hiddenPagesReview", isLit: false), $"Review… is lit while {id} is being answered");
                Assert.True(IsLitSoon(app, "hiddenPagesDismiss", isLit: false), $"Dismiss is lit while {id} is being answered");
                Assert.True(HasTheKeyboard("previewButton"), $"the keyboard did not go to Preview as {id} greyed");
            }
            app.SelectSection(LinksChecklistUiTests.Code, 1);
            Assert.True(Retry.WhileFalse(() => Showing(app, "hiddenPagesLine"), DrivenApp.LongEnough).Result, "the hidden pages' line never showed");

            Press("hiddenPagesReview");
            Assert.Null(app.OpenDialog());
            File.WriteAllText(release, "");
            app.Find("linksChecklistNotNow", "Not Now").AsButton().Invoke();
            Assert.True(IsLitSoon(app, "hiddenPagesReview") && IsLitSoon(app, "hiddenPagesDismiss"), "the buttons never came back");
            Assert.True(HasTheKeyboard("hiddenPagesReview"), "the keyboard did not come back to Review…");

            File.Delete(release);
            Press("hiddenPagesDismiss");
            Assert.True(Showing(app, "hiddenPagesLine"), "the line went before Dismiss was answered");
            File.WriteAllText(release, "");
            Assert.True(Retry.WhileFalse(() => !Showing(app, "hiddenPagesLine"), DrivenApp.LongEnough).Result, "Dismiss did not take the line away");
            Assert.True(HasTheKeyboard("previewButton"), "the keyboard is not on Preview once the line has gone");
        }
        finally { File.Delete(release); }
    }

    /// <summary>
    /// The same in a section with tabs: while Review… is grey the keyboard is on
    /// the tab chosen, which stays the one chosen, and it comes back to Review…
    /// once the list has closed.
    /// </summary>
    [UiFact]
    public void WithTabsTheKeyboardWaitsOnTheChosenTab()
    {
        string release = Path.Combine(Path.GetTempPath(), $"plantoir-disk-answers-{Guid.NewGuid():N}");
        try
        {
            using var app = new DrivenApp(LinksChecklistUiTests.WriteCourseWithAnOffer, beforeLaunch: SeedOneNewProblem,
                                          extraArguments: ["--folder-check-holds-for-tests", release]);
            bool HasTheKeyboard(string id) => Retry.WhileFalse(() => app.Find(id, id).Properties.HasKeyboardFocus.ValueOrDefault,
                                                               DrivenApp.LongEnough, TimeSpan.FromMilliseconds(100), ignoreException: true).Result;
            app.SelectSection(LinksChecklistUiTests.Code, 1);
            Assert.True(Retry.WhileFalse(() => Showing(app, "hiddenPagesLine") && Showing(app, "sectionTabProblems"), DrivenApp.LongEnough).Result,
                        "the line and the tabs never showed");
            Assert.True(IsSelected(app, "sectionTabWebsite"), "Website is not the tab chosen");
            Assert.True(IsLitSoon(app, "hiddenPagesReview"), "Review… is grey before it is pressed");
            CopyAPageEscapeUiTests.Front(app);
            app.Find("hiddenPagesReview", "Review…").Focus();
            Assert.True(HasTheKeyboard("hiddenPagesReview"), "Review… never had the keyboard");

            app.Find("hiddenPagesReview", "Review…").AsButton().Invoke();
            Assert.True(IsLitSoon(app, "hiddenPagesReview", isLit: false), "Review… is lit while its press is being answered");
            Assert.True(HasTheKeyboard("sectionTabWebsite"), "the keyboard did not go to the tab chosen");
            Assert.True(IsSelected(app, "sectionTabWebsite"), "another tab was chosen");

            File.WriteAllText(release, "");
            app.Find("linksChecklistNotNow", "Not Now").AsButton().Invoke();
            Assert.True(IsLitSoon(app, "hiddenPagesReview"), "Review… never came back");
            Assert.True(HasTheKeyboard("hiddenPagesReview"), "the keyboard did not come back to Review…");
        }
        finally { File.Delete(release); }
    }

    /// <summary>
    /// 300 rows: how long the tab takes to show, and that every row is made
    /// up front and the last can be scrolled to (review change 4). A
    /// measurement first; it fails only past two seconds, which a teacher
    /// would feel.
    /// </summary>
    [UiFact]
    public void ThreeHundredRowsShowInTime()
    {
        using var app = new DrivenApp(TwoSections, beforeLaunch: workspace =>
        {
            Seed(workspace, Code, 1, SeededRecord(Code, 1, "MANY", 300, DateTime.UtcNow));
            // (The harness has already pointed this process at the run's state folder.)
            var kept = ProblemsAcknowledgements.Read(workspace);
            kept.RememberAnswered("MANY", Code, 1);
            kept.Write(workspace);
        });
        var clock = Stopwatch.StartNew();
        app.SelectSection(Code, 1);
        Measured($"the section with 300 problems opened in {clock.Elapsed.TotalMilliseconds:0} ms (including the click and the title).");
        Assert.True(Retry.WhileFalse(() => Showing(app, "sectionTabProblems"), DrivenApp.LongEnough).Result, "the tab bar never showed");
        Measured($"the tab bar was on screen {clock.Elapsed.TotalMilliseconds:0} ms after the section was clicked.");
        var tab = app.FindOrNull("sectionTabProblems", DrivenApp.LongEnough) ?? throw new Xunit.Sdk.XunitException("no tab bar; the window holds: "
            + string.Join(", ", app.Window.FindAllDescendants().Select(e => { try { return $"{e.ControlType}:{e.AutomationId}:{e.Name}"; } catch { return "?"; } }).Take(120)));
        clock.Restart();
        app.ClickMiddleOf(tab);
        var table = Retry.WhileNull(() => app.FindOrNull("problemsTable", TimeSpan.FromMilliseconds(100)), DrivenApp.LongEnough).Result
                    ?? throw new Xunit.Sdk.XunitException("the table never showed");
        double shown = clock.Elapsed.TotalMilliseconds;
        string built = Status(table);
        Measured($"Problems shown {shown:0} ms after the click; the view said \"{built}\".");
        Assert.StartsWith("built 300 rows in", built);
        var items = Retry.WhileEmpty(() => table.FindAllDescendants(cf => cf.ByControlType(ControlType.ListItem)),
                                     DrivenApp.LongEnough).Result ?? Array.Empty<AutomationElement>();
        Measured($"UI Automation lists {items.Length} of the 300 rows before scrolling (every row is built; the list's panel lists the ones near the view).");
        Assert.NotEmpty(items);
        // The last row can be reached: scrolled to the bottom, it is there.
        Assert.True(table.Patterns.Scroll.IsSupported, "the table scrolls");
        table.Patterns.Scroll.Pattern.SetScrollPercent(-1, 100);
        const string LastPlace = "Unit 30/Lesson 10";
        Assert.True(Retry.WhileFalse(() => table.FindAllDescendants(cf => cf.ByControlType(ControlType.ListItem))
                                              .Any(item => item.Name.Contains(LastPlace, StringComparison.Ordinal)),
                                     DrivenApp.LongEnough).Result, "the 300th row is there at the bottom");
        Assert.True(shown < 2000, $"the tab took {shown:0} ms to show 300 rows");
    }
}
