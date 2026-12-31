using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;

namespace Plantoir.UiTests;

/// <summary>
/// #986 through the real window: one set of section controls for the section
/// "Settings for" names, and a preview of every section, each a real button
/// that chooses its section. What no model test can see is WinUI's order of
/// events when the section changes under a field being typed in.
/// </summary>
[Collection("drives the real app")]
public class SectionSettingsUiTests
{
    private static readonly TimeSpan Patience = DrivenApp.LongEnough;
    private const string Code = CourseFixtures.NeverAsked;

    private static string ConfigPath(DrivenApp app) => Path.Combine(app.WorkspacePath, "courses", Code, "course_config.json");

    private static void SixSections(string coursesDir) => Sections(coursesDir, 6);
    private static void EightSections(string coursesDir) => Sections(coursesDir, 8);

    private static void Sections(string coursesDir, int count)
    {
        CourseFixtures.WriteBoth(coursesDir);
        string dir = Path.Combine(coursesDir, Code);
        string path = Path.Combine(dir, "course_config.json");
        var config = JsonNode.Parse(File.ReadAllText(path))!;
        config["num_sections"] = count;
        config["section_numbers"] = new JsonArray(Enumerable.Range(1, count).Select(n => (JsonNode)n).ToArray());
        config["color_schemes"] = new JsonObject { ["section2"] = "coastal-breeze" };
        for (int section = 2; section <= count; section++)
        {
            Directory.CreateDirectory(Path.Combine(dir, $"section{section}", "All Classes"));
            File.WriteAllText(Path.Combine(dir, $"section{section}", "index.md"), $"# {Code}\n");
        }
        File.WriteAllText(path, config.ToJsonString());
    }

    /// <summary>The file as text, or "" while a write holds it.</summary>
    private static string Bytes(DrivenApp app)
    {
        try { return File.ReadAllText(ConfigPath(app)); }
        catch (IOException) { return ""; }
    }

    private static string? Kept(DrivenApp app, params string[] keys)
    {
        try
        {
            JsonNode? node = JsonNode.Parse(Bytes(app));
            foreach (string key in keys) node = node?[key];
            return node?.ToString();
        }
        catch (System.Text.Json.JsonException) { return null; }
    }

    private static void Eventually(Func<bool> holds, string otherwise) =>
        Assert.True(Retry.WhileFalse(holds, Patience, ignoreException: true).Result, otherwise);

    /// <summary>The ids on the form that begin with <paramref name="start"/>, in the order drawn.</summary>
    private static string[] Ids(DrivenApp app, string start) =>
        app.Find("courseSettingsForm", "the Course Settings form").FindAllDescendants()
           .Select(e => e.Properties.AutomationId.ValueOrDefault ?? "").Where(id => id.StartsWith(start, StringComparison.Ordinal)).ToArray();

    private static AutomationElement Preview(DrivenApp app, int section) =>
        app.Find($"sectionPreview-section{section}", $"the preview of Section {section}");

    private static bool IsSelected(DrivenApp app, int section) =>
        Preview(app, section).Patterns.SelectionItem.Pattern.IsSelected.Value;

    private static string Named(DrivenApp app) =>
        app.Find("settingsForSection", "Settings for").AsComboBox().SelectedItem?.Text ?? "";

    /// <summary>The section's own controls are the only ones there, and the combo box and the previews name it.</summary>
    private static void OnlySectionShown(DrivenApp app, int section, int of)
    {
        Eventually(() => Ids(app, "gradeInTitleToggle-").SequenceEqual(new[] { $"gradeInTitleToggle-section{section}" }),
                   $"the controls shown are {string.Join(", ", Ids(app, "gradeInTitleToggle-"))}, not Section {section}'s alone");
        Eventually(() => Named(app) == $"Section {section}", $"Settings for says {Named(app)}, not Section {section}");
        for (int other = 1; other <= of; other++)
            Assert.True(IsSelected(app, other) == (other == section), $"Section {other}'s preview says the wrong thing about being the chosen one");
    }

    private static void Choose(DrivenApp app, int section) =>
        app.Find("settingsForSection", "Settings for").AsComboBox().Select($"Section {section}");

    private static void Click(DrivenApp app, string id)
    {
        var element = app.Find(id, id);
        if (element.Patterns.ScrollItem.IsSupported) element.Patterns.ScrollItem.Pattern.ScrollIntoView();
        // The page slides there: on screen first, then where it stops.
        DrivenApp.Until(() => !app.Find(id, id).IsOffscreen, $"{id} was never scrolled into view");
        DrivenApp.AtRest(() => app.Find(id, id).BoundingRectangle.Bottom, id);
        app.ClickOnceShown(id, id);
    }

    private static void Type(DrivenApp app, string id, string text)
    {
        app.Find(id, id).Focus();
        Eventually(() => app.Find(id, id).Properties.HasKeyboardFocus.ValueOrDefault, $"{id} never had the keyboard");
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
        Wait.UntilInputIsProcessed();
        Keyboard.Type(text);
        Eventually(() => app.Find(id, id).AsTextBox().Text == text, $"the keys never reached {id}");
    }

    [UiFact]
    public void OneSectionHasOneSetOfControlsTheDropDownAndItsPreview()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        app.SelectCourse(Code);
        OnlySectionShown(app, 1, of: 1);
        Assert.Equal(new[] { "sectionPreview-section1" }, Ids(app, "sectionPreview-"));
    }

    [UiFact]
    public void ChoosingASectionShowsItsControlsAndWritesNothing()
    {
        using var app = new DrivenApp(SixSections);
        app.SelectCourse(Code);
        OnlySectionShown(app, 1, of: 6);
        Assert.Equal(Enumerable.Range(1, 6).Select(n => $"sectionPreview-section{n}"), Ids(app, "sectionPreview-"));
        Assert.All(Enumerable.Range(1, 6), n => Assert.Equal(($"Section {n}", ControlType.Button), (Preview(app, n).Name, Preview(app, n).ControlType)));

        // One change, so that Undo has one step: a section chosen after it must not become another.
        string opened = Bytes(app);
        app.Find("printBlank_class_number", "the Class # switch").AsToggleButton().Toggle();
        Eventually(() => Bytes(app).Contains("class_number"), "the switch never reached the file");
        string changed = Bytes(app);

        Choose(app, 2);
        OnlySectionShown(app, 2, of: 6);
        Click(app, "sectionPreview-section1");
        OnlySectionShown(app, 1, of: 6);
        Choose(app, 6);
        OnlySectionShown(app, 6, of: 6);
        // The chosen one was brought into view in the row.
        var row = app.Find("sectionPreviews", "the row of previews").BoundingRectangle;
        Eventually(() => row.Contains(Preview(app, 6).BoundingRectangle), "Section 6's preview was not brought into view");
        Assert.Equal(changed, Bytes(app));

        EndToEnd.PressMenuBarItem(app, "Edit", "editUndo");
        Eventually(() => Bytes(app) is { Length: > 0 } now && !now.Contains("class_number"), "choosing a section became the step Undo takes back");
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(opened), JsonNode.Parse(Bytes(app))), "something else had been written");
        OnlySectionShown(app, 6, of: 6);   // the page read again keeps the choice
    }

    [UiFact]
    public void WhatIsBeingTypedLandsInItsOwnSectionWhenTheSectionChanges()
    {
        using var app = new DrivenApp(SixSections);
        app.SelectCourse(Code);
        OnlySectionShown(app, 1, of: 6);
        Choose(app, 3);
        OnlySectionShown(app, 3, of: 6);
        var advanced = app.Find("sectionAdvanced", "Advanced");
        advanced.Patterns.ExpandCollapse.Pattern.Expand();

        // By the drop-down.
        Type(app, "customDomainField-section3-netlify", "three.example.ca");
        Choose(app, 4);
        OnlySectionShown(app, 4, of: 6);
        Eventually(() => Bytes(app).Contains("three.example.ca"), "the domain being typed was lost");
        Assert.Contains("section3", Kept(app, "custom_domains"));
        Assert.DoesNotContain("section4", Kept(app, "custom_domains"));
        // Advanced stays open, and Section 4 has its own empty field.
        Assert.Equal("", app.Find("customDomainField-section4-netlify", "Section 4's domain").AsTextBox().Text);

        // By a click on a preview.
        Type(app, "customDomainField-section4-netlify", "four.example.ca");
        Click(app, "sectionPreview-section3");
        OnlySectionShown(app, 3, of: 6);
        Eventually(() => Bytes(app).Contains("four.example.ca"), "the domain being typed was lost to the click");
        Assert.Equal("three.example.ca", app.Find("customDomainField-section3-netlify", "Section 3's domain").AsTextBox().Text);

        // The emoji box settles for its own section too, and the preview shows it.
        Type(app, "emojiField-section3", "Q");
        Click(app, "sectionPreview-section4");
        OnlySectionShown(app, 4, of: 6);
        Eventually(() => Kept(app, "emojis", "sections", "section3") == "Q", "the emoji being typed was lost");
        Assert.Null(Kept(app, "emojis", "sections", "section4"));
        Eventually(() => RawTexts(app, 3).Contains($"Q {Code} S3"), $"Section 3's preview reads {string.Join(" | ", RawTexts(app, 3))}");
        Assert.DoesNotContain($"Q {Code} S4", RawTexts(app, 4));
    }

    /// <summary>What is typed is one step, for the section it was typed in, whichever way another section is chosen.</summary>
    [UiFact]
    public void ADomainTypedAsAnotherSectionIsChosenIsOneStepForItsOwnSection()
    {
        using var app = new DrivenApp(SixSections);
        app.SelectCourse(Code);
        OnlySectionShown(app, 1, of: 6);
        Choose(app, 3);
        OnlySectionShown(app, 3, of: 6);
        app.Find("sectionAdvanced", "Advanced").Patterns.ExpandCollapse.Pattern.Expand();
        string opened = Bytes(app);

        Type(app, "customDomainField-section3-netlify", "three.example.ca");
        Assert.Equal(opened, Bytes(app));   // typing alone writes nothing
        Choose(app, 4);
        OnlySectionShown(app, 4, of: 6);
        Eventually(() => Bytes(app).Contains("three.example.ca"), "the domain was not written as the drop-down chose another section");
        string first = Bytes(app);

        Type(app, "customDomainField-section4-netlify", "four.example.ca");
        Click(app, "sectionPreview-section3");
        OnlySectionShown(app, 3, of: 6);
        Eventually(() => Bytes(app).Contains("four.example.ca"), "the domain was not written as the click chose another section");
        Assert.Equal("three.example.ca", Kept(app, "custom_domains", "sections", "section3", "netlify"));
        Assert.Equal("four.example.ca", Kept(app, "custom_domains", "sections", "section4", "netlify"));

        // Two edits, two steps: the first Undo takes back Section 4's alone.
        EndToEnd.PressMenuBarItem(app, "Edit", "editUndo");
        Eventually(() => Bytes(app) == first, "one Undo did not take back Section 4's domain and nothing else");
        EndToEnd.PressMenuBarItem(app, "Edit", "editUndo");
        Eventually(() => Bytes(app) == opened, "one Undo did not take back Section 3's domain and nothing else");
    }

    private static double Down(DrivenApp app) =>
        app.Find("courseSettingsForm", "the Course Settings form").Patterns.Scroll.Pattern.VerticalScrollPercent.Value;

    private static double Across(DrivenApp app) =>
        app.Find("sectionPreviews", "the row of previews").Patterns.Scroll.Pattern.HorizontalScrollPercent.Value;

    private static double InView(DrivenApp app) =>
        app.Find("courseSettingsForm", "the Course Settings form").Patterns.Scroll.Pattern.VerticalViewSize.Value;

    private static bool IsWhollyInTheForm(DrivenApp app)
    {
        var form = app.Find("courseSettingsForm", "the Course Settings form").BoundingRectangle;
        var preview = Preview(app, 1).BoundingRectangle;
        return !preview.IsEmpty && preview.Top >= form.Top && preview.Bottom <= form.Bottom;
    }

    /// <summary>For a failure only.</summary>
    private static string WhereThePreviewIs(DrivenApp app) =>
        $"it is at {Preview(app, 1).BoundingRectangle}, the form at {app.Find("courseSettingsForm", "the Course Settings form").BoundingRectangle}, the page {Down(app):0.0}% down";

    /// <summary>How far down the page is once it has stopped moving.</summary>
    private static double AtRest(DrivenApp app)
    {
        double last = double.NaN;
        Eventually(() =>
        {
            double now = Down(app);
            bool still = now == last;
            last = now;
            return still;
        }, "the page never stopped moving");
        return last;
    }

    /// <summary>The pointer arrives over the previews as a teacher rolls down the page: the page goes on, and the row stays.</summary>
    [UiFact]
    public void TheWheelOverThePreviewsScrollsThePageAndNotTheRow()
    {
        using var app = new DrivenApp(EightSections);
        app.SelectCourse(Code);
        OnlySectionShown(app, 1, of: 8);
        // A turn moves a page by a part of what is in view, so at two heights.
        foreach (var size in new[] { WindowVisualState.Maximized, WindowVisualState.Normal })
        {
            app.Window.Patterns.Window.Pattern.SetWindowVisualState(size);
            Eventually(() => app.Window.Patterns.Window.Pattern.WindowVisualState.Value == size, $"the window never became {size}");
            Preview(app, 1).Patterns.ScrollItem.Pattern.ScrollIntoView();
            // All of it: one that is still on its way would be measured, and pointed at, where it is not.
            Eventually(() => IsWhollyInTheForm(app), $"{size}: Section 1's preview was never scrolled into view: {WhereThePreviewIs(app)}");
            app.BringToFront();
            double top = AtRest(app), across = Across(app);

            // One turn beside the row, at the page's own edge: how far a turn takes the page.
            var form = app.Find("courseSettingsForm", "the Course Settings form").BoundingRectangle;
            Mouse.MoveTo(new System.Drawing.Point(form.Left + 4, DrivenApp.MiddleOf(Preview(app, 1), app.Window.BoundingRectangle).Y));
            Mouse.Scroll(1);
            Eventually(() => Down(app) < top, "a turn beside the row did not move the page");
            double down = AtRest(app), aTurn = top - down;

            Assert.False(Preview(app, 1).IsOffscreen, $"{size}: a turn of {aTurn} took Section 1's preview out of sight: {WhereThePreviewIs(app)}");
            Mouse.MoveTo(DrivenApp.MiddleOf(Preview(app, 1), app.Window.BoundingRectangle));
            Mouse.Scroll(-1);
            Eventually(() => Down(app) > down, $"the page stayed at {down} and the row went from {across} to {Across(app)}");
            double further = AtRest(app);
            Assert.Equal(across, Across(app));
            Assert.True(Math.Abs(further - down - aTurn) < 0.15, $"{size}, {InView(app)}% in view: a turn over the previews moves the page {further - down}, and beside them {aTurn}");
        }

        Mouse.MoveTo(DrivenApp.MiddleOf(Preview(app, 1), app.Window.BoundingRectangle));
        // The row's own way: a sideways wheel.
        Mouse.HorizontalScroll(3);
        Eventually(() => Across(app) > 0, "a sideways wheel no longer moves the row");
    }

    [UiFact]
    public void TheKeyboardReachesEveryPreview()
    {
        using var app = new DrivenApp(SixSections);
        app.SelectCourse(Code);
        OnlySectionShown(app, 1, of: 6);
        app.BringToFront();
        app.Find("settingsForSection", "Settings for").Focus();
        // The arrow keys choose in the combo box, which keeps the keyboard and its place on the page.
        Eventually(() => app.Find("settingsForSection", "Settings for").Properties.HasKeyboardFocus.ValueOrDefault, "Settings for never had the keyboard");
        int top = app.Find("settingsForSection", "Settings for").BoundingRectangle.Top;
        Keyboard.Type(VirtualKeyShort.DOWN);
        OnlySectionShown(app, 2, of: 6);
        Assert.True(app.Find("settingsForSection", "Settings for").Properties.HasKeyboardFocus.ValueOrDefault, "choosing a section took the keyboard away from Settings for");
        Assert.Equal(top, app.Find("settingsForSection", "Settings for").BoundingRectangle.Top);
        for (int section = 1; section <= 6; section++)
        {
            Keyboard.Type(VirtualKeyShort.TAB);
            int here = section;
            Eventually(() => Preview(app, here).Properties.HasKeyboardFocus.ValueOrDefault, $"Tab never reached Section {here}'s preview");
            Eventually(() => app.Find("sectionPreviews", "the row").BoundingRectangle.Contains(Preview(app, here).BoundingRectangle),
                       $"Section {here}'s preview has the keyboard and is not in view");
        }
        top = Preview(app, 6).BoundingRectangle.Top;
        Keyboard.Type(VirtualKeyShort.SPACE);
        OnlySectionShown(app, 6, of: 6);
        Assert.Equal(top, Preview(app, 6).BoundingRectangle.Top);
        Assert.True(Preview(app, 6).Properties.HasKeyboardFocus.ValueOrDefault, "choosing a section took the keyboard away from its preview");
    }

    /// <summary>
    /// #920: a section stored under Grove Colours' older id shows Grove Colours
    /// once, chosen; one stored under an id in no entry shows none chosen; and
    /// looking at either writes nothing.
    /// </summary>
    [UiFact]
    public void ASectionsOwnColourSchemeIsShownAndLookingWritesNothing()
    {
        var file = JsonNode.Parse(File.ReadAllText(Path.Combine(
            Path.GetDirectoryName(DrivenApp.ExecutablePath)!, "Toolchain", "support", "colour_schemes.json")))!;
        var schemes = (file as JsonArray ?? file["schemes"]!.AsArray())!;
        string older = schemes.Single(scheme => scheme!["sameAs"]?.ToString() == "grove-colours")!["id"]!.ToString();
        using var app = new DrivenApp(courses =>
        {
            Sections(courses, 2);
            string path = Path.Combine(courses, Code, "course_config.json");
            var config = JsonNode.Parse(File.ReadAllText(path))!;
            config["color_schemes"] = new JsonObject { ["section1"] = older, ["section2"] = "a-scheme-that-is-not-in-the-file" };
            File.WriteAllText(path, config.ToJsonString());
        });
        app.SelectCourse(Code);
        OnlySectionShown(app, 1, of: 2);
        string opened = Bytes(app);

        ComboBox Picker(int section) => app.Find($"colourSchemePicker-section{section}", "Colour scheme").AsComboBox();
        Eventually(() => Picker(1).SelectedItem?.Text == "Grove Colours", "Grove Colours is not shown as chosen");
        Assert.Single(Picker(1).Items, item => item.Name == "Grove Colours");
        Picker(1).Collapse();

        Choose(app, 2);
        OnlySectionShown(app, 2, of: 2);
        Assert.Null(Picker(2).SelectedItem);
        Assert.Equal(opened, Bytes(app));
    }

    /// <summary>The words drawn inside a preview: Narrator says only its name, so they are in the raw view alone.</summary>
    private static List<string> RawTexts(DrivenApp app, int section)
    {
        var walker = app.Window.Automation.TreeWalkerFactory.GetRawViewWalker();
        var texts = new List<string>();
        void Read(AutomationElement parent)
        {
            for (var child = walker.GetFirstChild(parent); child is not null; child = walker.GetNextSibling(child))
            {
                if (child.ControlType == ControlType.Text) texts.Add(child.Name);
                Read(child);
            }
        }
        Read(Preview(app, section));
        return texts;
    }
}
