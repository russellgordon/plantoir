using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;

namespace Plantoir.UiTests;

/// <summary>Shared by the menu bar's tests (#488): opening a menu and reading its items as UI Automation sees them.</summary>
internal static class MenuBar
{
    /// <summary>Open one of the menu bar's menus and return its items, by AutomationId, once they are on screen.</summary>
    public static Dictionary<string, AutomationElement> Open(DrivenApp app, string menu, string anyItemId)
    {
        var top = Menu(app, menu);
        Expand();
        // A menu asked to open while the one before it is still closing stays shut, and says so:
        // it is then asked again. One that says it is open is only waited for.
        var first = Retry.WhileNull(() => DrivenApp.Once(anyItemId, () =>
                                    {
                                        var item = app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId(anyItemId));
                                        if (item is null && IsShut()) Expand();
                                        return item;
                                    }),
                                    DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result
                    ?? throw new Xunit.Sdk.XunitException($"the {menu} menu never showed {anyItemId}");
        Thread.Sleep(300);   // the enablement the flyout's opening re-reads
        // An item whose id could not be read in time (a busy machine) is not
        // an item that is missing: read again until every one has answered.
        return Retry.WhileNull(() => ItemsBeside(first), DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result
               ?? throw new Xunit.Sdk.XunitException($"the {menu} menu's items could not all be read");

        bool IsShut() => top.Patterns.ExpandCollapse.PatternOrDefault?.ExpandCollapseState.ValueOrDefault == ExpandCollapseState.Collapsed;

        void Expand()
        {
            if (top.Patterns.ExpandCollapse.IsSupported) top.Patterns.ExpandCollapse.Pattern.Expand();
            else app.ClickMiddleOf(top);
        }
    }

    /// <summary>One of the menu bar's menus, by its name: a query that was not answered in time is asked again.</summary>
    internal static AutomationElement Menu(DrivenApp app, string menu) =>
        Retry.WhileNull(() => DrivenApp.Once(menu, () => app.Window.FindFirstDescendant(cf => cf.ByName(menu).And(cf.ByControlType(ControlType.MenuItem)))),
                        DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result
        ?? throw new Xunit.Sdk.XunitException($"the menu bar has no {menu} menu");

    /// <summary>The items of the menu <paramref name="one"/> is in, by AutomationId, or null when one of them did not answer.</summary>
    private static Dictionary<string, AutomationElement>? ItemsBeside(AutomationElement one)
    {
        try
        {
            var items = new Dictionary<string, AutomationElement>();
            foreach (var item in one.Parent.FindAllChildren(cf => cf.ByControlType(ControlType.MenuItem)))
            {
                // Without an id: a greyed line under an item.
                if (item.Properties.AutomationId.ValueOrDefault is { Length: > 0 } id) items[id] = item;
            }
            return items.ContainsKey(one.AutomationId) ? items : null;
        }
        catch (Exception error) when (error is System.Runtime.InteropServices.COMException or TimeoutException
                                          or FlaUI.Core.Exceptions.PropertyNotSupportedException) { return null; }
    }

    /// <summary>
    /// Close whatever menu is open: one Escape, the innermost menu's. Waited for
    /// by the menus on screen or by the keyboard, which leaves a menu that closes:
    /// a search of the window may end at a web view (#1203). With no menu open
    /// there is nothing to wait for.
    /// </summary>
    public static void Close(DrivenApp app)
    {
        int? answered = null;
        Retry.WhileFalse(() => (answered = MenusOpen(app)) is not null, DrivenApp.LongEnough, TimeSpan.FromMilliseconds(100));
        int open = answered ?? 0;
        bool isInAMenu = TheKeyboardIsInAMenu(app);
        int[] at = app.WhatHasTheKeyboard();
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        if (open == 0 && !isInAMenu) return;
        bool closed = Retry.WhileFalse(() => (MenusOpen(app) is { } now && now < open)
                                             || (isInAMenu && app.WhatHasTheKeyboard() is { Length: > 0 } has && !has.SequenceEqual(at)),
                                       DrivenApp.LongEnough, TimeSpan.FromMilliseconds(50)).Result;
        if (!closed) Console.WriteLine($"Escape closed no menu that could be seen: {open} open before it, {MenusOpen(app)} after");
    }

    /// <summary>How many menus are on screen; null when the tree did not answer, which is not "none".</summary>
    private static int? MenusOpen(DrivenApp app)
    {
        try { return app.Window.FindAllDescendants(cf => cf.ByControlType(ControlType.Menu)).Count(menu => !menu.IsOffscreen); }
        catch (Exception) { return null; }
    }

    private static bool TheKeyboardIsInAMenu(DrivenApp app)
    {
        try
        {
            AutomationElement? focused = app.Window.Automation.FocusedElement();
            return focused?.ControlType == ControlType.Menu || focused?.Parent?.ControlType == ControlType.Menu;
        }
        catch (Exception) { return false; }
    }

    /// <summary>The trail this run's app writes (its state folder's Logs\activity.txt).</summary>
    public static string Trail(DrivenApp app) => ReadShared(Path.Combine(app.StateDirectory, "Logs", "activity.txt"));

    /// <summary>The app's own log (its state folder's startup.log).</summary>
    public static string Log(DrivenApp app) => ReadShared(Path.Combine(app.StateDirectory, "startup.log"));

    private static string ReadShared(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (IOException) { return ""; }
    }

    /// <summary>
    /// For a failure only: the activity trail's last lines, the NEWEST FIRST,
    /// because a machine's report keeps only the start of a message (#1022).
    /// </summary>
    internal static string TrailNewestFirst(DrivenApp app, int lines = 6) => $" Trail, newest first: {NewestFirst(app, Trail(app), lines)}.";

    /// <summary>The same for the app's own log.</summary>
    internal static string LogNewestFirst(DrivenApp app, int lines = 6) => $" Log, newest first: {NewestFirst(app, Log(app), lines)}.";

    /// <summary>
    /// Entries only, each with its time and no day: an error's stack is many
    /// lines under its entry, and says less than the entry does.
    /// </summary>
    private static string NewestFirst(DrivenApp app, string text, int count)
    {
        var entries = new List<string>();
        foreach (string line in text.Split('\n'))
        {
            var dated = System.Text.RegularExpressions.Regex.Match(line, @"^\[?\d{4}-\d\d-\d\d (?<rest>\d\d:\d\d:\d\d.*)$",
                                                                   System.Text.RegularExpressions.RegexOptions.CultureInvariant);
            if (dated.Success) entries.Add(Shortened(app, dated.Groups["rest"].Value));
        }
        if (entries.Count == 0) return "nothing";
        entries.Reverse();
        return string.Join(" / ", entries.Take(count));
    }

    /// <summary>One line of a failure's message: the run's own long folders by a word, and no more than 120 characters.</summary>
    internal static string Shortened(DrivenApp app, string line)
    {
        string said = WithShortFolders(app, line);
        return said.Length <= 120 ? said : said[..120] + "…";
    }

    /// <summary>The same for a line a program printed, whose end says the most: "returned non-zero exit status 1".</summary>
    internal static string ItsEnd(DrivenApp app, string line)
    {
        string said = WithShortFolders(app, line);
        return said.Length <= 80 ? said : "…" + said[^80..];
    }

    private static string WithShortFolders(DrivenApp app, string line) =>
        line.Trim().Replace(app.WorkspacePath, "<folder>", StringComparison.OrdinalIgnoreCase)
                   .Replace(app.StateDirectory, "<state>", StringComparison.OrdinalIgnoreCase);

    /// <summary>Wait for the one open ContentDialog, or fail saying what was expected.</summary>
    public static AutomationElement Dialog(DrivenApp app, string what) =>
        Retry.WhileNull(() => app.OpenDialog(), DrivenApp.LongEnough, TimeSpan.FromMilliseconds(250)).Result
        ?? throw new Xunit.Sdk.XunitException($"{what} never opened a dialog");

    /// <summary>Close the open dialog by its Close button and wait for it to go.</summary>
    public static void CloseDialog(DrivenApp app)
    {
        // One look at a dialog that is still opening may find none of its buttons.
        var dialog = Retry.WhileNull(() => app.OpenDialog(), DrivenApp.LongEnough, TimeSpan.FromMilliseconds(100)).Result
                     ?? throw new Xunit.Sdk.XunitException("there was no dialog to close");
        dialog.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"))!.AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, DrivenApp.LongEnough).Result, "the dialog would not close");
    }
}

/// <summary>
/// #488 through the real window: the Course and Section menus REACH
/// what their context-menu and toolbar twins reach — each item opens its own
/// dialog, which is then cancelled, so nothing is changed or scheduled.
/// </summary>
[Collection("drives the real app")]
public class MenuBarReachUiTests
{
    [UiFact]
    public void CourseAndSectionItemsOpenWhatTheirOtherRoutesOpen()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);

        // Course ▸ Add Section… on a selected course.
        app.ClickOnceShown("sidebar-ICS3U", "the ICS3U row");
        EndToEnd.PressMenuBarItem(app, "Course", "courseAddSection");
        var addSection = MenuBar.Dialog(app, "Course > Add Section…");
        Assert.Equal("Add a Section to ICS3U", addSection.Name);
        MenuBar.CloseDialog(app);

        // Course ▸ Copy a Page from This Course…
        EndToEnd.PressMenuBarItem(app, "Course", "courseCopyAPage");
        Assert.NotNull(MenuBar.Dialog(app, "Course > Copy a Page…"));
        EndToEnd.CloseCopyAPage(app);

        // Section ▸ Schedule Deploy… on a selected section: the sheet, then Cancel.
        app.SelectSection("ICS3U", 1);
        EndToEnd.PressMenuBarItem(app, "Section", "sectionScheduleDeploy");
        var schedule = MenuBar.Dialog(app, "Section > Schedule Deploy…");
        Assert.Equal("Schedule a deploy of ICS3U Section 1", schedule.Name);   // ruling 223.15
        List<string> said = DrivenApp.TextsUnder(schedule);
        // The label, and each fact as a row, its label read with its value (ruling 222.11).
        Assert.Contains(Plantoir.Core.Assist.ScheduledDeploy.DeployAtLabel, said);
        Assert.Contains("Until then, Stay signed in, and leave this PC on and awake, plugged in, with the lid open", said);
        Assert.Contains("If it is off or asleep, Windows deploys the next time the PC is on and you are signed in", said);
        Assert.DoesNotContain(Plantoir.Core.Assist.ScheduledDeploy.OnBatterySleepsSooner, said);
        MenuBar.CloseDialog(app);
    }

    /// <summary>
    /// Schedule Deploy's time starts and ends where the day above it does (ruling
    /// 257.2). The box is measured, not the picker round it: the picker is as wide
    /// as the day even when WinUI holds its box to 456.
    /// </summary>
    [UiFact]
    public void TheTimeToDeployLinesUpWithTheDay()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        app.SelectSection("ICS3U", 1);
        EndToEnd.PressMenuBarItem(app, "Section", "sectionScheduleDeploy");
        var schedule = MenuBar.Dialog(app, "Section > Schedule Deploy…");
        var day = Part(schedule, "scheduleDeployDay");
        var time = Part(Part(schedule, "scheduleDeployTime"), "FlyoutButton");

        // One pixel either way: each edge is rounded to a whole pixel by itself.
        bool linesUp = Retry.WhileFalse(() => Math.Abs(day.BoundingRectangle.Left - time.BoundingRectangle.Left) <= 1
                                              && Math.Abs(day.BoundingRectangle.Right - time.BoundingRectangle.Right) <= 1
                                              && time.BoundingRectangle.Width > 0,
                                        DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result;
        Assert.True(linesUp, $"the time ({time.BoundingRectangle}) does not line up with the day ({day.BoundingRectangle})");
        MenuBar.CloseDialog(app);

        static AutomationElement Part(AutomationElement under, string automationId) =>
            Retry.WhileNull(() => under.FindFirstDescendant(cf => cf.ByAutomationId(automationId)), DrivenApp.LongEnough).Result
            ?? throw new Xunit.Sdk.XunitException($"the Schedule Deploy dialog has no {automationId}");
    }
}

/// <summary>
/// #488: with a dialog up, every Course and Section item is greyed
/// (<c>subjectMenus</c> → <c>sheetIsUp</c>), and a menu key pressed under it
/// runs nothing. The key's positive control is the #191 arrival record: the
/// same Ctrl+Shift+D, pressed with no dialog up, is recorded as "passed" —
/// so its absence under the dialog means the key was kept from the item, not
/// that the keystroke went somewhere else.
/// </summary>
[Collection("drives the real app")]
public class MenuGreysUnderADialogUiTests
{
    private const string Code = "UIMENU";

    private static List<string> Arrivals(DrivenApp app) => AcceleratorUnderDialogUiTests.Arrivals(app);

    [UiFact]
    public void EveryCourseAndSectionItemIsGreyedUnderADialog_AndDeploysKeyRunsNothing()
    {
        // A deploy folder that is there, and a class dated after the next one: Deploy is live,
        // and the press asks about that class before anything is built. Not a missing account
        // (#1129) or a folder that is gone (#986): both grey Deploy.
        using var app = new DrivenApp(courses =>
        {
            string published = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(courses)!)!, "published");
            Directory.CreateDirectory(published);
            string classes = Path.Combine(EndToEnd.WriteCourse(courses, Code, "Menu Course", new[] { "Concepts" },
                                                               EndToEnd.PublishesTo(published)), "section1", "All Classes");
            for (int day = 0; day < 4; day++)
            {
                string date = DateTime.Now.Date.AddDays(day).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                EndToEnd.WritePage(Path.Combine(classes, $"Unit 1, Day {day + 1}.md"),
                                   $"title: Unit 1, Day {day + 1}\npublish: true\ncreated: {date}T07:00:00.000-0400", "Lesson");
            }
        });
        app.SelectSection(Code, 1);

        // With no dialog: Section ▸ Deploy… is live (the control for the greying).
        var live = MenuBar.Open(app, "Section", "sectionDeploy");
        Assert.True(live["sectionDeploy"].IsEnabled, "Section > Deploy… was greyed with nothing in the way");
        MenuBar.Close(app);

        // The key's control: Ctrl+Shift+D with no dialog arrives, and the
        // deploy asks its question in a dialog, which is cancelled at the end.
        app.Window.Focus();
        int before = Arrivals(app).Count;
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.SHIFT, VirtualKeyShort.KEY_D);
        Assert.True(Retry.WhileFalse(() => Arrivals(app).Skip(before).Contains("Ctrl+Shift+D passed"),
                                     DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result,
                    $"Ctrl+Shift+D, pressed with no dialog up, never reached Section > Deploy… Recorded: {string.Join(", ", Arrivals(app))}");
        Retry.WhileNull(() => app.OpenDialog(), TimeSpan.FromSeconds(60), TimeSpan.FromMilliseconds(250));   // the saved pages are read first
        string question = MenuBar.Dialog(app, "Ctrl+Shift+D").Name;
        Assert.Equal(Plantoir.Core.Assist.AssistWording.LaterClassesTitle, question);

        // Under that dialog: the key again, and nothing passes.
        int under = Arrivals(app).Count;
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.SHIFT, VirtualKeyShort.KEY_D);
        Thread.Sleep(1200);
        Assert.DoesNotContain(Arrivals(app).Skip(under), line => line.EndsWith(" passed", StringComparison.Ordinal));
        Assert.Equal(question, app.OpenDialog()?.Name);   // the same one dialog, not a second deploy's

        // And every Course and Section item greyed while it is up.
        foreach (var (menu, anyId) in new[] { ("Course", "courseAddSection"), ("Section", "sectionDeploy") })
        {
            var items = MenuBar.Open(app, menu, anyId);
            var live2 = items.Where(pair => pair.Value.IsEnabled).Select(pair => pair.Key)
                             .Where(id => id is not ("courseReviseWith" or "sectionReviseWith")).ToList();
            MenuBar.Close(app);
            Assert.True(live2.Count == 0, $"{menu} items live under a dialog: {string.Join(", ", live2)}");
        }
        MenuBar.CloseDialog(app);
    }
}

/// <summary>
/// #488: File ▸ Open Recent through the real window — the folders opened,
/// newest first; choosing one switches the window; a folder that has gone
/// says why and the window keeps its folder; Clear Menu empties it and says
/// so on the trail.
/// </summary>
[Collection("drives the real app")]
public class OpenRecentUiTests
{
    [UiFact]
    public void TheFoldersOpenedAreOfferedNewestFirst_AndAGoneOneSaysWhy()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        string second = app.Scratch("RecentB");
        Plantoir.Core.Models.ToolchainMirror.InitializeWorkspace(
            second, Path.Combine(Path.GetDirectoryName(DrivenApp.ExecutablePath)!, "Toolchain"));
        EndToEnd.WriteCourse(Path.Combine(second, "courses"), "RECENTB", "Second Folder's Course", new[] { "Concepts" });

        // Open the second folder the ordinary way.
        EndToEnd.PressMenuBarItem(app, "File", "fileOpenWorkingFolder");
        EndToEnd.ChooseInFolderPicker(app, second);
        Assert.NotNull(app.FindOrNull("sidebar-RECENTB", DrivenApp.LongEnough));

        // Open Recent lists it first, then the folder the window started on.
        var file = MenuBar.Open(app, "File", "fileOpenWorkingFolder");
        var recent = file["fileOpenRecent"];
        recent.Patterns.ExpandCollapse.Pattern.Expand();
        var first = Retry.WhileNull(() => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("openRecentFolder0")),
                                    DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result!;
        var then = app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("openRecentFolder1"))!;
        Assert.Equal("RecentB", first.Name);
        Assert.Equal(Path.GetFileName(app.WorkspacePath), then.Name);

        // Choosing the older one switches the window back to it.
        DrivenApp.PressMenuItem(then);
        Assert.NotNull(app.FindOrNull("sidebar-ICS3U", DrivenApp.LongEnough));
        Assert.Contains("from File ▸ Open Recent", MenuBar.Trail(app));

        // A folder that has gone: it says why, and the window keeps its folder.
        Directory.Delete(second, recursive: true);
        file = MenuBar.Open(app, "File", "fileOpenWorkingFolder");
        file["fileOpenRecent"].Patterns.ExpandCollapse.Pattern.Expand();
        var gone = Retry.WhileNull(() => app.Desktop.FindFirstDescendant(cf => cf.ByName("RecentB").And(cf.ByControlType(ControlType.MenuItem))),
                                   DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result!;
        DrivenApp.PressMenuItem(gone);
        var wording = EndToEnd.Contract()["openRecent"]!["wording"]!;
        var dialog = MenuBar.Dialog(app, "a gone folder from Open Recent");
        Assert.Equal(wording["title"]!.ToString().Replace("{folder}", "RecentB"), dialog.Name);
        Assert.Contains(wording["gone"]!.ToString(), DrivenApp.TextsUnder(dialog));
        MenuBar.CloseDialog(app);
        Assert.NotNull(app.FindOrNull("sidebar-ICS3U", DrivenApp.LongEnough));
        Assert.Contains("working folder not reopened (gone) — a folder chosen from Open Recent", MenuBar.Trail(app));

        // Clear Menu.
        file = MenuBar.Open(app, "File", "fileOpenWorkingFolder");
        file["fileOpenRecent"].Patterns.ExpandCollapse.Pattern.Expand();
        var clear = Retry.WhileNull(() => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("openRecentClearMenu")),
                                    DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result!;
        DrivenApp.PressMenuItem(clear);
        Assert.True(Retry.WhileFalse(() => MenuBar.Trail(app).Contains("recent working folders cleared — 2 folders"),
                                     DrivenApp.LongEnough).Result, "Clear Menu wrote no line on the trail");
        file = MenuBar.Open(app, "File", "fileOpenWorkingFolder");
        file["fileOpenRecent"].Patterns.ExpandCollapse.Pattern.Expand();
        Thread.Sleep(500);
        Assert.Null(app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("openRecentFolder0")));
        MenuBar.Close(app);
        MenuBar.Close(app);
    }
}

/// <summary>
/// #990 (Russell's ruling of 2026-11-20, grouping A) through the real window:
/// the menu bar reads File · Course · Section · Classes · View · Help, and the
/// Section and Classes menus draw <c>SubjectMenuLayout</c> (the contract's
/// <c>subjectMenus.layout</c>) line for line, a separator between groups and
/// nowhere else; every item is DRAWN and dimmed where the rule greys it,
/// never hidden; and Copy a Page answers its ruled key, Ctrl+Shift+K.
/// </summary>
[Collection("drives the real app")]
public class SectionAndClassesUiTests
{
    private const string Separator = "----";

    /// <summary>The gaps between items, in pixels, of the menu last read.</summary>
    private static string LastGaps = "";

    /// <summary>What a menu should read, by AutomationId, from the layout.</summary>
    private static List<string> Expected(Plantoir.Core.Models.SubjectMenuLayout.Menu menu)
    {
        var lines = new List<string>();
        bool first = true;
        foreach (var group in Plantoir.Core.Models.SubjectMenuLayout.Groups(menu))
        {
            if (!first) lines.Add(Separator);
            first = false;
            foreach (var entry in group)
            {
                switch (entry)
                {
                    case Plantoir.Core.Models.SubjectMenuLayout.Entry.OfSubmenu:
                        lines.Add("sectionReviseWith");
                        break;
                    case Plantoir.Core.Models.SubjectMenuLayout.Entry.OfItem(var item):
                        lines.Add(Plantoir.Core.Models.SubjectMenuLayout.AutomationIdHere(menu, item));
                        // #514's second visible Preview item, drawn under it while no preview runs.
                        if (item == Plantoir.Core.Models.SubjectMenuRules.Item.Preview) lines.Add("sectionPreviewAlternate");
                        break;
                }
            }
        }
        return lines;
    }

    /// <summary>
    /// Open a menu and read its lines in order: each item's AutomationId, and
    /// a separator as "----". A <c>MenuFlyoutSeparator</c> has no UI Automation
    /// element at all, so the separator cannot be read as an element: measured
    /// in the VM on 2026-11-20 (#990 review), the RAW view under the open
    /// flyout's <c>MenuFlyout</c> and its <c>Popup</c> holds the
    /// <c>MenuFlyoutItem</c>s and their text and nothing else (WinUI gives the
    /// separator no automation peer). So it is read where it is drawn, from
    /// the gaps between items compared with EACH OTHER, never with a number of
    /// pixels (<see cref="SeparatorGaps"/>): at any scaling every gap inside a
    /// group is the same drawn spacing and every gap across a separator is that
    /// spacing plus the separator, so the gaps fall into two sets. The groups
    /// themselves are pinned without pixels by
    /// <c>SubjectMenuLayoutContractTests</c>, against the lists the window
    /// draws from.
    /// </summary>
    private static List<(string Line, AutomationElement? Element)> Read(DrivenApp app, string menu, string anyItemId)
    {
        MenuBar.Open(app, menu, anyItemId);
        var first = app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId(anyItemId))!;
        var items = new List<(string Id, AutomationElement Element, System.Drawing.Rectangle Box)>();
        foreach (var child in first.Parent.FindAllChildren(cf => cf.ByControlType(ControlType.MenuItem)))
        {
            string id;
            try { id = child.AutomationId; } catch { continue; }
            items.Add((id, child, child.BoundingRectangle));
        }
        items.Sort((one, other) => one.Box.Top.CompareTo(other.Box.Top));
        var gaps = new List<int>();
        for (int index = 1; index < items.Count; index++) gaps.Add(items[index].Box.Top - items[index - 1].Box.Bottom);
        LastGaps = string.Join(", ", gaps);
        var across = SeparatorGaps(gaps);
        var lines = new List<(string, AutomationElement?)>();
        for (int index = 0; index < items.Count; index++)
        {
            if (index > 0 && across.Contains(index - 1)) lines.Add((Separator, null));
            lines.Add((items[index].Id, items[index].Element));
        }
        return lines;
    }

    /// <summary>
    /// Which gaps hold a separator, read from the gaps alone, at any scaling.
    /// Sorted, the gaps are split where two neighbouring values differ the
    /// most: below that jump are the gaps inside a group, above it the gaps
    /// across a separator. The split counts only when it is unambiguous: the
    /// jump must be wider than the spread inside either set (the spread being
    /// the device-pixel rounding of one drawn spacing), or each set must be one
    /// spacing's rounding at most (<see cref="OneSpacingSpan"/>) with no second
    /// jump as wide: 3, 4, 5 and 7, 8, 9, as the Section menu's nineteen gaps
    /// are. Otherwise the test fails
    /// saying it cannot tell the two apart, rather than guess. Gaps that are
    /// all of ONE kind fail too (#990 review 3, low 2): gaps that span no more
    /// than <see cref="OneSpacingSpan"/> can all be one spacing rounded to
    /// device pixels, so whether they are all separators or none cannot be
    /// read from them (4 and 5 with no separator, 7 and 8 with every gap one;
    /// all equal likewise). Every menu read this way has both kinds. A missing
    /// or extra separator then shows as a line out of place against the
    /// layout, which is the assertion that fails.
    /// </summary>
    internal static HashSet<int> SeparatorGaps(IReadOnlyList<int> gaps)
    {
        var across = new HashSet<int>();
        if (gaps.Count == 0) return across;
        if (gaps.Max() - gaps.Min() <= OneSpacingSpan)
            throw new Xunit.Sdk.XunitException(
                $"the menu's gaps are all of one kind, so whether they are all separators or none cannot be read: {string.Join(", ", gaps)}");
        var sorted = gaps.Distinct().OrderBy(gap => gap).ToList();
        int widest = 0, splitAbove = 0, jumpsAsWide = 0;
        for (int index = 1; index < sorted.Count; index++)
        {
            int jump = sorted[index] - sorted[index - 1];
            if (jump == widest) jumpsAsWide++;
            if (jump > widest) { widest = jump; splitAbove = sorted[index - 1]; jumpsAsWide = 1; }
        }
        var inside = gaps.Where(gap => gap <= splitAbove).ToList();
        var between = gaps.Where(gap => gap > splitAbove).ToList();
        int spread = Math.Max(inside.Max() - inside.Min(), between.Max() - between.Min());
        bool eachIsOneSpacing = spread <= OneSpacingSpan && jumpsAsWide == 1;
        if (widest <= spread && !eachIsOneSpacing)
            throw new Xunit.Sdk.XunitException(
                $"the menu's gaps do not fall into two clear sets, so its separators cannot be read: {string.Join(", ", gaps)}");
        for (int index = 0; index < gaps.Count; index++)
            if (gaps[index] > splitAbove) across.Add(index);
        return across;
    }

    /// <summary>
    /// The most the gaps of ONE drawn spacing differ once rounded to device
    /// pixels: each gap is the difference of two rounded edges, and the rule
    /// tests already take 7 and 9 as one spacing at a larger scaling (2
    /// pixels apart), so gaps spanning no more than this may all be one kind.
    /// Derived from that reading, not adjusted until a test passed.
    /// </summary>
    internal const int OneSpacingSpan = 2;

    /// <summary>
    /// With <c>PLANTOIR_UI_CAPTURE_DIR</c> set, a picture of the screen with the
    /// menu open, for the hand-back (#990's captures); otherwise nothing.
    /// </summary>
    private static void CaptureIfAsked(DrivenApp app, string menu, string anyItemId, string fileName)
    {
        if (Environment.GetEnvironmentVariable("PLANTOIR_UI_CAPTURE_DIR") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        MenuBar.Open(app, menu, anyItemId);
        FlaUI.Core.Capturing.Capture.Screen().ToFile(Path.Combine(folder, fileName));
        MenuBar.Close(app);
    }

    /// <summary>The app's own menu bar's titles, in order (not the title bar's System menu).</summary>
    private static string MenuBarTitles(DrivenApp app) =>
        string.Join(", ", app.Window.FindAllDescendants(cf => cf.ByControlType(ControlType.MenuItem))
            .Where(e => e.Parent?.ControlType == ControlType.MenuBar && e.Name != "System").Select(e => e.Name));

    /// <summary>Whether the menu bar comes to read <paramref name="expected"/>, waited for as every element here is.</summary>
    private static bool MenuBarComesToRead(DrivenApp app, string expected) =>
        Retry.WhileFalse(() => MenuBarTitles(app) == expected, DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result;

    /// <summary>
    /// Russell's ruling on #990 (2026-11-20 evening): "in a club the menu
    /// itself is titled Meetings, on both platforms, so no sentence a club's
    /// teacher reads says 'class'." The title follows the selected course
    /// live (<c>subjectMenus.layout.titleForAMeeting</c>): a course reads
    /// Classes, a club (its pages called meetings) reads Meetings with the
    /// same items, and back. MUST FAIL with the title set once when the menu
    /// is built.
    /// </summary>
    [UiFact]
    public void TheClassesMenuIsTitledMeetingsWhileAClubIsSelected()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        const string ForACourse = "File, Edit, Course, Section, Classes, View, Help";
        const string ForAClub = "File, Edit, Course, Section, Meetings, View, Help";

        app.ClickOnceShown("sidebar-ICS3U", "the ICS3U row");
        Assert.True(MenuBarComesToRead(app, ForACourse), $"a course's menu bar reads {MenuBarTitles(app)}");

        app.ClickOnceShown("sidebar-" + CourseFixtures.Club, "the club's row");
        Assert.True(MenuBarComesToRead(app, ForAClub), $"a club's menu bar reads {MenuBarTitles(app)}");
        var meetings = MenuBar.Open(app, "Meetings", "classesClassDates");
        Assert.Equal(Expected(Plantoir.Core.Models.SubjectMenuLayout.Menu.Classes).Where(line => line != Separator).OrderBy(id => id),
                     meetings.Keys.OrderBy(id => id));
        // #1027: its items say meeting too (subjectMenus.layout.itemTitles),
        // and none says class. MUST FAIL with the items' words set once.
        foreach (var (id, element) in meetings)
        {
            var item = Enum.GetValues<Plantoir.Core.Models.SubjectMenuRules.Item>()
                .Single(i => Plantoir.Core.Models.SubjectMenuLayout.MenuContaining(i) == Plantoir.Core.Models.SubjectMenuLayout.Menu.Classes
                             && Plantoir.Core.Models.SubjectMenuLayout.AutomationIdHere(Plantoir.Core.Models.SubjectMenuLayout.Menu.Classes, i) == id);
            Assert.Equal(Plantoir.Core.Models.SubjectMenuLayout.TitleHere(item, Plantoir.Core.Models.ClassNoun.Meeting), element.Name);
            Assert.DoesNotMatch(@"\b[Cc]lass(es)?\b", element.Name);
        }
        MenuBar.Close(app);
        var section = MenuBar.Open(app, "Section", "sectionPublishPages");
        Assert.Equal(Plantoir.Core.Models.SubjectMenuLayout.TitleHere(Plantoir.Core.Models.SubjectMenuRules.Item.PublishClassForADate, Plantoir.Core.Models.ClassNoun.Meeting),
                     section["sectionPublishClassForADate"].Name);
        MenuBar.Close(app);
        CaptureIfAsked(app, "Meetings", "classesClassDates", "windows-meetings-menu.png");

        // Meeting Dates… opens the Class Dates dialog on the club, with its
        // title and no sentence that explains, as RENDERED (ruling 225.4,
        // #886). MUST FAIL with either sentence back.
        app.SelectSection(CourseFixtures.Club, 1);
        EndToEnd.PressMenuBarItem(app, "Meetings", "classesClassDates");
        var dates = MenuBar.Dialog(app, "Meetings > Meeting Dates…");
        string[] Texts() => dates.FindAllDescendants(cf => cf.ByControlType(ControlType.Text)).Select(text => text.Properties.Name.ValueOrDefault ?? "").ToArray();
        string clubTitle = $"When does {CourseFixtures.Club} Section 1 meet?";
        Assert.True(Retry.WhileFalse(() => Texts().Contains(clubTitle), DrivenApp.LongEnough).Result,
                    "the Meeting Dates dialog does not show the club's title: " + string.Join(" | ", Texts()));
        // The first line of the form is drawn, so the form is all there to read.
        Assert.True(Retry.WhileFalse(() => Texts().Contains("One date per line. A heading row and blank lines are fine."), DrivenApp.LongEnough).Result,
                    "the Meeting Dates dialog does not show its form: " + string.Join(" | ", Texts()));
        Assert.DoesNotContain(Texts(), text => text.Contains("Give Plantoir the", StringComparison.Ordinal)
                                               || text.Contains("kept inside the course folder", StringComparison.Ordinal));
        if (Environment.GetEnvironmentVariable("PLANTOIR_UI_CAPTURE_DIR") is { Length: > 0 } captures)
            FlaUI.Core.Capturing.Capture.Screen().ToFile(Path.Combine(captures, "windows-meeting-dates-dialog.png"));
        MenuBar.CloseDialog(app);
        Assert.Contains("Meetings ▸ Meeting Dates…", MenuBar.Trail(app));

        app.ClickOnceShown("sidebar-ICS3U", "the ICS3U row");
        Assert.True(MenuBarComesToRead(app, ForACourse), $"back on a course the menu bar reads {MenuBarTitles(app)}");
    }

    [UiFact]
    public void TheMenusDrawTheLayout_EveryItemDrawnAndDimmedWhereTheRuleGreysIt()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);

        // The menu bar's order, Classes after Section: the app's own bar, not
        // the window's title-bar System menu, which UI Automation also shows
        // as a menu bar.
        var titles = app.Window.FindAllDescendants(cf => cf.ByControlType(ControlType.MenuItem))
            .Where(e => e.Parent?.ControlType == ControlType.MenuBar && e.Name != "System").Select(e => e.Name).ToList();
        Assert.Equal(new[] { "File", "Edit", "Course", "Section", "Classes", "View", "Help" }, titles);

        // A COURSE row selected: the rule greys every Section and Classes item,
        // and every one is still drawn, in the layout's order and groups.
        app.ClickOnceShown("sidebar-ICS3U", "the ICS3U row");
        foreach (var (menu, title, anyId) in new[]
                 {
                     (Plantoir.Core.Models.SubjectMenuLayout.Menu.Section, "Section", "sectionPublishPages"),
                     (Plantoir.Core.Models.SubjectMenuLayout.Menu.Classes, "Classes", "classesClassDates"),
                 })
        {
            var lines = Read(app, title, anyId);
            var drawn = lines.Select(l => l.Line).ToList();
            Assert.True(Expected(menu).SequenceEqual(drawn),
                $"{title}: expected {string.Join(", ", Expected(menu))}\n drawn {string.Join(", ", drawn)}\n gaps {LastGaps}");
            var live = lines.Where(l => l.Element is not null && l.Line != "sectionReviseWith" && l.Element.IsEnabled)
                            .Select(l => l.Line).ToList();
            Assert.True(live.Count == 0, $"{title} items live on a course row: {string.Join(", ", live)}");
            foreach (var (line, element) in lines)
            {
                if (element is null || line is "sectionReviseWith" or "sectionPreview" or "sectionPreviewAlternate") continue;
                var item = Enum.GetValues<Plantoir.Core.Models.SubjectMenuRules.Item>()
                    .Single(i => Plantoir.Core.Models.SubjectMenuLayout.MenuContaining(i) == menu
                                 && Plantoir.Core.Models.SubjectMenuLayout.AutomationIdHere(menu, i) == line);
                Assert.Equal(Plantoir.Core.Models.SubjectMenuLayout.TitleHere(item, Plantoir.Core.Models.ClassNoun.Class), element.Name);
            }
            MenuBar.Close(app);
        }

        // A SECTION row selected: the Classes items come live, and Remove
        // Section reads without an ellipsis.
        app.SelectSection("ICS3U", 1);
        CaptureIfAsked(app, "Section", "sectionPublishPages", "windows-section-menu.png");
        CaptureIfAsked(app, "Classes", "classesClassDates", "windows-classes-menu.png");
        var classes = MenuBar.Open(app, "Classes", "classesClassDates");
        Assert.True(classes["classesClassDates"].IsEnabled, "Classes > Class Dates… was greyed on a live section");
        Assert.True(classes["classesReDateClasses"].IsEnabled, "Classes > Re-date Classes… was greyed on a live section");
        MenuBar.Close(app);
        var section = MenuBar.Open(app, "Section", "sectionRemoveSection");
        Assert.Equal("Remove Section", section["sectionRemoveSection"].Name);
        Assert.Equal("Remove Scheduled Deploy", section["sectionCancelScheduledDeploy"].Name);
        Assert.Equal("Check Website", section["sectionCheckWebsite"].Name);
        Assert.False(section["sectionCheckWebsite"].IsEnabled, "Section > Check Website was live with no website");
        Assert.Equal("Change Deploy Time…", section["sectionChangeDeployTime"].Name);
        Assert.False(section["sectionChangeDeployTime"].IsEnabled, "Section > Change Deploy Time… was live with no deploy scheduled");
        MenuBar.Close(app);

        // Classes > Class Dates… opens the section's class dates, as the row's menu does.
        EndToEnd.PressMenuBarItem(app, "Classes", "classesClassDates");
        Assert.NotNull(MenuBar.Dialog(app, "Classes > Class Dates…"));
        MenuBar.CloseDialog(app);
        Assert.Contains("Classes ▸ Class Dates…", MenuBar.Trail(app));
    }

    /// <summary>#990: Copy a Page from This Course… answers Ctrl+Shift+K (the mac's Shift-Command-K).</summary>
    [UiFact]
    public void CopyAPageAnswersCtrlShiftK()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        app.ClickOnceShown("sidebar-ICS3U", "the ICS3U row");
        app.Window.Focus();
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.SHIFT, VirtualKeyShort.KEY_K);
        Assert.NotNull(MenuBar.Dialog(app, "Ctrl+Shift+K"));
        EndToEnd.CloseCopyAPage(app);
    }
}
