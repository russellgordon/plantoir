using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// #986 through the real window: what no model test can see is WinUI's own
/// focus and text events. A switch is in the file at once; what is typed waits
/// for Enter or for the field to be left; opening a course writes nothing;
/// after Edit > Undo the page goes on writing; closing the window mid-edit
/// loses nothing.
/// </summary>
[Collection("drives the real app")]
public class CourseSettingsAutosaveUiTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
    private const string Code = CourseFixtures.NeverAsked;

    private static string ConfigPath(DrivenApp app) => Path.Combine(app.WorkspacePath, "courses", Code, "course_config.json");

    /// <summary>The file as text, or "" while a write holds it.</summary>
    private static string Bytes(string path)
    {
        try { return File.ReadAllText(path); }
        catch (IOException) { return ""; }
    }

    private static string? Name(string path)
    {
        try { return (string?)JsonNode.Parse(Bytes(path))?["course_name"]; }
        catch (System.Text.Json.JsonException) { return null; }
    }

    private static void Type(DrivenApp app, string text)
    {
        app.ClickMiddleOf(app.Find("courseNameField", "Course name"));
        Assert.True(Retry.WhileFalse(() => app.Find("courseNameField", "Course name").Properties.HasKeyboardFocus.ValueOrDefault, Patience).Result,
                    "the click never gave Course name the keyboard");
        Wait.UntilInputIsProcessed();
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
        Wait.UntilInputIsProcessed();
        Keyboard.Type(text);
        Assert.True(Retry.WhileFalse(() => app.Find("courseNameField", "Course name").AsTextBox().Text == text, Patience).Result,
                    $"the keys never reached the Course name field: it reads \"{app.Find("courseNameField", "Course name").AsTextBox().Text}\", the keyboard in " +
                    (app.Window.Automation.FocusedElement()?.Properties.AutomationId.ValueOrDefault ?? "nothing"));
    }

    /// <summary>A control that writes as it is first drawn would now reach the file: a course and a club, whose pages differ, each opened and left alone.</summary>
    [UiFact]
    public void OpeningACourseOrAClubWritesNothing()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        foreach (string code in new[] { CourseFixtures.NeverAsked, CourseFixtures.Club })
        {
            string path = Path.Combine(app.WorkspacePath, "courses", code, "course_config.json");
            string opened = Bytes(path);
            Assert.NotEqual("", opened);
            app.SelectCourse(code);
            app.Find("courseNameField", "Course name");
            Thread.Sleep(2000);   // TextChanged arrives late in WinUI (plan review L9)
            Assert.Equal(opened, Bytes(path));
        }
    }

    [UiFact]
    public void AChangeIsInTheFileWithNoSavePressedAndGoesOnBeingWrittenAfterAnUndo()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        string path = ConfigPath(app);
        string opened = Bytes(path);
        app.SelectCourse(Code);
        Thread.Sleep(2000);   // TextChanged arrives late in WinUI (plan review L9)
        Assert.Equal(opened, Bytes(path));

        // No Save, no Revert, and nothing said: there is nothing to do.
        foreach (string gone in new[] { "saveButton", "revertButton", "settingsStrip", "previewAgainButton", "settingsNotWritten", "settingsTryAgainButton" })
            Assert.Null(app.FindOrNull(gone, TimeSpan.Zero));

        // A switch: at once.
        app.Find("printBlank_class_number", "the Class # switch").AsToggleButton().Toggle();
        Assert.True(Retry.WhileFalse(() => Bytes(path).Contains("class_number"), Patience).Result, "the switch never reached the file");

        // Undone, and turned on again on the page that stayed open.
        EndToEnd.PressMenuBarItem(app, "Edit", "editUndo");
        Assert.True(Retry.WhileFalse(() => Bytes(path) is { Length: > 0 } now && !now.Contains("class_number"), Patience).Result, "Undo never reached the file");
        // The page is drawn again after the file is put back: pressed only once it shows the switch off.
        Assert.True(Retry.WhileFalse(() => app.FindOrNull("printBlank_class_number", TimeSpan.Zero)?.AsToggleButton().ToggleState
                                               == FlaUI.Core.Definitions.ToggleState.Off, Patience).Result, "the page never showed the Undo");
        app.Find("printBlank_class_number", "the Class # switch").AsToggleButton().Toggle();
        Assert.True(Retry.WhileFalse(() => Bytes(path).Contains("class_number"), Patience).Result, "after an Undo the page stopped writing");

        // Typed: not before Enter, not before the field is left.
        string? before = Name(path);
        Type(app, "Entered");
        Assert.Equal(before, Name(path));
        Keyboard.Type(VirtualKeyShort.RETURN);
        Assert.True(Retry.WhileFalse(() => Name(path) == "Entered", Patience).Result, "Enter did not write the name");
        Type(app, "Left");
        Assert.Equal("Entered", Name(path));
        Keyboard.Type(VirtualKeyShort.TAB);
        Assert.True(Retry.WhileFalse(() => Name(path) == "Left", Patience).Result, "leaving the field did not write the name");

        // Closed mid-edit: written before Plantoir has gone.
        Type(app, "Typed as it closed");
        app.Window.Close();
        Assert.True(Retry.WhileFalse(() => Name(path) == "Typed as it closed", Patience).Result, "closing the window lost what was typed");
    }

    /// <summary>The box's text, whatever is redrawn under it.</summary>
    private static string Shown(DrivenApp app, string field) => app.Find(field, field).AsTextBox().Text;

    private static void TypeIn(DrivenApp app, string field, string text)
    {
        app.BringToFront();
        app.Find(field, field).Focus();   // brings a field further down into view
        Assert.True(Retry.WhileFalse(() => app.Find(field, field).Properties.HasKeyboardFocus.ValueOrDefault, Patience).Result,
                    $"{field} never took the keyboard");
        Wait.UntilInputIsProcessed();
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
        Keyboard.Type(VirtualKeyShort.DELETE);
        if (text.Length > 0) Keyboard.Type(text);
        Assert.True(Retry.WhileFalse(() => Shown(app, field) == text, Patience).Result, $"{field} reads \"{Shown(app, field)}\", not \"{text}\"");
    }

    /// <summary>The placeholder a box shows, or "" while it shows none: it is drawn inside the box, in the raw view alone.</summary>
    internal static string Hint(DrivenApp app, string field)
    {
        var walker = app.Window.Automation.TreeWalkerFactory.GetRawViewWalker();
        var drawn = new List<string>();
        void Read(FlaUI.Core.AutomationElements.AutomationElement parent)
        {
            for (var child = walker.GetFirstChild(parent); child is not null; child = walker.GetNextSibling(child))
            {
                // The ✕ a box with text draws while it has the keyboard is a button, its glyph a text.
                if (child.Properties.ControlType.ValueOrDefault == FlaUI.Core.Definitions.ControlType.Button) continue;
                if (child.Properties.ControlType.ValueOrDefault == FlaUI.Core.Definitions.ControlType.Text) drawn.Add(child.Properties.Name.ValueOrDefault ?? "");
                Read(child);
            }
        }
        Read(app.Find(field, field));
        return string.Join("|", drawn);
    }

    /// <summary>The box is empty and its placeholder is <paramref name="hint"/>.</summary>
    internal static void IsEmptyAndHints(DrivenApp app, string field, string hint, string when)
    {
        Assert.True(Retry.WhileFalse(() => Shown(app, field) == "" && Hint(app, field) == hint, Patience).Result,
                    $"{when}, {field} reads \"{Shown(app, field)}\" with the placeholder \"{Hint(app, field)}\", not an empty box with \"{hint}\"");
    }

    /// <summary>Round 43 rulings 52 and 84: emptied, the course name stays empty in the box and in the file, the box shows its code's title as a placeholder, and one Undo gives the earlier name back.</summary>
    [UiFact]
    public void AnEmptiedCourseNameStaysEmptyWithTheTitleOfItsCodeAsThePlaceholder()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        string path = ConfigPath(app);
        app.SelectCourse(Code);
        Type(app, "Mine");
        Assert.Equal("", Hint(app, "courseNameField"));
        Keyboard.Type(VirtualKeyShort.RETURN);
        Assert.True(Retry.WhileFalse(() => Name(path) == "Mine", Patience).Result, "Enter did not write the name");

        TypeIn(app, "courseNameField", "");
        IsEmptyAndHints(app, "courseNameField", "Functions", "while it is typed in");
        Assert.Equal("Mine", Name(path));
        Keyboard.Type(VirtualKeyShort.RETURN);
        Assert.True(Retry.WhileFalse(() => Name(path) == "", Patience).Result, $"the file says \"{Name(path)}\"");
        IsEmptyAndHints(app, "courseNameField", "Functions", "after Enter");
        Assert.Null(app.OpenDialog());

        // While a field has the keyboard, Edit > Undo is the field's own.
        Keyboard.Type(VirtualKeyShort.TAB);
        Assert.True(Retry.WhileFalse(() => !app.Find("courseNameField", "Course name").Properties.HasKeyboardFocus.ValueOrDefault, Patience).Result, "Tab did not leave the field");
        IsEmptyAndHints(app, "courseNameField", "Functions", "once it is left");
        Assert.Equal("", Name(path));
        EndToEnd.PressMenuBarItem(app, "Edit", "editUndo");
        Assert.True(Retry.WhileFalse(() => Name(path) == "Mine", Patience).Result, "Undo did not give the earlier name back");
        Assert.True(Retry.WhileFalse(() => Shown(app, "courseNameField") == "Mine", Patience).Result, "the field never showed the Undo");
    }

    /// <summary>
    /// Minimises the window, sees that it really left the front, and says how it
    /// stood before and after. Now and then Windows does not take the first
    /// request (#1132), so it is asked once more.
    /// </summary>
    private static string Minimise(DrivenApp app)
    {
        var window = app.Window.Patterns.Window.Pattern;
        string Stands() => $"{window.WindowVisualState.ValueOrDefault}, {(app.IsInFront ? "in front" : "NOT in front")}";
        bool HasLeft() => window.WindowVisualState.ValueOrDefault == FlaUI.Core.Definitions.WindowVisualState.Minimized && !app.IsInFront;
        string seen = $"the window before: {Stands()}";
        for (int request = 1; request <= 2; request++)
        {
            window.SetWindowVisualState(FlaUI.Core.Definitions.WindowVisualState.Minimized);
            bool left = Retry.WhileFalse(HasLeft, Patience).Result;
            seen += $"; after request {request}: {Stands()}";
            if (left) return seen;
        }
        Assert.Fail($"could not minimise the window: {seen}");
        return seen;
    }

    /// <summary>For a failure only: what tells a refused write, a window never in front and an event that never came apart.</summary>
    private static string WhatWasSeen(DrivenApp app, string minimised)
    {
        string EndOf(params string[] file) => string.Join(" / ", Bytes(Path.Combine([app.StateDirectory, .. file])).Split('\n').TakeLast(8));
        return $"{minimised}; now {app.Window.Patterns.Window.Pattern.WindowVisualState.ValueOrDefault}; a dialog is open: {app.OpenDialog() is not null}; "
               + $"the trail ends {EndOf("Logs", "activity.txt")}; startup.log ends {EndOf("startup.log")}";
    }

    /// <summary>A code in no lookup is its own placeholder; the box stays empty when Plantoir leaves the front, and Preview and Deploy are as they were.</summary>
    [UiFact]
    public void AnEmptiedNameStaysEmptyWhenPlantoirLeavesTheFrontAndGreysNothing()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        string path = Path.Combine(app.WorkspacePath, "courses", CourseFixtures.Club, "course_config.json");
        app.SelectSection(CourseFixtures.Club, 1);
        bool previews = app.Find("previewButton", "the Preview button").IsEnabled, deploys = app.Find("deployButton", "Deploy").IsEnabled;

        app.SelectCourse(CourseFixtures.Club);
        TypeIn(app, "courseNameField", "");
        Assert.Equal("Coding Club", Name(path));
        string minimised = Minimise(app);
        if (!Retry.WhileFalse(() => Name(path) == "", Patience).Result)
            Assert.Fail($"leaving the front left \"{Name(path)}\" in the file; {WhatWasSeen(app, minimised)}");
        app.Window.Patterns.Window.Pattern.SetWindowVisualState(FlaUI.Core.Definitions.WindowVisualState.Normal);
        IsEmptyAndHints(app, "courseNameField", CourseFixtures.Club, "back in front");

        app.SelectSection(CourseFixtures.Club, 1);
        Assert.Equal(previews, app.Find("previewButton", "the Preview button").IsEnabled);
        Assert.Equal(deploys, app.Find("deployButton", "Deploy").IsEnabled);
    }

    /// <summary>#986 d: a domain that cannot be an address is anything while it is typed, and goes back when the field is left, the file untouched.</summary>
    [UiFact]
    public void ADomainThatCannotBeAnAddressGoesBackWhenTheFieldIsLeft()
    {
        const string field = "customDomainField-section1-netlify";
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        string path = ConfigPath(app);
        app.SelectCourse(Code);
        app.Find("sectionAdvanced", "Advanced").Patterns.ExpandCollapse.Pattern.Expand();
        string opened = Bytes(path);

        TypeIn(app, field, "nowhere");
        Keyboard.Type(VirtualKeyShort.TAB);
        Assert.True(Retry.WhileFalse(() => Shown(app, field) == "", Patience).Result, "the first domain typed did not go away");
        Assert.Equal(opened, Bytes(path));

        TypeIn(app, field, "HTTPS://cs.school.ca/");
        Keyboard.Type(VirtualKeyShort.RETURN);   // the field keeps the keyboard, and shows what was kept
        Assert.True(Retry.WhileFalse(() => Bytes(path).Contains("\"cs.school.ca\""), Patience).Result, "the good domain was not written");
        Assert.True(Retry.WhileFalse(() => Shown(app, field) == "cs.school.ca", Patience).Result, $"after Return the box still reads \"{Shown(app, field)}\"");
        string good = Bytes(path);

        TypeIn(app, field, "cs school.ca");
        Keyboard.Type(VirtualKeyShort.RETURN);
        Assert.True(Retry.WhileFalse(() => Shown(app, field) == "cs.school.ca", Patience).Result, "the last good domain did not come back");
        Assert.Equal(good, Bytes(path));
        Assert.Null(app.OpenDialog());
    }

    /// <summary>#986 d: the edit also ends when Plantoir leaves the front, when the page goes and when the window closes, and a value that cannot be kept reaches the file at none of them.</summary>
    [UiFact]
    public void ADomainThatCannotBeAnAddressIsNeverWrittenHoweverTheEditEnds()
    {
        const string field = "customDomainField-section1-netlify";
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        string path = ConfigPath(app);
        app.SelectCourse(Code);
        app.Find("sectionAdvanced", "Advanced").Patterns.ExpandCollapse.Pattern.Expand();
        TypeIn(app, field, "cs.school.ca");
        Keyboard.Type(VirtualKeyShort.RETURN);
        Assert.True(Retry.WhileFalse(() => Bytes(path).Contains("\"cs.school.ca\""), Patience).Result, "the good domain was not written");
        string good = Bytes(path);

        // Plantoir leaves the front.
        TypeIn(app, field, "nowhere");
        Minimise(app);
        app.Window.Patterns.Window.Pattern.SetWindowVisualState(FlaUI.Core.Definitions.WindowVisualState.Normal);
        app.BringToFront();
        Assert.Equal("nowhere", Shown(app, field));   // nothing typed is taken away (#986 c)
        Assert.Equal(good, Bytes(path));
        DateTime writtenLast = File.GetLastWriteTimeUtc(path);
        Assert.True(Retry.WhileFalse(() => app.Find(field, field).Properties.HasKeyboardFocus.ValueOrDefault, Patience).Result, "the field lost the keyboard");
        Keyboard.Type(VirtualKeyShort.RETURN);
        Assert.True(Retry.WhileFalse(() => Shown(app, field) == "cs.school.ca", Patience).Result, "Enter did not put the good domain back");
        Assert.Equal(writtenLast, File.GetLastWriteTimeUtc(path));

        // The page goes.
        TypeIn(app, field, "nowhere");
        app.SelectCourse(CourseFixtures.Club);
        Assert.True(Retry.WhileFalse(() => Shown(app, "courseNameField") == "Coding Club", Patience).Result, "the club's page never came");
        app.SelectCourse(Code);
        Assert.True(Retry.WhileFalse(() => Shown(app, "courseNameField") != "Coding Club", Patience).Result, "the course's page never came back");
        app.Find("sectionAdvanced", "Advanced").Patterns.ExpandCollapse.Pattern.Expand();
        Assert.Equal("cs.school.ca", Shown(app, field));
        Assert.Equal(good, Bytes(path));

        // The window closes.
        TypeIn(app, field, "nowhere");
        app.Window.Close();
        Assert.True(Retry.WhileFalse(() => app.HasExited, TimeSpan.FromSeconds(60)).Result, "Plantoir never closed");
        Assert.Equal(good, Bytes(path));
    }

    /// <summary>#986 c: another app in front finishes the name, and the field goes on; the courses read again keep what is half typed, and Enter writes it.</summary>
    [UiFact]
    public void SwitchingAppWritesTheNameAndReloadCoursesKeepsWhatIsHalfTyped()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        string path = ConfigPath(app);
        app.SelectCourse(Code);
        Type(app, "Half");
        string minimised = Minimise(app);
        if (!Retry.WhileFalse(() => Name(path) == "Half", Patience).Result)
            Assert.Fail($"switching app did not write the name: the file says \"{Name(path)}\"; {WhatWasSeen(app, minimised)}");
        app.Window.Patterns.Window.Pattern.SetWindowVisualState(FlaUI.Core.Definitions.WindowVisualState.Normal);
        app.BringToFront();
        Assert.True(Retry.WhileFalse(() => app.Find("courseNameField", "Course name").Properties.HasKeyboardFocus.ValueOrDefault, Patience).Result, "the field lost the keyboard");

        Type(app, "Half more");
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.SHIFT, VirtualKeyShort.KEY_R);   // File > Reload Courses, the field keeping the keyboard
        Wait.UntilInputIsProcessed();
        Thread.Sleep(2000);   // nothing on screen says the courses were read again
        Assert.Equal("Half more", Shown(app, "courseNameField"));
        Assert.Equal("Half", Name(path));
        app.Find("courseNameField", "Course name").Focus();
        Keyboard.Type(VirtualKeyShort.RETURN);
        Assert.True(Retry.WhileFalse(() => Name(path) == "Half more", Patience).Result, "after the courses were read again Enter wrote nothing");

        // The course's page made anew shows it too.
        app.SelectCourse(CourseFixtures.Club);
        Assert.True(Retry.WhileFalse(() => Shown(app, "courseNameField") == "Coding Club", Patience).Result, "the club's page never came");
        app.SelectCourse(Code);
        Assert.True(Retry.WhileFalse(() => Shown(app, "courseNameField") == "Half more", Patience).Result, "the course read again does not have what was typed");
    }

    /// <summary>#986 c: a write that fails as the window closes does not keep Plantoir open.</summary>
    [UiFact]
    public void AWriteThatFailsAsTheWindowClosesLetsPlantoirGo()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        string path = ConfigPath(app);
        string opened = Bytes(path);
        app.SelectCourse(Code);
        Type(app, "Cannot be kept");
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))   // read by others, never replaced
        {
            app.Window.Close();
            Assert.True(Retry.WhileFalse(() => app.HasExited, TimeSpan.FromSeconds(60)).Result, "Plantoir never closed");
        }
        Assert.Equal(opened, Bytes(path));
    }

    /// <summary>A write that really fails, twice: the alert, then the row with Try Again, which writes the change once the file can be written.</summary>
    [UiFact]
    public void AChangeThatCouldNotBeWrittenKeepsTryAgainUntilItIs()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        string path = ConfigPath(app);
        app.SelectCourse(Code);
        var toggle = app.Find("printBlank_class_number", "the Class # switch").AsToggleButton();
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))   // read by others, never replaced
        {
            toggle.Toggle();
            var alert = Retry.WhileNull(() => app.OpenDialog(), TimeSpan.FromSeconds(60)).Result;
            Assert.True(alert is not null, "the failed write was not said");
            Assert.Contains(CourseSettingsWording.CouldNotBeSavedMessage, string.Join(" ", DrivenApp.TextsUnder(alert!)));
            MenuBar.CloseDialog(app);
            Assert.NotNull(app.Find("settingsNotWritten", "the row for a change not written"));
        }
        Assert.DoesNotContain("class_number", Bytes(path));
        app.Find("settingsTryAgainButton", "Try Again").AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => Bytes(path).Contains("class_number"), Patience).Result, "Try Again wrote nothing");
        Assert.True(Retry.WhileFalse(() => app.FindOrNull("settingsTryAgainButton", TimeSpan.Zero) is null, Patience).Result, "the row stayed once the change was written");
    }
}
