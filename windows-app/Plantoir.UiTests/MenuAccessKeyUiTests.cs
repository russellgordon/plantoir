using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// #1088 through the real window: the menus open from the keyboard with Alt
/// and a letter, and the letter of an item presses it. Which letter is whose
/// is <c>MenuAccessKeysTests</c>'; what only a machine can say is here: that a
/// title pressed together with Alt leaves its items' letters live, that Alt
/// still does what it did for Preview (<c>PreviewStartPageUiTests</c> too), what
/// a dialog does to the letters, and that an Edit item reached this way acts
/// on the box the keyboard was in (#949 E3c).
/// </summary>
[Collection("drives the real app")]
public class MenuAccessKeyUiTests
{
    private static readonly TimeSpan Patience = DrivenApp.LongEnough;

    /// <summary>Alt held, the letter pressed, Alt let go: one press, as Alt+F is typed.</summary>
    private static void AltAnd(char letter)
    {
        using (Keyboard.Pressing(VirtualKeyShort.ALT)) Keyboard.Type(letter);
        Wait.UntilInputIsProcessed();
    }

    /// <summary>Alt pressed and let go by itself, which shows the letters.</summary>
    private static void TapAlt()
    {
        Keyboard.Type(VirtualKeyShort.ALT);
        Wait.UntilInputIsProcessed();
    }

    private static AutomationElement? OnScreen(DrivenApp app, string id, TimeSpan? within = null) =>
        Retry.WhileNull(() => DrivenApp.Once(id, () => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId(id))),
                        within ?? Patience, TimeSpan.FromMilliseconds(200)).Result;

    private static AutomationElement TheMenuShows(DrivenApp app, string id, string pressed) =>
        OnScreen(app, id) ?? throw new Xunit.Sdk.XunitException($"{pressed} never showed {id}");

    /// <summary>
    /// Whether an item's letter comes to be drawn: the letters answer a key once
    /// they are on screen, which can be after the menu is. Asked, not asserted:
    /// what the key does is what is tested, and a failure there says this too.
    /// </summary>
    private static bool ItsLetterIsDrawn(DrivenApp app, AutomationElement item) =>
        Retry.WhileFalse(() =>
        {
            string letter = (item.Properties.AccessKey.ValueOrDefault ?? "") is { Length: > 0 } key ? key[^1..] : "";
            return letter.Length > 0
                   && app.Desktop.FindAllDescendants(cf => cf.ByControlType(ControlType.Text).And(cf.ByProcessId(app.ProcessId)))
                         .Any(text => text.Properties.Name.ValueOrDefault == letter && text.Parent?.Properties.ClassName.ValueOrDefault == "Popup");
        }, Patience, TimeSpan.FromMilliseconds(100), ignoreException: true).Result;

    private static void ComesFree(AutomationElement item, string what) =>
        Assert.True(Retry.WhileFalse(() => item.IsEnabled, Patience, TimeSpan.FromMilliseconds(100)).Result, $"{what} stayed greyed");

    [UiFact]
    public void AltAndCOpensCourseAndTheItemsLetterPressesIt()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        app.SelectCourse(CourseFixtures.Renamed);
        // Another course's settings, open already, look the same to SelectCourse: the menu acts on the selected row.
        DrivenApp.Until(() => app.Find("sidebar-" + CourseFixtures.Renamed, "the course's row").Patterns.SelectionItem.Pattern.IsSelected.Value,
                        "the course's row was never selected");
        app.BringToFront();
        AltAnd('c');
        TheMenuShows(app, "courseAddSection", "Alt+C");
        WindowPicture.IfAsked(app.Window, "access-keys-course");
        // Only a letter that is live does this: with no letters showing, the key goes nowhere.
        Keyboard.Type('a');
        Assert.Equal($"Add a Section to {CourseFixtures.Renamed}", MenuBar.Dialog(app, "Alt+C, then A").Name);
        MenuBar.CloseDialog(app);
    }

    /// <summary>One key at a time, with a submenu on the way, whose own letters follow it: File, Open Recent, Clear Menu.</summary>
    [UiFact]
    public void AltThenLettersReachAnItemInsideASubmenu()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        app.BringToFront();
        TapAlt();
        WindowPicture.IfAsked(app.Window, "access-keys-bar");
        Keyboard.Type('f');
        TheMenuShows(app, "fileOpenRecent", "Alt, then F");
        Keyboard.Type(char.ToLowerInvariant(MenuAccessKeys.For("fileOpenRecent")[0]));
        TheMenuShows(app, "openRecentClearMenu", "Alt, F, then Open Recent's letter");
        Keyboard.Type(char.ToLowerInvariant(MenuAccessKeys.For("openRecentClearMenu")[0]));
        Assert.True(Retry.WhileFalse(() => MenuBar.Trail(app).Contains("recent working folders cleared"), Patience).Result,
                    "Clear Menu's letter did not press it");
    }

    [UiFact]
    public void ClassesIsLAndMeetingsIsMInAClub()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        app.SelectCourse(CourseFixtures.NeverAsked);
        app.BringToFront();
        AltAnd('l');
        Assert.Equal("Add Class…", TheMenuShows(app, "classesAddClass", "Alt+L").Name);
        MenuBar.Close(app);
        MenuBar.Close(app);

        app.SelectCourse(CourseFixtures.Club);
        app.BringToFront();
        AltAnd('m');
        Assert.Equal("Add Meeting…", TheMenuShows(app, "classesAddClass", "Alt+M in a club").Name);
        MenuBar.Close(app);
        MenuBar.Close(app);
    }

    [UiFact]
    public void TheSectionMenusLettersArePictured()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        app.SelectSection(CourseFixtures.Renamed, 1);
        app.BringToFront();
        AltAnd('s');
        TheMenuShows(app, "sectionDeploy", "Alt+S");
        WindowPicture.IfAsked(app.Window, "access-keys-section");
        MenuBar.Close(app);
        MenuBar.Close(app);
    }

    /// <summary>With a section selected, in every menu and in Open Recent's own: a letter is beside the row it presses, and a greyed row has none.</summary>
    [UiFact]
    public void EveryLetterIsDrawnOnItsOwnRow()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        app.SelectSection(CourseFixtures.Renamed, 1);
        app.BringToFront();
        var titles = MenuAccessKeys.ForTheBar(ClassNoun.Class);
        foreach (var (menu, anItem) in new[]
                 {
                     ("File", "fileNewWindow"), ("Edit", "editUndo"), ("Course", "courseKeepACopy"), ("Section", "sectionDeploy"),
                     ("Classes", "classesAddClass"), ("View", "viewBack"), ("Help", "helpPlantoirHelp"),
                 })
        {
            AltAnd(char.ToLowerInvariant(titles[menu][0]));
            EachRowHasItsLetter(app, TheMenuShows(app, anItem, "Alt and " + titles[menu]), menu);
            if (menu == "File")
            {
                Keyboard.Type(char.ToLowerInvariant(MenuAccessKeys.For("fileOpenRecent")[0]));
                EachRowHasItsLetter(app, TheMenuShows(app, "openRecentClearMenu", "Open Recent's letter"), "Open Recent");
                MenuBar.Close(app);
            }
            MenuBar.Close(app);
            MenuBar.Close(app);
        }
    }

    /// <summary>With a course's row selected other rows are live, and its settings, full of fields, are behind the menu.</summary>
    [UiFact]
    public void EveryLetterIsDrawnOnItsOwnRowWithACourseSelected()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        app.SelectCourse(CourseFixtures.Renamed);
        app.BringToFront();
        AltAnd('c');
        AutomationElement keepACopy = TheMenuShows(app, "courseKeepACopy", "Alt+C");
        Assert.True(keepACopy.IsEnabled, "Keep a Copy for Reference… was greyed, so its letter was not looked at");
        EachRowHasItsLetter(app, keepACopy, "Course");
        MenuBar.Close(app);
        MenuBar.Close(app);
    }

    /// <summary>
    /// Every row of the menu <paramref name="one"/> is in that can be used and
    /// has a letter shows that letter once, level with the row and just past
    /// its right-hand end; a greyed row shows none, which is all there is to
    /// check in a menu whose every row is grey (View, with no preview running).
    /// A letter is a one-character text in a popup of its own.
    /// </summary>
    private static void EachRowHasItsLetter(DrivenApp app, AutomationElement one, string menu)
    {
        string wrong = "nothing was read";
        Assert.True(Retry.WhileFalse(() => DrivenApp.Once(menu, () => (wrong = Misplaced()) is "" ? "right" : null) is not null,
                                     Patience, TimeSpan.FromMilliseconds(200)).Result,
                    $"the {menu} menu's letters: {wrong}");

        string Misplaced()
        {
            var letters = app.Desktop.FindAllDescendants(cf => cf.ByControlType(ControlType.Text).And(cf.ByProcessId(app.ProcessId)))
                .Select(text => (Text: text, Name: text.Properties.Name.ValueOrDefault ?? ""))
                .Where(text => text.Name.Length == 1 && text.Text.Parent?.Properties.ClassName.ValueOrDefault == "Popup")
                .Select(text => (text.Name, text.Text.BoundingRectangle)).ToList();
            var problems = new List<string>();
            int looked = 0;
            foreach (var row in one.Parent.FindAllChildren(cf => cf.ByControlType(ControlType.MenuItem)))
            {
                // "Alt, K".
                string key = row.Properties.AccessKey.ValueOrDefault ?? "";
                if (key.Length == 0) continue;
                looked++;
                var drawn = letters.Where(letter => letter.Name == key[^1..]).ToList();
                int expected = row.IsEnabled ? 1 : 0;
                if (drawn.Count != expected)
                {
                    problems.Add($"{row.Name} shows {key[^1..]} {drawn.Count} times, not {expected}");
                    continue;
                }
                if (expected == 0) continue;
                var box = row.BoundingRectangle;
                var letterBox = drawn[0].BoundingRectangle;
                int middle = Middle(letterBox);
                if (middle < box.Top || middle > box.Bottom)
                    problems.Add($"{key[^1..]} is drawn at {middle}, and its row, {row.Name}, is {box.Top} to {box.Bottom}");
                // Not over the row's words, and nearer than a row's height.
                if (letterBox.Left < box.Right || letterBox.Left > box.Right + box.Height)
                    problems.Add($"{key[^1..]} is drawn {letterBox.Left - box.Right} past the end of its row, {row.Name}");
            }
            if (looked == 0) problems.Add("no row with a letter was found");
            return string.Join("; ", problems);
        }

        static int Middle(System.Drawing.Rectangle box) => box.Top + box.Height / 2;
    }

    /// <summary>Ctrl+Alt is AltGr, a character a teacher may be typing.</summary>
    [UiFact]
    public void AltGrOpensNothing()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        app.SelectCourse(CourseFixtures.Renamed);
        app.BringToFront();
        using (Keyboard.Pressing(VirtualKeyShort.CONTROL))
        using (Keyboard.Pressing(VirtualKeyShort.ALT))
            Keyboard.Type('e');
        app.AssertAbsent("editUndo", "the Edit menu, after Ctrl+Alt+E");
        // The same letter with Alt alone does open it.
        AltAnd('e');
        TheMenuShows(app, "editUndo", "Alt+E");
        MenuBar.Close(app);
    }

    /// <summary>
    /// With a dialog up nothing is run and no menu opens, whether the letter is
    /// pressed with Alt or after it; and the letters are back when it closes.
    /// </summary>
    [UiFact]
    public void UnderADialogALetterDoesNothing()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        app.SelectCourse(CourseFixtures.Renamed);
        EndToEnd.PressMenuBarItem(app, "Course", "courseAddSection");
        string title = MenuBar.Dialog(app, "Course > Add Section…").Name;

        AltAnd('f');
        bool opened = OnScreen(app, "fileNewWindow", TimeSpan.FromSeconds(2)) is not null;
        Keyboard.Type(char.ToLowerInvariant(MenuAccessKeys.For("fileNewWindow")[0]));
        Wait.UntilInputIsProcessed();
        Assert.Equal(title, app.OpenDialog()?.Name);
        Assert.False(opened, "Alt+F opened the File menu while a dialog was up");

        TapAlt();
        Keyboard.Type('f');
        Assert.True(OnScreen(app, "fileNewWindow", TimeSpan.FromSeconds(2)) is null, "Alt, then F, opened the File menu while a dialog was up");
        Assert.Equal(title, app.OpenDialog()?.Name);
        MenuBar.CloseDialog(app);

        app.BringToFront();
        AltAnd('f');
        TheMenuShows(app, "fileNewWindow", "Alt+F, once the dialog had closed,");
        // The menu answers a key pressed after New Window's letter, so that letter has had its
        // turn: a window it opened would be here. Asked for by class, since this menu is a
        // top-level element of the process too (#770).
        var windows = AcceleratorUnderDialogUiTests.OwnWindows(app);
        Assert.True(windows.Count == 1, $"Plantoir has {windows.Count} windows, not one: New Window's letter was not kept by the dialog");
        MenuBar.Close(app);
        MenuBar.Close(app);
    }

    /// <summary>Alt held for a click, as on Preview (#514), then let go: the next letter is typed, not taken by the menus.</summary>
    [UiFact]
    public void AltHeldForAClickLeavesTheLettersOff()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        app.SelectCourse(CourseFixtures.NeverAsked);
        app.BringToFront();
        AutomationElement Field() => app.Find("courseNameField", "Course name");
        string before = Field().AsTextBox().Text;
        using (Keyboard.Pressing(VirtualKeyShort.ALT))
        {
            app.ClickMiddleOf(Field());
            Wait.UntilInputIsProcessed();
        }
        Wait.UntilInputIsProcessed();
        Keyboard.Type('f');
        Assert.True(Retry.WhileFalse(() => Field().AsTextBox().Text.Length == before.Length + 1, Patience).Result,
                    $"F was not typed: the field reads \"{Field().AsTextBox().Text}\"");
        Assert.True(OnScreen(app, "fileNewWindow", TimeSpan.FromSeconds(2)) is null, "F opened the File menu after an Alt+click");
    }

    /// <summary>#949 E3c by this route: Copy, then Paste, on the box the keyboard was in, which has it again afterwards.</summary>
    [UiFact]
    public void AnEditItemActsOnTheBoxTheKeyboardWasIn()
    {
        const string typed = "Typed";
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        app.SelectCourse(CourseFixtures.NeverAsked);
        app.BringToFront();
        AutomationElement Field() => app.Find("courseNameField", "Course name");
        bool HasTheKeyboard() => Field().Properties.HasKeyboardFocus.ValueOrDefault;
        app.ClickMiddleOf(Field());
        Assert.True(Retry.WhileFalse(HasTheKeyboard, Patience).Result, "the click never gave Course name the keyboard");
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
        Keyboard.Type(typed);
        Assert.True(Retry.WhileFalse(() => Field().AsTextBox().Text == typed, Patience).Result, $"the field reads \"{Field().AsTextBox().Text}\"");
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
        Wait.UntilInputIsProcessed();

        AltAnd('e');
        AutomationElement copy = TheMenuShows(app, "editCopy", "Alt+E");
        ComesFree(copy, "Copy");
        bool copyHadItsLetter = ItsLetterIsDrawn(app, copy);
        Keyboard.Type('c');
        if (!Retry.WhileFalse(HasTheKeyboard, Patience).Result)
            throw new Xunit.Sdk.XunitException($"Copy did not give the keyboard back to the box: its letter was {(copyHadItsLetter ? "" : "never ")}drawn before C was typed, "
                + $"the Edit menu is {(OnScreen(app, "editCopy", TimeSpan.Zero) is null ? "closed" : "still open")}, the keyboard is in {EndToEnd.WhatHasTheKeyboard(app)}, "
                + $"the box reads \"{Field().AsTextBox().Text}\".{MenuBar.TrailNewestFirst(app, 2)}");
        Keyboard.Type(VirtualKeyShort.END);
        Wait.UntilInputIsProcessed();

        AltAnd('e');
        AutomationElement paste = TheMenuShows(app, "editPaste", "Alt+E");
        ComesFree(paste, "Paste");
        bool pasteHadItsLetter = ItsLetterIsDrawn(app, paste);
        Keyboard.Type('p');
        Assert.True(Retry.WhileFalse(() => Field().AsTextBox().Text == typed + typed, Patience).Result,
                    $"Alt+E, then P (its letter was {(pasteHadItsLetter ? "" : "never ")}drawn), left the field reading \"{Field().AsTextBox().Text}\"");
    }

    /// <summary>Alt+Left and Alt+Right are still View's Back and Forward: a preview, one link followed, and back and on again.</summary>
    [UiFact]
    public void AltAndTheArrowsStillGoBackAndForward()
    {
        const string code = "AKB2O";
        const string page = "Concepts/Lesson-Marker";
        string marker = EndToEnd.Marker("AltArrows");
        using var app = new DrivenApp(courses =>
        {
            string dir = EndToEnd.WriteCourse(courses, code, "Access Keys Course", new[] { "Concepts" },
                frontPage: $"---\ntitle: {code}\n---\n# Front\n\n{marker}\n\n[[{page}|Lesson Marker]]\n");
            EndToEnd.WritePage(Path.Combine(dir, "Concepts", "Lesson-Marker.md"), "title: Lesson Marker\npublish: true", "The lesson.");
        });
        // Where the teacher is, as the app itself hears it. Not Open in Browser's
        // status: that says what the pane last LOADED, and a Quartz page follows
        // its own links, Back and Forward without loading anything.
        bool IsAt(string where) => Retry.WhileFalse(() => PreviewStartPageUiTests.Remembered(app, code) == where, DrivenApp.LongEnough).Result;
        string Where() => PreviewStartPageUiTests.Remembered(app, code) is { } at ? $"\"/{at}\"" : "no page followed yet";
        string Loaded() => app.Find("openInBrowserButton", "Open in Browser").Properties.ItemStatus.ValueOrDefault ?? "";
        app.SelectSection(code, 1);
        app.WillServe(code, 1);
        app.Find("previewButton", "the Preview button").AsButton().Invoke();
        Assert.True(app.WaitAnsweringDialogs(() => EndToEnd.ServedFrontPage(marker) is not null && Loaded().StartsWith("loaded", StringComparison.Ordinal),
                                             TimeSpan.FromMinutes(15)), "the preview never served its front page" + app.AnsweredSoFar);
        var link = Retry.WhileNull(() => app.Window.FindFirstDescendant(cf => cf.ByControlType(ControlType.Hyperlink).And(cf.ByName("Lesson Marker"))),
                                   TimeSpan.FromSeconds(60)).Result;
        Assert.True(link is not null, "the page's link was never offered");
        link!.Patterns.ScrollItem.PatternOrDefault?.ScrollIntoView();
        app.BringToFront();
        app.ClickMiddleOf(link);
        Assert.True(IsAt(page), $"the link left the pane at {Where()}");

        // The keyboard out of the page first: with it there, no key of the app arrives.
        app.Find("previewButton", "the Stop Preview button").Focus();
        Keyboard.TypeSimultaneously(VirtualKeyShort.ALT, VirtualKeyShort.LEFT);
        Assert.True(IsAt(""), $"Alt+Left did not go back to the front page: {Where()}");
        app.Find("previewButton", "the Stop Preview button").Focus();
        Keyboard.TypeSimultaneously(VirtualKeyShort.ALT, VirtualKeyShort.RIGHT);
        Assert.True(IsAt(page), $"Alt+Right did not go forward: {Where()}");
    }
}
