using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Assist;

namespace Plantoir.UiTests;

/// <summary>
/// Ruling 224.1 through the real window: Publish Pages… of a whole unit, left
/// part way by the window's own server, is a table in the same dialog, a row
/// for each page with what it is now. The server is made to stop so by the
/// Debug build's <c>--menu-change-stops-part-way-for-tests</c>, which holds two
/// pages until a button is pressed. Every wait is on a condition.
/// </summary>
[Collection("drives the real app")]
public sealed class ChangeLeftPartWayTableUiTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "UIPART";
    private const string Part = "sectionVerbLeftPartWay";
    /// <summary><c>AssistWorkspace.AnotherProgramSavesSuffix</c>, which only a Debug build has.</summary>
    private const string AnotherProgramSaves = ".saves";
    private static readonly TimeSpan Patience = DrivenApp.LongEnough;
    private readonly string _letGo = Path.Combine(Path.GetTempPath(), $"plantoir-let-go-{Guid.NewGuid():N}.txt");

    public void Dispose()
    {
        File.Delete(_letGo);
        File.Delete(_letGo + AnotherProgramSaves);
    }

    // MARK: - Functions: the way there

    private static string Page(string courses, int day) => Path.Combine(courses, Code, "section1", "All Classes", $"Unit 1, Day {day}.md");

    private static int PublishedOf(DrivenApp app, int days)
    {
        int published = 0;
        for (int day = 1; day <= days; day++)
            if (!File.ReadAllText(Page(Path.Combine(app.WorkspacePath, "courses"), day)).Contains("publish: false", StringComparison.Ordinal)) published++;
        return published;
    }

    private static AutomationElement WaitFor(DrivenApp app, string automationId) =>
        Retry.WhileNull(() => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId(automationId)), Patience, TimeSpan.FromMilliseconds(200)).Result
        ?? throw new Xunit.Sdk.XunitException($"{automationId} never appeared; the dialog on screen: {app.OpenDialog()?.Name ?? "none"}");

    private static void Until(Func<bool> holds, string otherwise) =>
        Assert.True(Retry.WhileFalse(holds, Patience, TimeSpan.FromMilliseconds(150), ignoreException: true).Result, otherwise);

    /// <summary>A unit of <paramref name="days"/> hidden classes.</summary>
    private DrivenApp Launch(int days, params string[] more) => new(courses =>
    {
        EndToEnd.WriteCourse(courses, Code, "Part Way Course", new[] { "Concepts" });
        for (int day = 1; day <= days; day++)
            EndToEnd.WritePage(Page(courses, day),
                $"title: Unit 1, Day {day}\npublish: false\ncreated: {new DateOnly(2026, 1, 5).AddDays(day):yyyy-MM-dd}T07:00:00.000-0500", "A class.");
    }, extraArguments: new[] { "--menu-change-stops-part-way-for-tests", _letGo }.Concat(more).ToArray());

    /// <summary>Ticks the whole unit, goes ahead, and waits for the table.</summary>
    private static AutomationElement PublishTheUnit(DrivenApp app)
    {
        GoAheadWithTheUnit(app);
        return WaitFor(app, Part + "PageTable");
    }

    private static void GoAheadWithTheUnit(DrivenApp app)
    {
        app.SelectSection(Code, 1);
        EndToEnd.PressMenuBarItem(app, "Section", "sectionPublishPages");
        WaitFor(app, "sectionVerbPickerTable");
        app.BringToFront();
        var box = WaitFor(app, "sectionVerbGroup-unit 1").BoundingRectangle;
        Mouse.Click(new System.Drawing.Point(box.Left + box.Height / 3, box.Top + box.Height / 2));   // the square itself
        var picker = MenuBar.Dialog(app, "Publish Pages…");
        Until(() => picker.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))!.IsEnabled, "nothing is ticked");
        picker.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))!.AsButton().Invoke();
        WaitFor(app, "sectionVerbPlanTable");
        MenuBar.Dialog(app, "the plan").FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))!.AsButton().Invoke();
    }

    /// <summary>
    /// Has the server let the held pages go, and waits until it has: Finish
    /// tries a held page only for a moment, and Return is pressed once.
    /// </summary>
    private void LetThePagesGo(DrivenApp app, int days)
    {
        File.WriteAllText(_letGo, "");
        for (int day = 1; day <= days; day++)
        {
            string page = Page(Path.Combine(app.WorkspacePath, "courses"), day);
            Until(() => IsHeldByNobody(page), $"{page} is still held");
        }
    }

    private static bool IsHeldByNobody(string page)
    {
        try
        {
            using var alone = new FileStream(page, FileMode.Open, FileAccess.Read, FileShare.None);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>Large enough for eight rows and part of the next.</summary>
    private static void AtALargeSize(DrivenApp app)
    {
        app.Window.Patterns.Transform.Pattern.Resize(1200, 1000);
        WindowMinimumUiTests.Settle(app.Window);
    }

    private static AutomationElement Button(DrivenApp app, string id) =>
        MenuBar.Dialog(app, "the change left part way").FindFirstDescendant(cf => cf.ByAutomationId(id))
        ?? throw new Xunit.Sdk.XunitException($"the dialog has no {id}");

    /// <summary>The three buttons are on the window, whole, and below the likely cause.</summary>
    private static void TheButtonsAreInReach(DrivenApp app)
    {
        var window = app.Window.BoundingRectangle;
        var cause = WaitFor(app, Part + "Row0").BoundingRectangle;
        foreach (string id in new[] { "PrimaryButton", "SecondaryButton", "CloseButton" })
        {
            var button = Button(app, id);
            var box = button.BoundingRectangle;
            Assert.True(!button.IsOffscreen && box.Bottom <= window.Bottom && box.Top >= cause.Bottom, $"{button.Name} ({box}) is out of reach; the window is {window}, the cause {cause}");
            var words = button.FindFirstDescendant(cf => cf.ByName(button.Name))?.BoundingRectangle ?? box;
            Assert.True(words.Left >= box.Left && words.Right <= box.Right && words.Bottom <= box.Bottom, $"{button.Name} is cut off: {words} in {box}");
        }
    }

    // MARK: - Functions: the tests

    [UiFact]
    public void EachPageIsARowWithWhatItIsNow_AndReturnIsFinish()
    {
        using var app = Launch(3);
        PublishTheUnit(app);
        string[] titles = { ChangeLeftPartWay.OnlySomePublished.Replace("{what}", "Unit 1"), ChangeLeftPartWay.OnlySomeTickedPublished };
        Assert.Contains(MenuBar.Dialog(app, "the change left part way").Name, titles);
        Assert.Equal(ChangeLeftPartWay.PageColumn, WaitFor(app, Part + "PageColumn").Name);
        Assert.Equal(ChangeLeftPartWay.NowColumn, WaitFor(app, Part + "PageColumn2").Name);
        Assert.Equal($"Unit 1, Day 1, {ChangeLeftPartWay.PublishedLabel}", WaitFor(app, Part + "PageRow0").Name);
        Assert.Equal($"Unit 1, Day 2, {ChangeLeftPartWay.HiddenLabel}", WaitFor(app, Part + "PageRow1").Name);
        Assert.Equal($"Unit 1, Day 3, {ChangeLeftPartWay.HiddenLabel}", WaitFor(app, Part + "PageRow2").Name);
        Assert.Equal((ChangeLeftPartWay.FinishButton, ChangeLeftPartWay.PutEverythingBackButton, ChangeLeftPartWay.NotNowButton),
                     (Button(app, "PrimaryButton").Name, Button(app, "SecondaryButton").Name, Button(app, "CloseButton").Name));
        LetThePagesGo(app, 3);
        CopyAPageEscapeUiTests.Front(app);
        Keyboard.Type(VirtualKeyShort.RETURN);
        Until(() => PublishedOf(app, 3) == 3, "Return did not finish");
        Until(() => app.OpenDialog() is null, "Finish left a dialog up");
    }

    /// <summary>
    /// Another program's version of the first <paramref name="pages"/> pages,
    /// as a save in the same moment leaves it: beside the page, under the
    /// hidden name of the step now left part way.
    /// </summary>
    private static List<string> AnotherProgramSaved(DrivenApp app, int pages)
    {
        string first = Page(Path.Combine(app.WorkspacePath, "courses"), 1);
        string folder = Path.GetDirectoryName(first)!;
        const string Marker = ".plantoir-undo-";
        // Plantoir's own tries may have cleared its copy beside the page, so the step's number is read from the Undo list.
        long step = 0;
        foreach (string segment in Directory.GetFiles(app.StateDirectory, "journal-*.jsonl", SearchOption.AllDirectories))
        {
            using var list = new StreamReader(new FileStream(segment, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            foreach (System.Text.RegularExpressions.Match seq in System.Text.RegularExpressions.Regex.Matches(list.ReadToEnd(), "\"seq\":(\\d+)"))
                step = Math.Max(step, long.Parse(seq.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
        }
        Assert.True(step > 0, "no step on the Undo list");
        var kept = new List<string>();
        for (int day = 1; day <= pages; day++)
        {
            string page = Page(Path.Combine(app.WorkspacePath, "courses"), day);
            File.WriteAllText(Path.Combine(folder, $".{Path.GetFileName(page)}{Marker}{step}-apply-7-orig"), $"Saved in Obsidian, day {day}.\n");
            kept.Add(Path.Combine(folder, $"Unit 1, Day {day} (kept by Undo).md"));
        }
        return kept;
    }

    /// <summary>Finish worked and one version was kept: said in the same dialog with its two buttons, and Show in File Explorer shows it and closes (ruling 223.9).</summary>
    [UiFact]
    public void AnotherProgramsVersionIsSaidOnceAndShown()
    {
        string shown = Path.Combine(Path.GetTempPath(), $"plantoir-shown-{Guid.NewGuid():N}.txt");
        try
        {
            using var app = Launch(3, "--file-explorer-records-to-for-tests", shown);
            PublishTheUnit(app);
            string kept = Assert.Single(AnotherProgramSaved(app, 1));
            LetThePagesGo(app, 3);
            Button(app, "PrimaryButton").AsButton().Invoke();
            string title = AnotherProgramChangedAPage.ChangedAtTheSameMoment.Replace("{page}", "Unit 1, Day 1");
            Until(() => app.OpenDialog()?.Name == title, $"the dialog on screen: {app.OpenDialog()?.Name ?? "none"}");
            Assert.Equal((AnotherProgramChangedAPage.ShowButton, AnotherProgramChangedAPage.OkButton),
                         (Button(app, "PrimaryButton").Name, Button(app, "CloseButton").Name));
            Assert.Equal(3, PublishedOf(app, 3));
            Button(app, "PrimaryButton").AsButton().Invoke();
            Until(() => app.OpenDialog() is null, "Show in File Explorer left the dialog up");
            Assert.Contains(kept, File.ReadAllText(shown));
            Assert.Equal("Saved in Obsidian, day 1.\n", File.ReadAllText(kept));
        }
        finally { File.Delete(shown); }
    }

    /// <summary>Versions of two pages: a table with a row for each, and Return is OK (ruling 224.G1).</summary>
    [UiFact]
    public void VersionsOfTwoPagesAreATable_AndReturnIsOk()
    {
        const string Said = "sectionVerbAnotherProgram";
        using var app = Launch(3);
        PublishTheUnit(app);
        List<string> kept = AnotherProgramSaved(app, 2);
        LetThePagesGo(app, 3);
        Button(app, "PrimaryButton").AsButton().Invoke();
        Assert.Equal(AnotherProgramChangedAPage.AlsoKeptColumn, WaitFor(app, Said + "PageColumn").Name);
        Assert.Equal(AnotherProgramChangedAPage.SeveralChanged.Replace("{count}", "2"), MenuBar.Dialog(app, "the versions kept").Name);
        Assert.Equal("Unit 1, Day 1 (kept by Undo)", WaitFor(app, Said + "PageRow0").Name);
        Assert.Equal("Unit 1, Day 2 (kept by Undo)", WaitFor(app, Said + "PageRow1").Name);
        CopyAPageEscapeUiTests.Front(app);
        Keyboard.Type(VirtualKeyShort.RETURN);
        Until(() => app.OpenDialog() is null, "Return is not OK");
        foreach (string file in kept) Assert.True(File.Exists(file), file);
    }

    /// <summary>From the banner, the version is a dialog of its own once Finish has worked, and OK closes it with the banner gone.</summary>
    [UiFact]
    public void TheBannersFinishSaysTheVersionInADialogOfItsOwn()
    {
        using var app = Launch(3);
        PublishTheUnit(app);
        Button(app, "CloseButton").AsButton().Invoke();
        Until(() => app.OpenDialog() is null, "Not Now left the dialog up");
        string kept = Assert.Single(AnotherProgramSaved(app, 1));
        LetThePagesGo(app, 3);
        app.Find("changeLeftPartWayFinish", "the banner's Finish").AsButton().Invoke();
        string title = AnotherProgramChangedAPage.ChangedAtTheSameMoment.Replace("{page}", "Unit 1, Day 1");
        Until(() => app.OpenDialog()?.Name == title, $"the dialog on screen: {app.OpenDialog()?.Name ?? "none"}");
        Assert.True(File.Exists(kept), kept);
        Button(app, "CloseButton").AsButton().Invoke();
        Until(() => app.OpenDialog() is null, "OK left the dialog up");
        app.AssertAbsent("changeLeftPartWayNotice", "the banner", Patience);
        Assert.Equal(3, PublishedOf(app, 3));
    }

    /// <summary>One page alone, saved by another program as the server publishes it: said first, and OK then shows the answer in the same dialog (ruling 223.7).</summary>
    [UiFact]
    public void OnePageAloneIsSaidAndThenItsAnswer()
    {
        File.WriteAllText(_letGo + AnotherProgramSaves, "Saved in Obsidian.\n");
        using var app = Launch(1);
        GoAheadWithTheUnit(app);
        string title = AnotherProgramChangedAPage.ReachedAsPublished.Replace("{page}", "Unit 1, Day 1");
        Until(() => app.OpenDialog()?.Name == title, $"the dialog on screen: {app.OpenDialog()?.Name ?? "none"}");
        Assert.Equal((AnotherProgramChangedAPage.ShowButton, AnotherProgramChangedAPage.OkButton),
                     (Button(app, "PrimaryButton").Name, Button(app, "CloseButton").Name));
        Assert.Equal(1, PublishedOf(app, 1));
        string page = Page(Path.Combine(app.WorkspacePath, "courses"), 1);
        Assert.Equal("Saved in Obsidian.\n", File.ReadAllText(Path.Combine(Path.GetDirectoryName(page)!, "Unit 1, Day 1 (kept by Undo).md")));
        Button(app, "CloseButton").AsButton().Invoke();
        WaitFor(app, "sectionVerbResult");
        Button(app, "CloseButton").AsButton().Invoke();
        Until(() => app.OpenDialog() is null, "Done left the dialog up");
    }

    /// <summary>
    /// The front page is read-only as well: its message, its Done, then the
    /// other program's, whose OK shows the answer, all in the one dialog
    /// (#1175). MUST FAIL with the second message dropped.
    /// </summary>
    [UiFact]
    public void AReadOnlyFrontPageAndAnotherProgramAreBothSaid()
    {
        File.WriteAllText(_letGo + AnotherProgramSaves, "Saved in Obsidian.\n");
        string front = "";
        using var app = new DrivenApp(courses =>
        {
            EndToEnd.WriteCourse(courses, Code, "Part Way Course", new[] { "Concepts" },
                frontPage: "---\ntitle: Section 1\npublish: true\ncreated: 2026-01-06T07:00:00.000-0500\n---\n# Most Recent Class\n![[Unit 1, Day 1]]\n");
            EndToEnd.WritePage(Page(courses, 1), "title: Unit 1, Day 1\npublish: true\ncreated: 2026-01-06T07:00:00.000-0500", "A class.");
            EndToEnd.WritePage(Page(courses, 2), "title: Unit 1, Day 2\npublish: false\ncreated: 2026-01-07T07:00:00.000-0500", "A class.");
            front = Path.Combine(courses, Code, "section1", "index.md");
            File.SetAttributes(front, File.GetAttributes(front) | FileAttributes.ReadOnly);
        }, extraArguments: new[] { "--menu-change-stops-part-way-for-tests", _letGo });
        try
        {
            GoAheadWithTheUnit(app);
            WaitFor(app, "sectionVerbFrontPageMessage");
            Assert.Equal(FrontPageStillShows.TitleFor("Unit 1, Day 1"), app.OpenDialog()?.Name);
            Button(app, "CloseButton").AsButton().Invoke();
            string title = AnotherProgramChangedAPage.ReachedAsPublished.Replace("{page}", "Unit 1, Day 2");
            Until(() => app.OpenDialog()?.Name == title, $"the dialog on screen: {app.OpenDialog()?.Name ?? "none"}");
            Assert.Equal((AnotherProgramChangedAPage.ShowButton, AnotherProgramChangedAPage.OkButton),
                         (Button(app, "PrimaryButton").Name, Button(app, "CloseButton").Name));
            Button(app, "CloseButton").AsButton().Invoke();
            WaitFor(app, "sectionVerbResult");
            // The answer has the command's own title again, for Narrator as well.
            Until(() => app.OpenDialog() is { } answer && answer.Name != title, "the answer is still named after the message before it");
            Button(app, "CloseButton").AsButton().Invoke();
            Until(() => app.OpenDialog() is null, "Done left the dialog up");
        }
        finally { File.SetAttributes(front, File.GetAttributes(front) & ~FileAttributes.ReadOnly); }
    }

    [UiFact]
    public void EscapeIsNotNowAndLeavesTheBanner()
    {
        using var app = Launch(3);
        PublishTheUnit(app);
        CopyAPageEscapeUiTests.Front(app);
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        Until(() => app.OpenDialog() is null, "Escape left the dialog up");
        app.Find("changeLeftPartWayNotice", "the banner");
        Assert.Equal(1, PublishedOf(app, 3));
    }

    /// <summary>
    /// How tall the dialog is with each number of rows, from its sentence to
    /// its buttons' end. Each is a launch of its own, so a test asks for two at
    /// most: a test still going after five minutes is stopped as hung.
    /// </summary>
    private Dictionary<int, int> HowTallWith(params int[] rows)
    {
        var tall = new Dictionary<int, int>();
        foreach (int days in rows)
        {
            File.Delete(_letGo);
            using var app = Launch(days);
            AtALargeSize(app);
            var table = PublishTheUnit(app);
            TheButtonsAreInReach(app);
            tall[days] = Button(app, "CloseButton").BoundingRectangle.Bottom - WaitFor(app, Part + "Message").BoundingRectangle.Top;
            Console.WriteLine($"{days} rows: from the sentence to the buttons' end {tall[days]}, the list {table.BoundingRectangle.Height}");
            if (days == 40) TheRowsScrollUnderTheirHeadings(app, table);
        }
        return tall;
    }

    private static void TheRowsScrollUnderTheirHeadings(DrivenApp app, AutomationElement table)
    {
        var heading = WaitFor(app, Part + "PageColumn");
        int before = heading.BoundingRectangle.Top;
        table.Patterns.Scroll.Pattern.SetScrollPercent(-1, 100);
        Until(() => !WaitFor(app, Part + "PageRow39").IsOffscreen, "the last page cannot be scrolled to");
        Assert.False(heading.IsOffscreen, "the headings scrolled away");
        Assert.Equal(before, heading.BoundingRectangle.Top);
    }

    [UiFact]
    public void TheDialogIsTallerAtEightRowsThanAtThree()
    {
        var tall = HowTallWith(3, 8);
        Assert.True(tall[3] < tall[8], string.Join(", ", tall));
    }

    /// <summary>A part of the ninth row shows.</summary>
    [UiFact]
    public void TheDialogIsTallerAtNineRowsThanAtEight()
    {
        var tall = HowTallWith(8, 9);
        Assert.True(tall[8] < tall[9], string.Join(", ", tall));
    }

    /// <summary>At forty as at nine; and the headings stay as the rows scroll.</summary>
    [UiFact]
    public void TheDialogIsNoTallerAtFortyRowsThanAtNine()
    {
        var tall = HowTallWith(9, 40);
        Assert.InRange(tall[40], tall[9] - 1, tall[9] + 1);
    }

    /// <summary>Forty rows at the window's smallest, with the three buttons in reach.</summary>
    private DrivenApp AtTheSmallestWindow()
    {
        var app = Launch(40);
        try
        {
            app.Window.Patterns.Transform.Pattern.Resize(400, 400);
            WindowMinimumUiTests.Settle(app.Window);
            // A window that stayed large would show the dialog whole and prove nothing.
            WindowMinimumUiTests.IsAtItsSmallest(app.Window);
            PublishTheUnit(app);
            TheButtonsAreInReach(app);
            return app;
        }
        catch
        {
            app.Dispose();
            throw;
        }
    }

    private static int HeightAtRest(DrivenApp app, string id) =>
        DrivenApp.AtRest(() => WaitFor(app, id).BoundingRectangle.Height, $"the height of {id}");

    /// <summary>
    /// The rows give way there, and nothing else does (<c>KeepTheButtonsInView</c>).
    /// The buttons' own places cannot say so: a ContentDialog cuts off what is
    /// above its buttons, and UI Automation gives only the part of a thing that
    /// is seen. So the same dialog is made taller, at the same width: the list
    /// grows, and the likely cause under it was whole already.
    /// </summary>
    [UiFact]
    public void AtTheSmallestWindowTheButtonsAreWhole()
    {
        using var app = AtTheSmallestWindow();
        const string Rows = Part + "PageTable", Cause = Part + "Row0";
        const int Allowance = 2;
        int list = HeightAtRest(app, Rows);
        // Cut off wholly, it has no height at all, and that is an answer here: AtRest takes only a height above 0.
        int cause = DrivenApp.AtRest(() => WaitFor(app, Cause).BoundingRectangle.Height + 1, "the height of the likely cause") - 1;

        app.Window.Patterns.Transform.Pattern.Resize(app.Window.BoundingRectangle.Width, 1000);
        Until(() => WaitFor(app, Rows).BoundingRectangle.Height > list + Allowance,
              $"the rows did not give way at the smallest window: the list is {list} tall there, and no taller in a tall window");
        WindowMinimumUiTests.Settle(app.Window);
        int whole = HeightAtRest(app, Cause);
        Assert.True(Math.Abs(whole - cause) <= Allowance, $"the likely cause is cut off at the smallest window: {cause} of its {whole} pixels are seen");
    }

    /// <summary>
    /// Windows' own text size is the computer's: only in a virtual machine. It
    /// holds the buttons and their words only, not that the rows give way: that
    /// is <see cref="AtTheSmallestWindowTheButtonsAreWhole"/>'s.
    /// </summary>
    [TextSizeFact]
    public void AtTwiceTheTextSizeTheButtonsAreWhole() =>
        WindowsTextSize.Real.During(200, () => { using var app = AtTheSmallestWindow(); });
}
