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
    private static readonly TimeSpan Patience = DrivenApp.LongEnough;
    /// <summary>How long a request to minimise may go unanswered before it is made again.</summary>
    private static readonly TimeSpan AskAgainAfter = TimeSpan.FromSeconds(10);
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
        // The step is offered a moment after its file is written: pressed once it is, as in the other tests here.
        Assert.True(Retry.WhileFalse(() => OffersAnUndo(app), Patience).Result, "the switch left no step to undo");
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
            bool left = Retry.WhileFalse(HasLeft, AskAgainAfter).Result;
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
        // To a folder on this PC: a website's deploy greys for a sign-in that is not saved, which
        // Plantoir finds out a moment after it opens, and that is not what is asked here.
        using var app = new DrivenApp(courses =>
        {
            CourseFixtures.WriteBothAndAClub(courses);
            string published = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(courses)!)!, "published");
            Directory.CreateDirectory(published);
            string settings = Path.Combine(courses, CourseFixtures.Club, "course_config.json");
            JsonObject config = JsonNode.Parse(File.ReadAllText(settings))!.AsObject();
            EndToEnd.PublishesTo(published)(config);
            File.WriteAllText(settings, config.ToJsonString());
        });
        string path = Path.Combine(app.WorkspacePath, "courses", CourseFixtures.Club, "course_config.json");
        app.SelectSection(CourseFixtures.Club, 1);
        bool IsLive(string button) => app.Find(button, button).IsEnabled;
        string Help(string button) => app.Find(button, button).Properties.HelpText.ValueOrDefault ?? "";
        Assert.True(Retry.WhileFalse(() => IsLive("deployButton"), Patience).Result, $"Deploy was not live to begin with: \"{Help("deployButton")}\"");
        bool previews = IsLive("previewButton");

        app.SelectCourse(CourseFixtures.Club);
        TypeIn(app, "courseNameField", "");
        Assert.Equal("Coding Club", Name(path));
        string minimised = Minimise(app);
        if (!Retry.WhileFalse(() => Name(path) == "", Patience).Result)
            Assert.Fail($"leaving the front left \"{Name(path)}\" in the file; {WhatWasSeen(app, minimised)}");
        app.Window.Patterns.Window.Pattern.SetWindowVisualState(FlaUI.Core.Definitions.WindowVisualState.Normal);
        IsEmptyAndHints(app, "courseNameField", CourseFixtures.Club, "back in front");

        app.SelectSection(CourseFixtures.Club, 1);
        Assert.True(Retry.WhileFalse(() => IsLive("previewButton") == previews, Patience).Result, $"Preview is not as it was: \"{Help("previewButton")}\"");
        Assert.True(Retry.WhileFalse(() => IsLive("deployButton"), Patience).Result, $"Deploy greyed: \"{Help("deployButton")}\"");
    }

    /// <summary>The sentence under a refused domain's box, which is there exactly while the box is marked (#1154).</summary>
    private static void IsMarked(DrivenApp app, string field, bool marked, string when)
    {
        Assert.True(Retry.WhileFalse(() => (app.FindOrNull(field + "-problem", TimeSpan.Zero)?.Name ?? "") == (marked ? CourseSettingsWording.CustomDomainNotPossible : ""), Patience).Result,
                    $"{when}, the sentence under {field} is \"{app.FindOrNull(field + "-problem", TimeSpan.Zero)?.Name}\"");
        Assert.Equal(marked ? CourseSettingsWording.CustomDomainNotPossible : "", app.Find(field, field).Properties.HelpText.ValueOrDefault ?? "");
    }

    /// <summary>#986 d, #1154: a domain that cannot be an address is anything while it is typed; when the field is left it stays there, marked, the file untouched.</summary>
    [UiFact]
    public void ADomainThatCannotBeAnAddressStaysMarkedWhenTheFieldIsLeft()
    {
        const string field = "customDomainField-section1-netlify";
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        string path = ConfigPath(app);
        app.SelectCourse(Code);
        app.Find("sectionAdvanced", "Advanced").Patterns.ExpandCollapse.Pattern.Expand();
        string opened = Bytes(path);

        TypeIn(app, field, "nowhere");
        Keyboard.Type(VirtualKeyShort.TAB);
        IsMarked(app, field, true, "once it is left");
        Assert.Equal("nowhere", Shown(app, field));
        Assert.Equal(opened, Bytes(path));

        TypeIn(app, field, "HTTPS://cs.school.ca/");
        Keyboard.Type(VirtualKeyShort.RETURN);   // the field keeps the keyboard, and shows what was kept
        Assert.True(Retry.WhileFalse(() => Bytes(path).Contains("\"cs.school.ca\""), Patience).Result, "the good domain was not written");
        Assert.True(Retry.WhileFalse(() => Shown(app, field) == "cs.school.ca", Patience).Result, $"after Return the box still reads \"{Shown(app, field)}\"");
        IsMarked(app, field, false, "with a good one");
        string good = Bytes(path);

        // A space marks at once; the setting goes back, the box does not.
        TypeIn(app, field, "cs school.ca");
        IsMarked(app, field, true, "with a space typed");
        Keyboard.Type(VirtualKeyShort.RETURN);
        Assert.Equal("cs school.ca", Shown(app, field));
        Assert.Equal(good, Bytes(path));
        Assert.Null(app.OpenDialog());
    }

    /// <summary>The course with <paramref name="domain"/> in its file as section 1's custom domain.</summary>
    private static void WriteWithDomain(string coursesDir, string domain)
    {
        CourseFixtures.WriteBothAndAClub(coursesDir);
        string path = Path.Combine(coursesDir, Code, "course_config.json");
        var config = JsonNode.Parse(File.ReadAllText(path))!;
        config["custom_domains"] = new JsonObject { ["sections"] = new JsonObject { ["section1"] = new JsonObject { ["netlify"] = domain } } };
        File.WriteAllText(path, config.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>Ruling 209.4: a domain a released version stored that cannot be an address is marked before anything is typed, stays so when it is gone through, and nothing is written.</summary>
    [UiFact]
    public void AStoredDomainThatCannotBeAnAddressIsMarkedFromTheStart()
    {
        const string field = "customDomainField-section1-netlify";
        using var app = new DrivenApp(coursesDir => WriteWithDomain(coursesDir, "ics3u"));
        string path = ConfigPath(app), opened = Bytes(path);
        app.SelectCourse(Code);
        // Advanced is not opened here: it opened by itself.
        Assert.Equal("ics3u", Shown(app, field));
        IsMarked(app, field, true, "as the page opens");

        app.Find(field, field).Focus();
        Assert.True(Retry.WhileFalse(() => app.Find(field, field).Properties.HasKeyboardFocus.ValueOrDefault, Patience).Result, "the field never took the keyboard");
        Keyboard.Type(VirtualKeyShort.TAB);
        Assert.True(Retry.WhileFalse(() => !app.Find(field, field).Properties.HasKeyboardFocus.ValueOrDefault, Patience).Result, "Tab did not leave the field");
        IsMarked(app, field, true, "left as it was found");
        Assert.Equal("ics3u", Shown(app, field));
        Assert.Equal(opened, Bytes(path));

        TypeIn(app, field, "cs.school.ca");
        IsMarked(app, field, false, "with a good one");
    }

    /// <summary>Ruling 209.4: the custom domain banner's button opens Course Settings on the section it is about, its Advanced open and its marked box in view, once; from the sidebar the page starts at its top.</summary>
    [UiFact]
    public void TheCustomDomainBannerOpensItsOwnSectionWithTheMark()
    {
        const string field = "customDomainField-section2-netlify";
        using var app = new DrivenApp(coursesDir =>
        {
            WriteWithDomain(coursesDir, "cs.school.ca");
            string path = Path.Combine(coursesDir, Code, "course_config.json");
            var config = JsonNode.Parse(File.ReadAllText(path))!;
            config["section_numbers"] = new JsonArray(1, 2);
            config["custom_domains"]!["sections"]!["section2"] = new JsonObject { ["netlify"] = "ics3u" };
            File.WriteAllText(path, config.ToJsonString());
            string sites = Path.Combine(coursesDir, Code, ".netlify_sites");
            Directory.CreateDirectory(sites);
            File.WriteAllText(Path.Combine(sites, "section2.json"), "{}");
        });
        app.SelectSection(Code, 2);
        app.Find("customAddressOpenCourseSettings", "Open Course Settings").AsButton().Invoke();
        Assert.Equal("ics3u", Shown(app, field));
        IsMarked(app, field, true, "as the banner opens it");
        Assert.True(Retry.WhileFalse(() => IsInTheFormsView(app, field), Patience).Result, "the marked box is out of view");

        // The teacher scrolls away, and the page stays there.
        app.Find("courseSettingsForm", "the form").Patterns.Scroll.Pattern.SetScrollPercent(-1, 0);
        Assert.True(Retry.WhileFalse(() => !IsInTheFormsView(app, field), Patience).Result, "the premise: the form is longer than its view");
        Assert.False(Retry.WhileFalse(() => IsInTheFormsView(app, field), TimeSpan.FromSeconds(2)).Result, "the box was brought into view again");
    }

    /// <summary>Ruling 209.4: opened from the sidebar, Course Settings starts at its top, though the first section's domain is marked further down.</summary>
    [UiFact]
    public void FromTheSidebarThePageStartsAtItsTopThoughADomainIsMarked()
    {
        const string field = "customDomainField-section1-netlify";
        using var app = new DrivenApp(coursesDir => WriteWithDomain(coursesDir, "ics3u"));
        app.SelectCourse(Code);
        IsMarked(app, field, true, "as the page opens");
        Assert.False(Retry.WhileFalse(() => IsInTheFormsView(app, field), TimeSpan.FromSeconds(2)).Result, "the page was scrolled");
    }

    /// <summary>Whether all of a field is inside the form's own view, where the teacher sees it: being found is not enough.</summary>
    private static bool IsInTheFormsView(DrivenApp app, string field)
    {
        var box = app.Find(field, field);
        return !box.IsOffscreen && !box.BoundingRectangle.IsEmpty
               && app.Find("courseSettingsForm", "the form").BoundingRectangle.Contains(box.BoundingRectangle);
    }

    /// <summary>Ruling 209.24D: closing Advanced drops a domain left half typed, with nothing said and nothing written; opened again, the box shows the setting.</summary>
    [UiFact]
    public void ClosingAdvancedDropsADomainLeftHalfTyped()
    {
        const string field = "customDomainField-section1-netlify";
        using var app = new DrivenApp(coursesDir => WriteWithDomain(coursesDir, "cs.school.ca"));
        string path = ConfigPath(app), opened = Bytes(path);
        app.SelectCourse(Code);
        var advanced = app.Find("sectionAdvanced", "Advanced").Patterns.ExpandCollapse.Pattern;
        foreach (bool pressesReturn in new[] { false, true })
        {
            advanced.Expand();
            TypeIn(app, field, "nowhere");
            if (pressesReturn)
            {
                Keyboard.Type(VirtualKeyShort.RETURN);
                IsMarked(app, field, true, "after Enter");
            }
            advanced.Collapse();
            Assert.True(Retry.WhileFalse(() => advanced.ExpandCollapseState.ValueOrDefault == FlaUI.Core.Definitions.ExpandCollapseState.Collapsed, Patience).Result, "Advanced never closed");
            Assert.Null(app.OpenDialog());
            advanced.Expand();
            Assert.True(Retry.WhileFalse(() => Shown(app, field) == "cs.school.ca", Patience).Result, $"opened again, the box reads \"{Shown(app, field)}\"");
            IsMarked(app, field, false, "opened again");
            Assert.Equal(opened, Bytes(path));
            advanced.Collapse();
        }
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
        IsMarked(app, field, false, "back in front");
        Assert.Equal(good, Bytes(path));
        DateTime writtenLast = File.GetLastWriteTimeUtc(path);
        Assert.True(Retry.WhileFalse(() => app.Find(field, field).Properties.HasKeyboardFocus.ValueOrDefault, Patience).Result, "the field lost the keyboard");
        Keyboard.Type(VirtualKeyShort.RETURN);
        IsMarked(app, field, true, "after Enter");
        Assert.Equal("nowhere", Shown(app, field));
        Assert.Equal(writtenLast, File.GetLastWriteTimeUtc(path));

        // The page goes.
        TypeIn(app, field, "nowhere");
        app.SelectCourse(CourseFixtures.Club);
        Assert.True(Retry.WhileFalse(() => Shown(app, "courseNameField") == "Coding Club", Patience).Result, "the club's page never came");
        app.SelectCourse(Code);
        Assert.True(Retry.WhileFalse(() => Shown(app, "courseNameField") != "Coding Club", Patience).Result, "the course's page never came back");
        app.Find("sectionAdvanced", "Advanced").Patterns.ExpandCollapse.Pattern.Expand();
        // The file first: it never holds the bad address, whatever the box is still to show.
        string inTheFile = Bytes(path), firstShown = Shown(app, field);
        Assert.False(inTheFile.Contains("nowhere"), $"the page back, {field} shows \"{firstShown}\" and the file holds: {inTheFile}");
        Assert.True(Retry.WhileFalse(() => Shown(app, field) == "cs.school.ca", Patience).Result,
                    $"the page back, {field} first showed \"{firstShown}\", still shows \"{Shown(app, field)}\", and the file holds: {Bytes(path)}");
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

    // ---- #1131: Undo and Redo inside a box ------------------------------------------

    private const string Domain = "customDomainField-section1-netlify";

    /// <summary>Each typed setting's box, what its fixture holds, and where the file keeps it.</summary>
    private static readonly (string Box, string Stored, string[] InTheFile)[] TypedBoxes =
    {
        ("courseNameField", "Functions", ["course_name"]),
        ("printSchoolNameField", "Riverside", ["print_school_name"]),
        (Domain, "cs.school.ca", ["custom_domains", "sections", "section1", "netlify"]),
        ("footerEditor", "Our footer", ["footer_html"]),
    };

    private static readonly (string Box, string Stored, string[] InTheFile) CourseName = TypedBoxes[0], Footer = TypedBoxes[3];

    /// <summary>Not among <see cref="TypedBoxes"/>: it keeps the first emoji it holds, so what is typed takes the place of what was there.</summary>
    private static readonly (string Box, string Stored, string[] InTheFile) HeaderEmoji =
        ("emojiField-section1", "📚", ["emojis", "sections", "section1"]);

    /// <summary>
    /// The boxes written only as they are left. The footer is also written after
    /// a pause, so how many steps a quick edit there makes depends on the machine:
    /// its own tests wait for each write instead.
    /// </summary>
    private static readonly (string Box, string Stored, string[] InTheFile)[] WrittenOnlyWhenLeft = TypedBoxes[..3];

    private static void WriteWithEveryBoxFilled(string coursesDir)
    {
        CourseFixtures.WriteBothAndAClub(coursesDir);
        string path = Path.Combine(coursesDir, Code, "course_config.json");
        var config = JsonNode.Parse(File.ReadAllText(path))!;
        foreach (var (_, stored, inTheFile) in TypedBoxes.Append(HeaderEmoji))
        {
            JsonNode at = config;
            foreach (string key in inTheFile[..^1]) at = at[key] ??= new JsonObject();
            at[inTheFile[^1]] = stored;
        }
        File.WriteAllText(path, config.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
    }

    private static string? Written(string path, string[] inTheFile)
    {
        try
        {
            JsonNode? at = JsonNode.Parse(Bytes(path));
            foreach (string key in inTheFile) at = at?[key];
            return (string?)at;
        }
        catch (System.Text.Json.JsonException) { return null; }
    }

    private static void ShowTheCourse(DrivenApp app)
    {
        app.SelectCourse(Code);
        app.Find("sectionAdvanced", "Advanced").Patterns.ExpandCollapse.Pattern.Expand();
        app.Find(Domain, "the section's web address");
    }

    internal static void Reads(DrivenApp app, string field, string text, string when)
    {
        if (Retry.WhileFalse(() => Shown(app, field) == text, Patience).Result) return;
        // Where the keys went, and what Plantoir was doing: a key lost and a box drawn again look alike without them.
        Assert.Fail($"{when}, {field} reads \"{Shown(app, field)}\", not \"{text}\"; the keyboard is in "
                    + $"\"{DrivenApp.Once("the keyboard", () => app.Window.Automation.FocusedElement())?.Properties.AutomationId.ValueOrDefault}\"; {LogEnd(app)}");
    }

    /// <summary>The last lines of this run's own startup log.</summary>
    private static string LogEnd(DrivenApp app)
    {
        try { return "its log ends: " + string.Join(" | ", File.ReadAllLines(Path.Combine(app.StateDirectory, "startup.log")).TakeLast(12)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return "its log could not be read: " + error.Message; }
    }

    internal static void Control(VirtualKeyShort key)
    {
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, key);
        Wait.UntilInputIsProcessed();
    }

    /// <summary>
    /// Types <paramref name="first"/> and then <paramref name="second"/> at the
    /// end of the box, as two steps of the box's own Undo. The caret moved away
    /// and back ends the first step, so nothing waits on a clock; the callers
    /// see that one Ctrl+Z takes the second away alone.
    /// </summary>
    internal static void TypeInTwoSteps(DrivenApp app, string field, string first, string second)
    {
        string typed = TypeAtTheEnd(app, field, first);
        Keyboard.Type(VirtualKeyShort.LEFT);
        Keyboard.Type(VirtualKeyShort.RIGHT);
        Keyboard.Type(second);
        Reads(app, field, typed + second, "with both parts typed");
    }

    /// <summary>Types at the end of what the box holds, and gives back what it then reads.</summary>
    private static string TypeAtTheEnd(DrivenApp app, string field, string text)
    {
        app.BringToFront();
        // New Course's boxes are greyed until its page has heard of the code (#1176),
        // a moment after the code box reads it back, and a greyed box takes no keyboard.
        Assert.True(Retry.WhileFalse(() => app.Find(field, field).IsEnabled, Patience).Result, $"{field} is still greyed");
        app.Find(field, field).Focus();
        Assert.True(Retry.WhileFalse(() => app.Find(field, field).Properties.HasKeyboardFocus.ValueOrDefault, Patience).Result,
                    $"{field} never took the keyboard: {PlanningTabUiTests.WhereTheKeyboardIs(app)}");
        Wait.UntilInputIsProcessed();
        string typed = Shown(app, field) + text;
        Keyboard.Type(VirtualKeyShort.END);
        Keyboard.Type(text);
        Reads(app, field, typed, $"with \"{text}\" typed");
        return typed;
    }

    /// <summary>The keyboard goes to a switch: from there Edit > Undo is the working folder's, not a box's.</summary>
    private static void Leave(DrivenApp app, string field)
    {
        app.Find("printBlank_class_number", "the Class # switch").Focus();
        Assert.True(Retry.WhileFalse(() => !app.Find(field, field).Properties.HasKeyboardFocus.ValueOrDefault, Patience).Result, $"{field} kept the keyboard");
    }

    private static bool OffersAnUndo(DrivenApp app)
    {
        app.BringToFront();
        bool lit = MenuBar.Open(app, "Edit", "editUndo")["editUndo"].IsEnabled;
        MenuBar.Close();
        return lit;
    }

    /// <summary>The box left, it and the file both hold <paramref name="text"/>, and one Edit > Undo is all there is to take back.</summary>
    private static void IsKeptAsOneStep(DrivenApp app, string path, (string Box, string Stored, string[] InTheFile) typed, string text)
    {
        Leave(app, typed.Box);
        Assert.True(Retry.WhileFalse(() => Written(path, typed.InTheFile) == text, Patience).Result,
                    $"{typed.Box} was left reading \"{Shown(app, typed.Box)}\" and the file says \"{Written(path, typed.InTheFile)}\", not \"{text}\"");
        Reads(app, typed.Box, text, "once it is left");
        Assert.True(Retry.WhileFalse(() => OffersAnUndo(app), Patience).Result, $"no step was made for {typed.Box}");
        EndToEnd.PressMenuBarItem(app, "Edit", "editUndo");
        Assert.True(Retry.WhileFalse(() => Written(path, typed.InTheFile) == typed.Stored, Patience).Result,
                    $"one Edit > Undo left \"{Written(path, typed.InTheFile)}\" in the file for {typed.Box}, so more than one step was made");
        Reads(app, typed.Box, typed.Stored, "after Edit > Undo");
        Assert.True(Retry.WhileFalse(() => !OffersAnUndo(app), Patience).Result, $"a second step was left after {typed.Box}");
    }

    /// <summary>#1131: what the box shows after its own Undo is what is kept, as one step.</summary>
    [UiFact]
    public void WhatABoxShowsAfterItsOwnUndoIsWhatIsKept()
    {
        using var app = new DrivenApp(WriteWithEveryBoxFilled);
        string path = ConfigPath(app);
        ShowTheCourse(app);
        foreach (var typed in WrittenOnlyWhenLeft)
        {
            TypeInTwoSteps(app, typed.Box, "a", "b");
            Control(VirtualKeyShort.KEY_Z);
            Reads(app, typed.Box, typed.Stored + "a", "after Ctrl+Z");
            IsKeptAsOneStep(app, path, typed, typed.Stored + "a");
        }
    }

    /// <summary>#1131: the same after its own Undo and then Redo.</summary>
    [UiFact]
    public void WhatABoxShowsAfterItsOwnRedoIsWhatIsKept()
    {
        using var app = new DrivenApp(WriteWithEveryBoxFilled);
        string path = ConfigPath(app);
        ShowTheCourse(app);
        foreach (var typed in WrittenOnlyWhenLeft)
        {
            TypeInTwoSteps(app, typed.Box, "a", "b");
            Control(VirtualKeyShort.KEY_Z);
            Reads(app, typed.Box, typed.Stored + "a", "after Ctrl+Z");
            Control(VirtualKeyShort.KEY_Y);
            Reads(app, typed.Box, typed.Stored + "ab", "after Ctrl+Y");
            IsKeptAsOneStep(app, path, typed, typed.Stored + "ab");
        }
    }

    /// <summary>#1131: undone in the box all the way back, nothing is written and there is no step.</summary>
    [UiFact]
    public void ABoxUndoneBackToWhatWasStoredWritesNothingAndMakesNoStep()
    {
        using var app = new DrivenApp(WriteWithEveryBoxFilled);
        string path = ConfigPath(app);
        string opened = Bytes(path);
        ShowTheCourse(app);
        foreach (var typed in WrittenOnlyWhenLeft)
        {
            TypeInTwoSteps(app, typed.Box, "a", "b");
            Control(VirtualKeyShort.KEY_Z);
            Reads(app, typed.Box, typed.Stored + "a", "after Ctrl+Z");
            Control(VirtualKeyShort.KEY_Z);
            Reads(app, typed.Box, typed.Stored, "after the second Ctrl+Z");
            Leave(app, typed.Box);
            Assert.False(OffersAnUndo(app), $"a step was made for {typed.Box}");
            Reads(app, typed.Box, typed.Stored, "once it is left");
            Assert.Equal(opened, Bytes(path));
        }
        // Every write has ended once Plantoir has gone.
        app.Window.Close();
        Assert.True(Retry.WhileFalse(() => app.HasExited, TimeSpan.FromSeconds(60)).Result, "Plantoir never closed");
        Assert.Equal(opened, Bytes(path));
    }

    /// <summary>#1131: quitting (the last window closed) with the keyboard still in the box keeps what the box showed.</summary>
    [UiFact]
    public void QuittingAfterAnUndoInABoxKeepsWhatItShowed()
    {
        foreach (var typed in TypedBoxes)
        {
            using var app = new DrivenApp(WriteWithEveryBoxFilled);
            string path = ConfigPath(app);
            ShowTheCourse(app);
            TypeInTwoSteps(app, typed.Box, "a", "b");
            Control(VirtualKeyShort.KEY_Z);
            Reads(app, typed.Box, typed.Stored + "a", "after Ctrl+Z");
            app.Window.Close();
            Assert.True(Retry.WhileFalse(() => app.HasExited, TimeSpan.FromSeconds(60)).Result, "Plantoir never closed");
            Assert.True(typed.Stored + "a" == Written(path, typed.InTheFile), $"{typed.Box} read \"{typed.Stored}a\" at the quit and the file says \"{Written(path, typed.InTheFile)}\"");
        }
    }

    /// <summary>
    /// #1131: the same when only this window closes, Plantoir going on in
    /// another. A test for each box: four launches and four second windows in
    /// one test ran past the five minutes a run allows a test to say nothing.
    /// </summary>
    private static void ClosingOneWindowKeeps((string Box, string Stored, string[] InTheFile) typed)
    {
        using var app = new DrivenApp(WriteWithEveryBoxFilled);
        string path = ConfigPath(app);
        app.BringToFront();
        Control(VirtualKeyShort.KEY_N);   // File > New Window
        IntPtr first = app.Window.Properties.NativeWindowHandle.Value;
        Assert.True(Retry.WhileFalse(() => app.Desktop.FindAllChildren(cf => cf.ByProcessId(app.ProcessId))
                        .Any(top => top.Properties.NativeWindowHandle.ValueOrDefault != first
                                    && top.FindFirstDescendant(cf => cf.ByAutomationId("sidebar-" + Code)) is not null),
                    DrivenApp.LongEnough, ignoreException: true).Result, "File > New Window opened no second window");
        app.BringToFront();
        ShowTheCourse(app);
        TypeInTwoSteps(app, typed.Box, "a", "b");
        Control(VirtualKeyShort.KEY_Z);
        Reads(app, typed.Box, typed.Stored + "a", "after Ctrl+Z");
        app.Window.Close();
        bool written = Retry.WhileFalse(() => Written(path, typed.InTheFile) == typed.Stored + "a", Patience).Result;
        // Told apart: Plantoir ended with the window, or it went on and the change was not written.
        Assert.False(app.HasExited, $"closing one of two windows quit Plantoir; {LogEnd(app)}");
        Assert.True(written,
                    $"{typed.Box} read \"{typed.Stored}a\" as the window closed and the file says \"{Written(path, typed.InTheFile)}\"; {LogEnd(app)}");
        Assert.False(app.HasExited, "closing one of two windows quit Plantoir");
    }

    [UiFact]
    public void ClosingOneWindowAfterAnUndoInCourseNameKeepsWhatItShowed() => ClosingOneWindowKeeps(CourseName);

    [UiFact]
    public void ClosingOneWindowAfterAnUndoInTheSchoolsNameKeepsWhatItShowed() => ClosingOneWindowKeeps(TypedBoxes[1]);

    [UiFact]
    public void ClosingOneWindowAfterAnUndoInAWebAddressKeepsWhatItShowed() => ClosingOneWindowKeeps(TypedBoxes[2]);

    [UiFact]
    public void ClosingOneWindowAfterAnUndoInTheFooterKeepsWhatItShowed() => ClosingOneWindowKeeps(Footer);

    private static void IsWritten(string path, (string Box, string Stored, string[] InTheFile) typed, string text, string when) =>
        Assert.True(Retry.WhileFalse(() => Written(path, typed.InTheFile) == text, Patience).Result,
                    $"{when}, the file says \"{Written(path, typed.InTheFile)}\" for {typed.Box}, not \"{text}\"");

    /// <summary>Edit > Undo, once for each text the file held before, the newest first; then there is no more.</summary>
    private static void TakesBack(DrivenApp app, string path, (string Box, string Stored, string[] InTheFile) typed, params string[] earlier)
    {
        foreach (string text in earlier)
        {
            Assert.True(Retry.WhileFalse(() => OffersAnUndo(app), Patience).Result, $"no step was left to give \"{text}\" back in {typed.Box}");
            EndToEnd.PressMenuBarItem(app, "Edit", "editUndo");
            IsWritten(path, typed, text, "after Edit > Undo");
            Reads(app, typed.Box, text, "after Edit > Undo");
        }
        Assert.True(Retry.WhileFalse(() => !OffersAnUndo(app), Patience).Result, $"one more step was left after {typed.Box}");
    }

    /// <summary>#1131: the footer, each text waited for in the file: its own Undo and Redo go on after a write, and each is written too.</summary>
    [UiFact]
    public void TheFootersOwnUndoAndRedoAreWrittenAfterThePause()
    {
        using var app = new DrivenApp(WriteWithEveryBoxFilled);
        string path = ConfigPath(app);
        ShowTheCourse(app);
        string stored = Footer.Stored;
        TypeAtTheEnd(app, Footer.Box, "a");
        IsWritten(path, Footer, stored + "a", "after the first pause");
        Keyboard.Type(VirtualKeyShort.LEFT);
        Keyboard.Type(VirtualKeyShort.RIGHT);
        Keyboard.Type("b");
        Reads(app, Footer.Box, stored + "ab", "with both parts typed");
        IsWritten(path, Footer, stored + "ab", "after the second pause");
        Control(VirtualKeyShort.KEY_Z);
        Reads(app, Footer.Box, stored + "a", "after Ctrl+Z");
        IsWritten(path, Footer, stored + "a", "after Ctrl+Z and the pause");
        Control(VirtualKeyShort.KEY_Y);
        Reads(app, Footer.Box, stored + "ab", "after Ctrl+Y");
        IsWritten(path, Footer, stored + "ab", "after Ctrl+Y and the pause");
        Leave(app, Footer.Box);
        TakesBack(app, path, Footer, stored + "a", stored + "ab", stored + "a", stored);
    }

    /// <summary>#1131: the footer undone in the box back to the stored text, after what was typed had been written.</summary>
    [UiFact]
    public void TheFooterUndoneBackToWhatWasStoredIsWrittenBack()
    {
        using var app = new DrivenApp(WriteWithEveryBoxFilled);
        string path = ConfigPath(app);
        ShowTheCourse(app);
        TypeAtTheEnd(app, Footer.Box, "a");
        IsWritten(path, Footer, Footer.Stored + "a", "after the pause");
        Control(VirtualKeyShort.KEY_Z);
        Reads(app, Footer.Box, Footer.Stored, "after Ctrl+Z");
        IsWritten(path, Footer, Footer.Stored, "after Ctrl+Z and the pause");
        Leave(app, Footer.Box);
        TakesBack(app, path, Footer, Footer.Stored + "a", Footer.Stored);
    }

    private static void ClickInto(DrivenApp app, string field)
    {
        app.Find(field, field).Focus();   // brings it into view
        Assert.True(Retry.WhileFalse(() => !app.Find(field, field).IsOffscreen, Patience).Result, $"{field} never came into view");
        app.ClickMiddleOf(app.Find(field, field));
        Assert.True(Retry.WhileFalse(() => app.Find(field, field).Properties.HasKeyboardFocus.ValueOrDefault, Patience).Result, $"{field} never took the keyboard");
    }

    /// <summary>
    /// #1131: Ctrl+Z in a box nothing was typed in takes back nothing typed in
    /// the box left before it (each box has its own Undo here; on the mac they
    /// share one). One letter is one write, by the pause or by the leaving.
    /// </summary>
    private static void AnUndoInAnotherBoxChangesNothing((string Box, string Stored, string[] InTheFile) typed, (string Box, string Stored, string[] InTheFile) other)
    {
        using var app = new DrivenApp(WriteWithEveryBoxFilled);
        string path = ConfigPath(app);
        ShowTheCourse(app);
        TypeAtTheEnd(app, typed.Box, "a");
        ClickInto(app, other.Box);
        IsWritten(path, typed, typed.Stored + "a", "once it is left");
        Control(VirtualKeyShort.KEY_Z);
        Leave(app, other.Box);

        // The menu opened: a step of the folder's taken back by that Ctrl+Z would have gone from it.
        bool offered = Retry.WhileFalse(() => OffersAnUndo(app), Patience).Result;
        string held = $"{typed.Box} shows \"{Shown(app, typed.Box)}\", the file \"{Written(path, typed.InTheFile)}\"; "
                      + $"{other.Box} shows \"{Shown(app, other.Box)}\", the file \"{Written(path, other.InTheFile)}\"; Edit > Undo is {(offered ? "lit" : "grey")}";
        Assert.Equal($"{typed.Box} shows \"{typed.Stored}a\", the file \"{typed.Stored}a\"; "
                     + $"{other.Box} shows \"{other.Stored}\", the file \"{other.Stored}\"; Edit > Undo is lit", held);
        TakesBack(app, path, typed, typed.Stored);
        Assert.Equal(other.Stored, Shown(app, other.Box));
        Assert.Equal(other.Stored, Written(path, other.InTheFile));
    }

    [UiFact]
    public void AnUndoInCourseNameTakesBackNothingTypedInTheFooter() => AnUndoInAnotherBoxChangesNothing(Footer, CourseName);

    [UiFact]
    public void AnUndoInTheFooterTakesBackNothingTypedInCourseName() => AnUndoInAnotherBoxChangesNothing(CourseName, Footer);

    /// <summary>
    /// #1131: a box that was left has given its typing to the working folder's
    /// Undo, as one step. Back in it, Ctrl+Z takes nothing of that typing back
    /// (as on the mac).
    /// </summary>
    private static void ABoxLeftHasNoTypingToTakeBack((string Box, string Stored, string[] InTheFile) typed, string? inItsPlace = null)
    {
        string text = inItsPlace ?? typed.Stored + "ab";
        using var app = new DrivenApp(WriteWithEveryBoxFilled);
        string path = ConfigPath(app);
        ShowTheCourse(app);
        if (inItsPlace is null) TypeAtTheEnd(app, typed.Box, "ab");
        else
        {
            // Typed over what was chosen: one step of the box's own Undo.
            ClickInto(app, typed.Box);
            Control(VirtualKeyShort.KEY_A);
            Keyboard.Type(inItsPlace);
            Reads(app, typed.Box, inItsPlace, $"with \"{inItsPlace}\" typed");
        }
        Leave(app, typed.Box);
        IsWritten(path, typed, text, "once it is left");
        string written = Bytes(path);
        ClickInto(app, typed.Box);
        Control(VirtualKeyShort.KEY_Z);
        string shown = Shown(app, typed.Box);
        Leave(app, typed.Box);
        bool offered = Retry.WhileFalse(() => OffersAnUndo(app), Patience).Result;   // the menu opened: any write begun has been given its time
        Assert.Equal($"after Ctrl+Z {typed.Box} shows \"{text}\", left again \"{text}\", the file holds \"{text}\"; Edit > Undo is lit",
                     $"after Ctrl+Z {typed.Box} shows \"{shown}\", left again \"{Shown(app, typed.Box)}\", the file holds \"{Written(path, typed.InTheFile)}\"; Edit > Undo is {(offered ? "lit" : "grey")}");
        Assert.Equal(written, Bytes(path));
        TakesBack(app, path, typed, typed.Stored);
    }

    [UiFact]
    public void CourseNameOnceLeftHasNoTypingToTakeBack() => ABoxLeftHasNoTypingToTakeBack(CourseName);

    [UiFact]
    public void TheFooterOnceLeftHasNoTypingToTakeBack() => ABoxLeftHasNoTypingToTakeBack(Footer);

    [UiFact]
    public void AWebAddressOnceLeftHasNoTypingToTakeBack() => ABoxLeftHasNoTypingToTakeBack(TypedBoxes[2]);

    [UiFact]
    public void AnEmojiBoxOnceLeftHasNoTypingToTakeBack() => ABoxLeftHasNoTypingToTakeBack(HeaderEmoji, inItsPlace: "Q");

    /// <summary>#1131: the Edit menu opened over the box, and Plantoir left and come back to, are not the box left: its own Undo goes on.</summary>
    [UiFact]
    public void ABoxKeepsItsOwnUndoThroughTheEditMenuAndAnotherApp()
    {
        using var app = new DrivenApp(WriteWithEveryBoxFilled);
        ShowTheCourse(app);
        TypeInTwoSteps(app, CourseName.Box, "a", "b");
        Minimise(app);
        app.Window.Patterns.Window.Pattern.SetWindowVisualState(FlaUI.Core.Definitions.WindowVisualState.Normal);
        app.BringToFront();
        Assert.True(Retry.WhileFalse(() => app.Find(CourseName.Box, CourseName.Box).Properties.HasKeyboardFocus.ValueOrDefault, Patience).Result, "the box lost the keyboard");
        // Pressed once it is lit: a history wrongly cleared leaves it grey.
        var undo = Retry.WhileNull(() =>
        {
            var item = MenuBar.Open(app, "Edit", "editUndo")["editUndo"];
            if (item.IsEnabled) return item;
            MenuBar.Close();
            return null;
        }, Patience).Result;
        Assert.True(undo is not null, "back in front, with the keyboard in the box, Edit > Undo stayed grey");
        DrivenApp.PressMenuItem(undo!);
        Reads(app, CourseName.Box, CourseName.Stored + "a", "back in front, after Edit > Undo with the keyboard in the box");
        ClickInto(app, CourseName.Box);
        Control(VirtualKeyShort.KEY_Z);
        Reads(app, CourseName.Box, CourseName.Stored, "after the menu, then Ctrl+Z");
    }
}
