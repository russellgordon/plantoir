using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Plantoir.Tests;

/// <summary>
/// #1029 (the mac's #994, <c>StatusColourTests.swift</c>): red blocks, orange
/// warns. One red and one orange, both readable in light and dark, the system's
/// own in a contrast theme, and every place asks <c>StatusColour</c> for them.
/// </summary>
public sealed class StatusColourTests
{
    /// <summary>For text (Microsoft, Accessible text requirements; the HIG's Accessibility page says the same).</summary>
    private const double Minimum = 4.5;

    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>
    /// The grounds the mac's test measures on, then Windows' own: the window, a
    /// card and a dialog, and the band an InfoBar draws for a warning and for an error.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string[]> Grounds = new Dictionary<string, string[]>
    {
        ["Light"] = ["FFFFFF", "ECECEC", "E0E0E0", "F3F3F3", "FFF4CE", "FDE7E9"],
        ["Dark"] = ["1E1E1E", "2D2D2D", "3C3C3C", "202020", "2B2B2B", "433519", "442726"],
    };

    private static string App => Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir");

    private static string Source(string file) => File.ReadAllText(Path.Combine(App, "Views", file)).Replace("\r\n", "\n");

    /// <summary>A brush's colour, as App.xaml writes it for one theme.</summary>
    private static string Value(string theme, string key)
    {
        XElement dictionary = XDocument.Load(Path.Combine(App, "App.xaml")).Descendants()
            .Single(element => element.Name.LocalName == "ResourceDictionary" && (string?)element.Attribute(Xaml + "Key") == theme);
        XElement brush = dictionary.Elements().Single(element => (string?)element.Attribute(Xaml + "Key") == key);
        return ((string)brush.Attribute("Color")!).TrimStart('#');
    }

    [Theory]
    [InlineData("Light", "StatusWarningBrush")]
    [InlineData("Light", "StatusBlockingBrush")]
    [InlineData("Dark", "StatusWarningBrush")]
    [InlineData("Dark", "StatusBlockingBrush")]
    public void EachColourIsReadableOnEveryGround(string theme, string key)
    {
        foreach (string ground in Grounds[theme])
        {
            double ratio = Contrast(Value(theme, key), ground);
            Assert.True(ratio >= Minimum, $"{theme} {key} on #{ground} is {ratio:0.00}");
        }
    }

    /// <summary>The system's own orange fails the same check, so it is not passed by every colour.</summary>
    [Fact]
    public void TheSystemsCautionColourFailsTheSameCheckInLight() => Assert.True(Contrast("9D5D00", "E0E0E0") < Minimum);

    /// <summary>The mac's own values, read from its asset catalogue.</summary>
    [Theory]
    [InlineData("StatusWarning")]
    [InlineData("StatusBlocking")]
    public void TheColoursAreTheMacs(string name)
    {
        string path = Path.Combine(ContractLoader.RepositoryRoot, "mac-app", "QuartzTeachers", "StatusColours.xcassets", name + ".colorset", "Contents.json");
        var values = new Dictionary<string, string>();
        foreach (var entry in System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!["colors"]!.AsArray())
        {
            var appearances = entry!["appearances"]?.AsArray().Select(appearance => appearance!["value"]!.ToString()).ToList() ?? [];
            if (appearances.Contains("high")) continue;
            var parts = entry["color"]!["components"]!;
            values[appearances.Contains("dark") ? "Dark" : "Light"] =
                string.Concat(new[] { "red", "green", "blue" }.Select(channel => parts[channel]!.ToString().Replace("0x", ""))).ToUpperInvariant();
        }
        Assert.Equal(values["Light"], Value("Light", name + "Brush"));
        Assert.Equal(values["Dark"], Value("Dark", name + "Brush"));
    }

    /// <summary>"Do not hard-code colors in HighContrast" (Microsoft, Contrast themes): there both are the system's text colour.</summary>
    [Fact]
    public void AContrastThemeUsesTheSystemsColour()
    {
        foreach (string key in new[] { "StatusWarningBrush", "StatusBlockingBrush" })
            Assert.Equal("{ThemeResource SystemColorWindowTextColor}", Value("HighContrast", key));
    }

    /// <summary>An InfoBar's sign, and the red circle drawn in its colours, are the same two. Our dictionary is after WinUI's, so it is the one found.</summary>
    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void AnInfoBarsSignIsInTheSameTwo(string theme)
    {
        Assert.Equal(Value(theme, "StatusWarningBrush"), Value(theme, "InfoBarWarningSeverityIconBackground"));
        Assert.Equal(Value(theme, "StatusBlockingBrush"), Value(theme, "InfoBarErrorSeverityIconBackground"));
        string app = File.ReadAllText(Path.Combine(App, "App.xaml"));
        Assert.True(app.IndexOf("<XamlControlsResources", StringComparison.Ordinal) < app.IndexOf("StatusWarningBrush", StringComparison.Ordinal));
    }

    /// <summary>
    /// No view has a colour of its own: neither the system's caution or critical
    /// one, nor one by name or by number. What the site's own colours need (the
    /// scheme picker, the edge of its samples, and Course Settings' picture of the
    /// blue box a class page shows, #1070, which says nothing about a status) is named.
    /// </summary>
    [Fact]
    public void EveryPlaceAsksTheHelper()
    {
        var own = new Regex(@"SystemFillColor(Caution|Critical)Brush|SystemErrorTextColor|\bColors\.(?!Transparent\b)\w+|FromArgb\(|Foreground=""(#|Orange|Red|DarkOrange|DarkRed)");
        var found = new List<string>();
        int files = 0;
        foreach ((string name, string line) in Lines(() => files++))
            if (own.IsMatch(line)) found.Add(name + ": " + line.Trim());
        Assert.True(files > 50, "the scan found the app's sources");
        Assert.Equal(new[]
        {
            "CurriculumConnectionsSettingsView.cs: var ink = new SolidColorBrush(isDark ? Color.FromArgb(255, 135, 184, 242) : Color.FromArgb(255, 10, 84, 168));",
            "CurriculumConnectionsSettingsView.cs: BorderBrush = new SolidColorBrush(isDark ? Color.FromArgb(255, 43, 87, 128) : Color.FromArgb(255, 158, 194, 235)),",
            "CurriculumConnectionsSettingsView.cs: Background = new SolidColorBrush(isDark ? Color.FromArgb(255, 28, 41, 56) : Color.FromArgb(255, 237, 245, 252)),",
            "FormBuilders.cs: return Windows.UI.Color.FromArgb(",
            "FormBuilders.cs: return Windows.UI.Color.FromArgb(255, r, g, b);",
            "FormBuilders.cs: return Windows.UI.Color.FromArgb(255, 128, 128, 128);   // mid-grey, like the terminal picker",
            "SectionPreviewRow.cs: BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(51, 0, 0, 0)),",
        }.Order(StringComparer.Ordinal), found.Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// A PC that turns dark in the evening: every colour set in code is set again.
    /// The helper listens for the change, and no view asks it for a brush to keep.
    /// The progress panel draws its outcome's ordinary colours again itself.
    /// </summary>
    [Fact]
    public void EveryColourSetInCodeFollowsTheTheme()
    {
        string helper = Source("StatusColour.cs");
        Assert.Contains("element.ActualThemeChanged += (_, _) => draw();\n        element.Loaded += (_, _) => draw();\n        draw();", helper);
        Assert.Contains("else FollowTheTheme(element, () => Draw(element));", helper);
        Assert.Contains("Wear(line, kind?.ToString() ?? Nothing);", helper);
        Assert.Contains("public static void WearOnARow(IconElement sign, StatusKind kind) =>\n        Wear(sign, kind == StatusKind.Blocking ? BlockingOnARow : WarningOnARow);", helper);
        Assert.Contains("private static Brush Warning()", helper);
        Assert.Contains("private static Brush Blocking()", helper);

        var brush = new Regex(@"StatusColour\.(Warning|Blocking)(Key)?\b|Status(Warning|Blocking)Brush""\]");
        Assert.Empty(Lines(() => { }).Where(line => line.File.EndsWith(".cs", StringComparison.Ordinal) && brush.IsMatch(line.Line)).Select(line => line.File + ": " + line.Line.Trim()));

        string panel = Source("TaskProgressView.xaml.cs");
        Assert.Contains("StatusColour.FollowTheTheme(this, ColourTheOutcome);", panel);
        Assert.Contains("OutcomeIcon.Foreground = PhaseText.Foreground = _outcomeColour();", panel);
        Assert.Equal(1, panel.Split("PhaseText.Foreground").Length - 1);
        Assert.Contains("StatusColour.FollowTheTheme(drawn, () => drawn.Foreground = (Brush)Application.Current.Resources[colour]);", Source("RefusedEntry.cs"));
    }

    /// <summary>"Cancelled" and "Waiting for your answer…" are states and no problems, so they are in the ordinary text colour (the mac's #1005).</summary>
    [Fact]
    public void AStateThatIsNoProblemIsInTheOrdinaryTextColour()
    {
        string panel = Source("TaskProgressView.xaml.cs");
        Assert.Equal(2, panel.Split("Outcome(\"Cancelled\", Glyphs.Cancel, Primary,").Length - 1);
        Assert.Contains("private Brush Primary() => (Brush)Application.Current.Resources[\"TextFillColorPrimaryBrush\"];", panel);
        string drawn = Source("TaskProgressView.xaml");
        Assert.Contains("<FontIcon Glyph=\"&#xE897;\" FontSize=\"14\" />", drawn);
        Assert.Contains("<TextBlock Text=\"Waiting for your answer…\" />", drawn);
    }

    /// <summary>Everything the Assistant's window says has failed, by one method; and the download, in its own bubble.</summary>
    [Fact]
    public void WhatFailedInTheAssistantsWindowIsRedWithItsCircle()
    {
        string window = Source("AssistWindow.xaml.cs");
        Assert.Contains("StatusColour.Wear(body, StatusKind.Blocking);\n        AddCard(\"Assistant\", StatusColour.WithItsMark(body));", window);
        Assert.Contains("StatusColour.Wear(note.Text, StatusKind.Blocking);\n                StatusColour.PutItsMarkBefore(note.Row, note.Text);", window);
        foreach (string failed in new[]
        {
            "\"Nothing was put back: \" + problem.Message", "stopped.Message", "\"Nothing was put back: \" + error.Message",
            "\"The Plantoir tools couldn’t be found", "\"The assistant wouldn’t start.", "\"The assistant started, but Plantoir’s tools didn’t answer.",
            "$\"Something went wrong there: {error.Message}\"", "ClassDatesDialogWords.CouldNotOpen(_course)",
        })
        {
            Assert.Contains("SayWhatFailed(" + failed, window);
            Assert.DoesNotContain("Say(\"Assistant\", " + failed, window);
        }
    }

    /// <summary>What a deploy needs from Settings greys Deploy, so its notice is the red one.</summary>
    [Fact]
    public void WhatADeployNeedsFromSettingsIsRed() =>
        Assert.Matches("<InfoBar x:Name=\"DeployAccountNotice\"[^>]*Severity=\"Error\"", Source("SectionDetailView.xaml"));

    /// <summary>What stops the teacher is red.</summary>
    [Theory]
    [InlineData("AddSectionDialog.cs", "StatusColour.SayItFailed(_warningSlot, error.Message);")]
    [InlineData("AssistantSettingsPane.cs", "StatusColour.Say(failure, reason, StatusKind.Blocking);")]
    [InlineData("CourseSettingsView.xaml.cs", "StatusColour.SayOrHide(howITeachProblem, problem, StatusKind.Blocking);")]
    [InlineData("CourseSettingsView.xaml", "Foreground=\"{ThemeResource StatusBlockingBrush}\"")]
    [InlineData("TaskProgressView.xaml", "Foreground=\"{ThemeResource StatusBlockingBrush}\"")]
    [InlineData("WorkspacePickerView.xaml", "Foreground=\"{ThemeResource StatusBlockingBrush}\"")]
    [InlineData("DeployTokenRows.cs", "_panel.SavedTokenIsRefused ? StatusKind.Blocking")]
    [InlineData("SidebarPane.xaml.cs", "=> StatusColour.WearOnARow((PathIcon)sender, StatusKind.Blocking);")]
    [InlineData("NewCourseDialog.cs", "else StatusColour.SayItFailed(_validationText, message);")]
    [InlineData("PlanShareDialog.cs", "StatusColour.Wear(line, StatusKind.Blocking);")]
    [InlineData("RefusedEntry.cs", "_outline = StatusColour.Wear(new Border {")]
    [InlineData("RefusedEntry.cs", "StatusColour.Wear(sentence, StatusKind.Blocking);")]
    [InlineData("SectionScheduleDialog.cs", "Say(words, StatusKind.Blocking);\n        StatusColour.WearThatItFailed(_statusBlock);")]
    [InlineData("SidebarPane.xaml.cs", "ScheduledDeploy.TimeHasPassed(course, picked, now)) StatusColour.SayItFailed(warning, problem);")]
    [InlineData("SidebarPane.Reference.cs", "var trouble = StatusColour.Wear(new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed }, StatusKind.Blocking);")]
    [InlineData("SidebarPane.ReferenceGroups.cs", "var problem = StatusColour.Wear(new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed }, StatusKind.Blocking);")]
    public void WhatStopsTheTeacherIsRed(string file, string wears) => Assert.Contains(wears, Source(file));

    /// <summary>
    /// A line that only says why the button is greyed is in the quiet grey, with
    /// no sign (ruling 281.3): Add Section's and Copy a Page's. What it says is
    /// the line's own text, so a screen reader reads it. An Add that failed
    /// stays red, in the same place, and has the red circle.
    /// </summary>
    [Fact]
    public void WhyAButtonWaitsIsGreyWithNoSign()
    {
        string helper = Source("StatusColour.cs");
        int start = helper.IndexOf("public static void SayWhyItWaits(TextBlock line, string words)", StringComparison.Ordinal);
        Assert.True(start >= 0, "the helper has no line that waits");
        string says = helper[start..helper.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
        Assert.Contains("line.Text = words;", says);
        Assert.Contains("Wear(line, WhyItWaits);", says);
        Assert.DoesNotContain("Glyphs", says);
        Assert.DoesNotContain("AccessibilityView", says);
        Assert.Contains("if (worn is WhyItWaits && element is TextBlock quiet)\n        {\n            quiet.Foreground = (Brush)Application.Current.Resources[\"TextFillColorSecondaryBrush\"];\n            return;", helper);

        string addSection = Source("AddSectionDialog.cs");
        Assert.Contains("StatusColour.SayWhyItWaits(_warningSlot, waits ?? \" \");", addSection);
        Assert.DoesNotContain("StatusKind.Blocking", addSection);
        Assert.Equal(1, addSection.Split("StatusColour.SayItFailed(").Length - 1);   // the Add that failed

        string copyAPage = Source("CopyAPageDialog.cs");
        Assert.Contains("StatusColour.SayWhyItWaits(_askNote, waits ?? \"\");\n        _askNote.Visibility = waits is null ? Visibility.Collapsed : Visibility.Visible;", copyAPage);
        Assert.DoesNotContain("StatusKind.Blocking", copyAPage);

        var waitingLine = ContractLoader.LoadJson("shared-rules.json")["savingSettings"]!["refusedEntry"]!["waitingLine"]!;
        Assert.Contains("in the grey of the quiet text beside it, with NO sign, on both computers", waitingLine["rule"]!.ToString());
        Assert.Equal(["Add Section", "Copy a Page", "Rename Folder", "Import Courses for Reference", "Schedule a Deploy", "New Course"],
                     waitingLine["lines"]!.AsArray().Select(line => line!.ToString().Split(": ")[0]).Distinct());
    }

    /// <summary>
    /// With no course ticked, Import's line that says what it waits for is in
    /// the quiet grey, and the last thing in the sheet (rulings 284.1 and 284.2).
    /// </summary>
    [Fact]
    public void WhatImportWaitsForIsGreyAndLast()
    {
        string import = Method("SidebarPane.Reference.cs", "private async Task ImportFrom(string chosen,");
        Assert.Contains("StatusColour.SayWhyItWaits(tickSomething, ReferenceImport.TickSomething);", import);
        Assert.DoesNotContain("Wear(tickSomething", import);
        Assert.DoesNotContain("WithItsMark(tickSomething", import);
        Assert.Contains("body.Children.Add(tickSomething);\n        // Last, as on the mac,", import);
    }

    /// <summary>
    /// Import Courses for Reference is laid out as the mac's sheet (ruling
    /// 284.2): the code in bold with the name under it in grey, the counts
    /// smaller, the year at the right and live only for a ticked course; then
    /// the notes, smaller and grey. The list gives way in a small window.
    /// </summary>
    [Fact]
    public void ImportIsLaidOutAsTheMacsSheet()
    {
        string import = Method("SidebarPane.Reference.cs", "private async Task ImportFrom(string chosen,");
        int last = -1;
        foreach (string next in new[]
                 {
                     "Text = course.CodeShown, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,",
                     "StatusColour.WearQuietly(new TextBlock { Text = name,",
                     "words.Children.Add(SmallNote(ReferenceImport.CourseSectionsAndPages(",
                     "words.Children.Add(StatusColour.WithItsMark(trouble));",
                     "Grid.SetColumn(year, 1);",
                     "StatusColour.WearQuietly(new TextBlock { Text = ReferenceImport.Explanation,",
                     "body.Children.Add(listScroller);",
                     "SmallNote(ReferenceImport.BuiltWebsitesAreNotCopied)",
                     "SmallNote(ReferenceImport.AddOnsAreLeftBehind)",
                     "SmallNote(ReferenceCourse.PagesAreLocked)",
                     "body.Children.Add(tickSomething);",
                     "DialogScroller.KeepTheRestOnScreen(importDialog, body, listScroller, mostTall: () => 260);",
                 })
        {
            int at = import.IndexOf(next, StringComparison.Ordinal);
            Assert.True(at > last, next + " is gone or out of the mac's order");
            last = at;
        }
        Assert.Contains("year.IsEnabled = tick.IsChecked == true;", import);
        Assert.Contains("AutomationProperties.SetName(tick, course.ListedAs);", import);
        Assert.Contains("AutomationProperties.SetName(year, \"School year\");", import);
        Assert.Contains("Style = (Style)Application.Current.Resources[\"CaptionTextBlockStyle\"],", Method("SidebarPane.Reference.cs", "private static TextBlock SmallNote("));
    }

    /// <summary>
    /// Why a deploy cannot be scheduled yet is grey with no mark; a time that
    /// has passed is red after the circle; what it replaces is a caution
    /// (rulings 286.2 and 287.2).
    /// </summary>
    [Fact]
    public void WhyADeployCannotBeScheduledYetIsGreyAndAPassedTimeHasTheCircle()
    {
        string sheet = Method("SidebarPane.xaml.cs", "private async void AskWhenToDeploy(");
        Assert.Contains("body.Children.Add(StatusColour.WithItsMarkWhenItFailed(warning));", sheet);
        Assert.Contains("if (problem is null) StatusColour.SayOrHide(warning, replaces, StatusKind.Warning);", sheet);
        Assert.Contains("                if (chosen is { } picked && ScheduledDeploy.TimeHasPassed(course, picked, now)) StatusColour.SayItFailed(warning, problem);\n                else StatusColour.SayWhyItWaits(warning, problem);\n                warning.Visibility = Visibility.Visible;", sheet);
        Assert.DoesNotContain("StatusKind.Blocking", sheet);
    }

    /// <summary>
    /// Schedule can grey by itself, when the token store answers: the keyboard
    /// leaves it first, or WinUI would choose Help or Cancel and a second Enter
    /// would press that. It goes to the facts, a tab stop where Enter does nothing.
    /// </summary>
    [Fact]
    public void TheKeyboardLeavesScheduleBeforeItGreys()
    {
        string sheet = Method("SidebarPane.xaml.cs", "private async void AskWhenToDeploy(");
        Assert.Contains("var factsScroller = new ScrollViewer { Content = facts, IsTabStop = true };", sheet);
        int moves = sheet.IndexOf("if (problem is not null) DialogButtons.MoveTheKeyboardOffPrimary(dialog, factsScroller);", StringComparison.Ordinal);
        int greys = sheet.IndexOf("DialogButtons.EnablePrimary(dialog, problem is null);", StringComparison.Ordinal);
        Assert.True(moves >= 0 && greys > moves, "Schedule greys before the keyboard has left it");
    }

    /// <summary>A method of a view, from its signature to its end.</summary>
    private static string Method(string file, string signature)
    {
        string view = Source(file);
        int start = view.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, signature + " is gone");
        int end = view.IndexOf("\n    }", start, StringComparison.Ordinal);
        return view[start..(end < 0 ? view.Length : end)];
    }

    /// <summary>
    /// The Rename Folder sheet's line that says why Rename waits is in the
    /// quiet grey, in the place of a rename that failed and never beside it;
    /// the box is not marked meanwhile (ruling 282.1). A rename that failed
    /// keeps its own line.
    /// </summary>
    [Fact]
    public void WhyRenameFolderWaitsIsGreyInTheFailuresPlace()
    {
        string sheet = RenameFolderSheet();
        Assert.Contains("body.Children.Add(StatusColour.WithItsMark(problem));   // what failed (ruling 282.2)\n        body.Children.Add(waiting);", sheet);
        Assert.Contains("StatusColour.SayWhyItWaits(waiting, waits ?? \"\");", sheet);
        Assert.Contains("waiting.Visibility = waits is null || problem.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;", sheet);
        Assert.Contains("entry.Show(WhyItWaits() is null ? SpecialFolderRenamer.Problem(", sheet);
        Assert.Contains("problem.Text = failure;", sheet);
        Assert.DoesNotContain("SayWhyItWaits(problem", sheet);
    }

    /// <summary>
    /// Rename is greyed while its sheet says why it waits, a press that lands
    /// as it greys starts nothing, and the sheet follows whatever it waits for
    /// (ruling 282.1). The keyboard leaves Rename before it greys.
    /// </summary>
    [Fact]
    public void RenameFolderIsGreyWhileItWaits()
    {
        string sheet = RenameFolderSheet();
        Assert.Contains("string? WhyItWaits() => !renaming && ", sheet);
        Assert.Contains("CourseActivity.FolderRenameWaits(folder, _course.Code)", sheet);
        Assert.Contains("bool canBePressed = waits is null\n", sheet);
        int moves = sheet.IndexOf("if (waits is not null) DialogButtons.MoveTheKeyboardOffPrimary(dialog, field);", StringComparison.Ordinal);
        int greys = sheet.IndexOf("DialogButtons.EnablePrimary(dialog, canBePressed);", StringComparison.Ordinal);
        Assert.True(moves >= 0 && greys > moves, "Rename greys before the keyboard has left it");

        int press = sheet.IndexOf("dialog.PrimaryButtonClick += ", StringComparison.Ordinal);
        int asked = sheet.IndexOf("if (WhyItWaits() is not null)", press, StringComparison.Ordinal);
        int starts = sheet.IndexOf("new FolderRenameRun()", press, StringComparison.Ordinal);
        Assert.True(asked > press && asked < starts, "the press starts a rename without asking why it waits");

        Assert.Contains("_showTheSheetsButtons = ShowTheButtons;", sheet);
        string view = Source("CourseSettingsView.xaml.cs");
        Assert.Contains("_showTheSheetsButtons?.Invoke();", view);   // a rename or a restore, in any window
        foreach (string notice in new[] { "CourseActivity.UndoHoldsChanged", "Plantoir.Core.Assist.LeaseWatcher.Changed" })
        {
            Assert.Contains(notice + " += _followTheQuit;", sheet);
            Assert.Contains(notice + " -= _followTheQuit;", view);
        }
    }

    private static string RenameFolderSheet()
    {
        string view = Source("CourseSettingsView.xaml.cs");
        int start = view.IndexOf("private async Task OpenRenameFolderDialog(", StringComparison.Ordinal);
        Assert.True(start >= 0, "Course Settings has no Rename Folder sheet");
        return view[start..view.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
    }

    /// <summary>
    /// Ruling 282.2: a line that says something failed, in a sheet still being
    /// filled in, has the red circle before it, and the contract says so. A new
    /// such line is added here.
    /// </summary>
    [Theory]
    [InlineData("CopyPageStoppedPanel.cs", 1, "Children.Add(StatusColour.WithItsMark(_sentence));")]
    [InlineData("CourseSettingsView.xaml.cs", 2, "body.Children.Add(StatusColour.WithItsMark(problem));")]
    [InlineData("SidebarPane.ReferenceGroups.cs", 1, "Children = { nameEntry, StatusColour.WithItsMark(problem) } },")]
    [InlineData("SidebarPane.Reference.cs", 1, "Children = { picker, StatusColour.WithItsMark(warning) } },")]
    [InlineData("SidebarPane.Reference.cs", 1, "picker, nameEntry, StatusColour.WithItsMark(warning), notes },")]
    [InlineData("AddSectionDialog.cs", 1, "panel.Children.Add(StatusColour.WithItsMarkWhenItFailed(_warningSlot));")]
    [InlineData("NewCourseDialog.cs", 1, "_root.Children.Add(StatusColour.WithItsMarkWhenItFailed(_validationText));")]
    [InlineData("SidebarPane.xaml.cs", 1, "body.Children.Add(StatusColour.WithItsMarkWhenItFailed(warning));")]
    [InlineData("SectionScheduleDialog.cs", 1, "answer.Children.Add(StatusColour.WithItsMarkWhenItFailed(_statusBlock));")]
    [InlineData("DeployTokenRows.cs", 1, "{ entry, StatusColour.WithItsMarkWhenItFailed(problem), busy }")]
    public void ALineThatSaysSomethingFailedHasTheCircle(string file, int times, string drawn)
    {
        Assert.Equal(times, Source(file).Split(drawn).Length - 1);
        string notMarked = ContractLoader.LoadJson("shared-rules.json")["savingSettings"]!["refusedEntry"]!["notMarked"]!.ToString();
        Assert.Contains("a line that says something FAILED has the filled red circle with an exclamation mark before it, on both computers (ruling 282.2", notMarked);
        Assert.Contains("With no sign, as before: the sentence of a refused entry", notMarked);
        Assert.Contains("so has its line that says the time picked has already passed (ruling 286.2)", notMarked);
    }

    /// <summary>
    /// A line that says one thing or another has the circle only while it says
    /// what failed: not while it says why a button waits, and not when it says
    /// again what a marked box says. The circle goes with what the line wears.
    /// </summary>
    [Fact]
    public void ALineThatIsEitherHasTheCircleOnlyWhileItSaysWhatFailed()
    {
        string helper = Source("StatusColour.cs");
        Assert.Contains("void ShowOrHide() => mark.Visibility = line.GetValue(WornProperty) is ItFailed ? Visibility.Visible : Visibility.Collapsed;\n        line.RegisterPropertyChangedCallback(WornProperty, (_, _) => ShowOrHide());\n        ShowOrHide();", helper);
        Assert.Contains("public static void WearThatItFailed(TextBlock line) => Wear(line, ItFailed);", helper);
        Assert.Contains("worn is nameof(StatusKind.Blocking) or BlockingOnARow or ItFailed ? Blocking() : Warning();", helper);

        string wizard = Source("NewCourseDialog.cs");
        Assert.Contains("if (withNoSign) StatusColour.Say(_validationText, message, StatusKind.Blocking);\n        else StatusColour.SayItFailed(_validationText, message);", wizard);
        Assert.Contains("ShowValidation(codeProblem, withNoSign: true);", wizard);
        Assert.Contains("ShowValidation(problem, withNoSign: true);", wizard);
        Assert.Equal(2, wizard.Split("withNoSign: true").Length - 1);
        // A folder that could not be got ready failed; one still being got ready is a wait, in a line of its own.
        Assert.Contains("else if (ToolchainReadiness.RefusalFor(state) is { } notReady) ShowValidation(notReady);", wizard);

        Assert.Contains("if (_panel.SheetProblemIsTheToken) StatusColour.Wear(problem, StatusKind.Blocking);\n            else StatusColour.WearThatItFailed(problem);\n            RefusedEntry.Say(problem, _panel.SheetProblem);", Source("DeployTokenRows.cs"));
        // What a box refuses: its own sentence is never given a circle.
        Assert.DoesNotContain("WithItsMark", Source("RefusedEntry.cs"));
        Assert.DoesNotContain("WithItsMark(_refusal)", Source("AddSectionDialog.cs"));
    }

    /// <summary>
    /// New Course waits for a working folder being got ready as the mac's does
    /// (#1234): both buttons that make a course are greyed, and a line of its
    /// own says why in the quiet grey, never in the line for a failure. The
    /// keyboard leaves a button before it greys, and the wizard follows the
    /// folder only while it is open.
    /// </summary>
    [Fact]
    public void NewCourseIsGreyWhileTheFolderIsBeingGotReadyAndSaysWhyInGrey()
    {
        string wizard = Source("NewCourseDialog.cs");
        Assert.Contains("StatusColour.SayWhyItWaits(_waitingLine, ToolchainReadiness.GettingReadyMessage);\n        _root.Children.Add(_waitingLine);", wizard);
        Assert.Equal(1, wizard.Split("ToolchainReadiness.GettingReadyMessage").Length - 1);
        Assert.Contains("DialogButtons.EnablePrimary(this, canCreate && !_theFolderIsBeingGotReady,", wizard);
        Assert.Contains("ToolchainReadiness.Changed += OnReadinessChanged;\n            FollowTheFolder();", wizard);
        Assert.Contains("Closed += (_, _) => ToolchainReadiness.Changed -= OnReadinessChanged;", wizard);

        string wait = Method("NewCourseDialog.cs", "private void ShowWhetherTheFolderIsBeingGotReady(");
        int last = -1;
        foreach (string next in new[]
                 {
                     "ClearValidation();",
                     "DialogButtons.MoveTheKeyboardOffPrimary(this, _codeBox);",
                     "DialogButtons.MoveTheKeyboardOff(this, _exampleButton, _codeBox);",
                     "_theFolderIsBeingGotReady = waits;",
                     "_exampleButton.IsEnabled = !waits;",
                     "RefreshCreateEnabled();",
                 })
        {
            int at = wait.IndexOf(next, StringComparison.Ordinal);
            Assert.True(at > last, next + " is gone or out of order");
            last = at;
        }
    }

    /// <summary>
    /// Class Dates greys Read the Dates until there is something to read, by
    /// whichever way is chosen, and says nothing (the mac's <c>canRead</c>, #1234).
    /// </summary>
    [Fact]
    public void ReadTheDatesIsGreyWithNoWordsUntilThereIsSomethingToRead()
    {
        string dates = Source("SectionScheduleDialog.cs");
        Assert.Contains("0 => _typedBox.Text,\n        1 => _pickedFilePath,\n        _ => _sheetUrlBox.Text,", dates);
        Assert.Contains("private bool CanRead => !_isReading && !string.IsNullOrWhiteSpace(WhatIsGiven);", dates);
        Assert.Contains("IsSecondaryButtonEnabled = CanRead;", dates);
        Assert.Contains("if (!CanRead) return;\n        _isReading = true;", dates);
        Assert.DoesNotContain("\"Please ", dates);
        string notMarked = ContractLoader.LoadJson("shared-rules.json")["savingSettings"]!["refusedEntry"]!["notMarked"]!.ToString();
        Assert.DoesNotContain("Class Dates needs", notMarked);
        Assert.DoesNotContain("New Course waits", notMarked);
    }

    /// <summary>"Looking over the course's pages…" is what a rename is doing, not that it failed: the quiet grey, in a line of its own with no circle.</summary>
    [Fact]
    public void WhatARenameIsDoingIsGreyWithNoCircle()
    {
        string sheet = Source("CourseSettingsView.xaml.cs");
        Assert.Contains("StatusColour.SayWhyItWaits(whatItIsDoing, UnitWordRenameWording.LookingOver);", sheet);
        Assert.Contains("body.Children.Add(whatItIsDoing);", sheet);
        Assert.Contains("problem.Visibility = Visibility.Collapsed;\n            whatItIsDoing.Visibility = Visibility.Visible;\n            var ended = await RenameNow();\n            whatItIsDoing.Visibility = Visibility.Collapsed;", sheet);
        Assert.DoesNotContain(" Say(UnitWordRenameWording.LookingOver)", sheet);
    }

    /// <summary>The circle is a square of one size, so Windows' larger text must not make its two glyphs outgrow it.</summary>
    [Fact]
    public void TheCircleIsWholeAtEveryTextSize() =>
        Assert.Contains("FontSize = size,\n            // Of its own size at every size of Windows' text, or the square it is drawn in would cut it off.\n            IsTextScaleFactorEnabled = false,", Source("RefusedEntry.cs"));

    /// <summary>The two rename sheets, and the two sheets of a course kept for reference, each have one.</summary>
    [Fact]
    public void BothOfAPairAreRed()
    {
        Assert.Equal(2, Source("CourseSettingsView.xaml.cs").Split("StatusColour.Wear(problem, StatusKind.Blocking);").Length - 1);
        Assert.Equal(2, Source("SidebarPane.Reference.cs").Split("var warning = StatusColour.Wear(new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed }, StatusKind.Blocking);").Length - 1);
    }

    /// <summary>What the teacher can go past is orange.</summary>
    [Theory]
    [InlineData("AssistantSettingsPane.cs", "StatusColour.SayOrHide(_smallerCaution, sc, StatusKind.Warning);")]
    [InlineData("AssistantSettingsPane.cs", "StatusColour.SayOrHide(_largerCaution, lc, StatusKind.Warning);")]
    [InlineData("AssistantSettingsPane.cs", "StatusColour.SayOrHide(_confirmationCaution,")]
    [InlineData("BackupsSettingsPane.cs", "FontSize = 16, VerticalAlignment = VerticalAlignment.Top }, StatusKind.Warning)")]
    [InlineData("BackupsSettingsPane.cs", "MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Left }, StatusKind.Warning);")]
    [InlineData("CourseSettingsView.xaml.cs", "StatusColour.Say(slot, warning, StatusKind.Warning);")]
    [InlineData("CourseSettingsView.xaml.cs", "UnitWordRenameWording.InterruptedRename(oldWord, interruptedTarget), StatusKind.Warning);")]
    [InlineData("CourseSettingsView.xaml.cs", ".Replace(\"{new}\", interruptedTarget), StatusKind.Warning);")]
    [InlineData("CoverageTabView.cs", "StatusColour.Wear(symbol, StatusKind.Warning);")]
    [InlineData("DeployTokenRows.cs", "_panel.SavedTokenEnds(now, TimeZoneInfo.Local) ? StatusKind.Warning")]
    [InlineData("LinksChecklistDialog.cs", "StatusColour.Say(line, warning, StatusKind.Warning);")]
    [InlineData("FormBuilders.cs", "StatusColour.Say(caption, text, StatusKind.Warning);")]
    [InlineData("NewCourseDialog.cs", "StatusColour.SayOrHide(_gradeWarningSlot, warning, StatusKind.Warning);")]
    [InlineData("PlanShareBarView.cs", "Glyph = Glyphs.Warning, FontSize = 14, IsTextScaleFactorEnabled = false }, StatusKind.Warning);")]
    [InlineData("PlanShareTablesView.cs", "StatusColour.WearOnARow(triangle, StatusKind.Warning);")]
    [InlineData("SidebarPane.xaml.cs", "=> StatusColour.WearOnARow((FontIcon)sender, StatusKind.Warning);")]
    [InlineData("StartOfYearSheetView.cs", "StatusColour.Say(warning, sheet.Warnings[i], StatusKind.Warning);")]
    public void WhatTheTeacherCanGoPastIsOrange(string file, string wears) => Assert.Contains(wears, Source(file));

    /// <summary>Both of the sidebar's triangles: a section's, and a course's.</summary>
    [Fact]
    public void BothOfTheSidebarsTrianglesWearIt()
    {
        string sidebar = Source("SidebarPane.xaml");
        Assert.Equal(2, sidebar.Split("Glyph=\"{x:Bind WarningGlyph}\" FontSize=\"12\" Loaded=\"WarningTriangle_Loaded\"").Length - 1);
        Assert.Contains("Visibility=\"{x:Bind MarkWarningVisibility, Mode=OneWay}\"", sidebar);
        Assert.Contains("Raise(nameof(MarkWarningVisibility));", Source("SidebarPane.xaml.cs"));
        // Beside a section's triangle, and no third one: the red circle of a deploy that failed (ruling 278.2).
        Assert.Equal(1, sidebar.Split("Loaded=\"FailureCircle_Loaded\"").Length - 1);
        Assert.Contains("Visibility=\"{x:Bind MarkFailureVisibility, Mode=OneWay}\"", sidebar);
    }

    /// <summary>Colour is never the only sign: a caution has its triangle, and a problem beside a row or on a status line the red circle.</summary>
    [Fact]
    public void ACautionHasItsTriangleAndAStatusLineItsCircle()
    {
        string helper = Source("StatusColour.cs");
        Assert.Contains("new Run { Text = Glyphs.Warning,", helper);
        Assert.Contains("AutomationProperties.SetName(line, words);", helper);
        Assert.Contains("Grid mark = RefusedEntry.Mark(MarkSize, \"lineMark\");", helper);
        // Centred as its sentence is, so the circle stands beside a short one.
        Assert.Contains("TextAlignment=\"Center\" HorizontalAlignment=\"Center\"", Source("WorkspacePickerView.xaml"));
        foreach (var (file, marked) in new[]
        {
            ("AssistantSettingsPane.cs", "StatusColour.WithItsMark(failure)"),
            ("CourseSettingsView.xaml.cs", "StatusColour.WithItsMark(howITeachProblem)"),
            ("CourseSettingsView.xaml.cs", "StatusColour.PutItsMarkBefore(NotWrittenRow, NotWrittenText);"),
            ("SidebarPane.Reference.cs", "StatusColour.WithItsMark(trouble)"),
            ("TaskProgressView.xaml.cs", "StatusColour.PutItsMarkBefore(LaunchProblemRow, LaunchProblemText);"),
            ("WorkspacePickerView.xaml.cs", "StatusColour.PutItsMarkBefore(ProblemRow, ProblemText);"),
        })
            Assert.Contains(marked, Source(file));
        // A line's Parent is null until its page is on screen: asking for it as a page was made ended Plantoir as it opened.
        Assert.DoesNotContain(".Parent;", helper);
        foreach (var (page, line) in new[] { ("CourseSettingsView.xaml", "NotWritten"), ("TaskProgressView.xaml", "LaunchProblem"), ("WorkspacePickerView.xaml", "Problem") })
            Assert.Matches($"<Grid x:Name=\"{line}Row\">\\s*<TextBlock x:Name=\"{line}Text\"[^>]*/>\\s*</Grid>", Source(page));
    }

    /// <summary>
    /// Ruling 257.4: a bar across the window has the triangle or the red circle,
    /// not InfoBar's own circles. Every InfoBar in the app that can warn or stop
    /// (its Severity is, or can become, Warning or Error) is found here, and each
    /// is given to <c>StatusColour.WearItsSign</c>. A new one fails this until it is.
    /// </summary>
    [Fact]
    public void EveryBarThatWarnsOrStopsWearsTheSharedSign()
    {
        List<string> canWarn = [], worn = [];
        var code = Files(".cs").ToList();
        foreach (var (file, text) in Files(".xaml"))
            foreach (Match bar in Regex.Matches(text, @"<InfoBar\s[^>]*>"))
            {
                string name = Regex.Match(bar.Value, @"x:Name=""(\w+)""").Groups[1].Value;
                Match written = Regex.Match(bar.Value, @"\bSeverity=""([^""]*)""");
                bool warns = written.Success && !IsQuiet("InfoBarSeverity." + written.Groups[1].Value);
                if (name.Length > 0)
                    warns |= code.Where(source => Page(source.File) == Page(file)).Any(source => IsSetToWarn(source.Text, name));
                if (warns) canWarn.Add(Page(file) + ": " + name);
            }
        foreach (var (file, text) in code)
        {
            foreach (string name in BarsMadeInCodeThatCanWarn(text)) canWarn.Add(Page(file) + ": " + name);
            foreach (Match given in Regex.Matches(text, @"StatusColour\.WearItsSign\((\w+)\)")) worn.Add(Page(file) + ": " + given.Groups[1].Value);
        }
        Assert.Equal(new[]
        {
            "MainWindow: GettingReadyNotice",
            "PlanShareDialog: bar",
            "SectionDetailView: CustomAddressNotice",
            "SectionDetailView: DeployAccountNotice",
            "SectionDetailView: DeployTokenEndNotice",
            "SectionDetailView: ScheduledPublishNotice",
        }.Order(StringComparer.Ordinal), canWarn.Order(StringComparer.Ordinal));
        Assert.Equal(canWarn.Order(StringComparer.Ordinal), worn.Order(StringComparer.Ordinal));
    }

    /// <summary>However a bar is written in code, the rule above finds it, and one that only informs is let be.</summary>
    [Theory]
    [InlineData("var b = new InfoBar { Severity = InfoBarSeverity.Error };", "b")]
    [InlineData("InfoBar b = new() { Severity = InfoBarSeverity.Error };", "b")]
    [InlineData("InfoBar b = new InfoBar() { Severity = InfoBarSeverity.Warning };", "b")]
    [InlineData("_b = new InfoBar { Message = \"a; b\", Severity = InfoBarSeverity.Error };", "_b")]
    [InlineData("var b = new InfoBar { ActionButton = Made(() => { Go(); }), Severity = InfoBarSeverity.Error };", "b")]
    [InlineData("var b = new InfoBar();\nb.Severity = InfoBarSeverity.Warning;", "b")]
    [InlineData("Show(new InfoBar { Severity = InfoBarSeverity.Error });", "")]
    [InlineData("var b = new InfoBar { Severity = InfoBarSeverity.Informational };", null)]
    public void ABarThatCanWarnIsFoundHoweverItIsWritten(string code, string? name) =>
        Assert.Equal(name is null ? Array.Empty<string>() : new[] { name }, BarsMadeInCodeThatCanWarn(code).ToArray());

    /// <summary>The three warning lines drawn in an InfoBar's colours, which are not InfoBars, have the triangle too.</summary>
    [Fact]
    public void EachWarningLineDrawnLikeABarHasTheTriangle()
    {
        int lines = 0;
        foreach (var (_, text) in Files(".xaml"))
            foreach (Match line in Regex.Matches(text, @"InfoBarWarningSeverityBackgroundBrush.*?<FontIcon ([^>]*)>", RegexOptions.Singleline))
            {
                lines++;
                Assert.Contains("Glyph=\"&#xE7BA;\"", line.Groups[1].Value);
                Assert.Contains("InfoBarWarningSeverityIconBackground", line.Groups[1].Value);
            }
        Assert.Equal(3, lines);
    }

    /// <summary>The sign goes with what the bar says now: set again when its severity changes, and when the PC changes between light and dark.</summary>
    [Fact]
    public void ABarsSignFollowsItsSeverityAndTheTheme()
    {
        string helper = Source("StatusColour.cs");
        Assert.Contains("bar.RegisterPropertyChangedCallback(InfoBar.SeverityProperty, (_, _) => DrawItsSign(bar));", helper);
        Assert.Contains("FollowTheTheme(bar, () => DrawItsSign(bar));", helper);
    }

    /// <summary>The triangle warns, the red circle stops, and a bar that only informs keeps InfoBar's own sign.</summary>
    [Fact]
    public void ABarHasTheTriangleOrTheRedCircle()
    {
        string helper = Source("StatusColour.cs");
        Assert.Contains("if (bar.Severity == InfoBarSeverity.Warning) bar.IconSource = Triangle();", helper);
        Assert.Contains("else if (bar.Severity == InfoBarSeverity.Error) bar.IconSource = RedCircle();", helper);
        Assert.Contains("else bar.IconSource = null;", helper);
        Assert.Contains("Glyph = Glyphs.Warning,", helper);
    }

    /// <summary>
    /// The red circle is a picture, in the app's folder, that takes the brush's
    /// colour. Never a PathIconSource: an InfoBar makes two icons from one
    /// source, a shape can belong to one, and the page it is on never opens.
    /// </summary>
    [Fact]
    public void TheRedCircleIsAPictureThatCanBeUsedTwice()
    {
        string helper = Source("StatusColour.cs");
        Assert.Contains("UriSource = new Uri(\"ms-appx:///Assets/BarRedCircle.png\"),", helper);
        Assert.Contains("ShowAsMonochrome = true,", helper);
        Assert.Contains("<Content Include=\"Assets\\BarRedCircle.png\" CopyToOutputDirectory=\"PreserveNewest\" />",
            File.ReadAllText(Path.Combine(App, "Plantoir.csproj")));
        Assert.DoesNotContain(Files(".cs").Concat(Files(".xaml")), source => MakesAShapeForASign(source.Text));
    }

    /// <summary>However a shape is made for a sign the rule above finds it, and a comment that names one is let be.</summary>
    [Theory]
    [InlineData("return new PathIconSource { Data = shape };", true)]
    [InlineData("PathIconSource sign = new() { Data = shape };", true)]
    [InlineData("<controls:PathIconSource Data=\"M0,0\" />", true)]
    [InlineData("    /// Not a <c>PathIconSource</c>.", false)]
    public void AShapeForASignIsFoundHoweverItIsWritten(string text, bool found) => Assert.Equal(found, MakesAShapeForASign(text));

    /// <summary>A circle with the exclamation mark cut out of it: a stroke, a gap and a dot down the middle, and nothing in the corners.</summary>
    [Fact]
    public void TheRedCirclesPictureHasItsExclamationMark()
    {
        byte[] file = File.ReadAllBytes(Path.Combine(App, "Assets", "BarRedCircle.png"));
        const int Side = 32, Header = 8 + 25;   // the PNG's own eight bytes, then its IHDR
        Assert.Equal(Side, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(16)));
        Assert.Equal("IDAT", System.Text.Encoding.ASCII.GetString(file, Header + 4, 4));
        int length = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(Header));
        using var unpacked = new MemoryStream();
        using (var packed = new System.IO.Compression.ZLibStream(new MemoryStream(file, Header + 8, length), System.IO.Compression.CompressionMode.Decompress))
            packed.CopyTo(unpacked);
        byte[] rows = unpacked.ToArray();
        // Each row is a byte that says it is not filtered, then four bytes a pixel, the last how solid it is.
        int Solid(int row, int column) => rows[row * (Side * 4 + 1) + 1 + column * 4 + 3];
        Assert.Equal(255, Solid(4, 16));    // above the mark
        Assert.Equal(0, Solid(13, 16));     // the stroke
        Assert.Equal(255, Solid(18, 16));   // the gap
        Assert.Equal(0, Solid(21, 16));     // the dot
        Assert.Equal(255, Solid(27, 16));   // below it
        Assert.Equal(255, Solid(13, 8));    // beside it
        Assert.Equal(0, Solid(0, 0));       // a corner
    }

    /// <summary>The red circle's picture is hidden from a screen reader, for every icon the bar makes. In the real window: <c>LightAndDarkUiTests</c>.</summary>
    [Fact]
    public void ABarsPictureIsKeptFromScreenReaders()
    {
        string helper = Source("StatusColour.cs");
        Assert.Contains("InfoBarTemplateSettings.IconElementProperty, (_, _) => KeepItsPictureFromScreenReaders(bar));", helper);
        Assert.Contains("AutomationProperties.SetAccessibilityView(picture, AccessibilityView.Raw);", helper);
    }

    /// <summary>In a bar's own pair of colours: the one orange and the one red (<see cref="AnInfoBarsSignIsInTheSameTwo"/>), and the system's in a contrast theme.</summary>
    [Fact]
    public void ABarsSignIsInInfoBarsOwnColours()
    {
        string helper = Source("StatusColour.cs");
        Assert.Contains("Foreground = (Brush)Application.Current.Resources[\"InfoBarWarningSeverityIconBackground\"],", helper);
        Assert.Contains("Foreground = (Brush)Application.Current.Resources[\"InfoBarErrorSeverityIconBackground\"],", helper);
    }

    // ---- Functions ---------------------------------------------------------------------

    /// <summary>Whether a line that is not a comment names a PathIconSource.</summary>
    private static bool MakesAShapeForASign(string text) => Regex.IsMatch(text, @"^(?!\s*//).*\bPathIconSource\b", RegexOptions.Multiline);

    /// <summary>A severity that neither warns nor stops, written out. Anything else, a choice between two included, can.</summary>
    private static bool IsQuiet(string severity) => severity.Trim() is "InfoBarSeverity.Informational" or "InfoBarSeverity.Success";

    /// <summary>The name of each InfoBar made in <paramref name="code"/> that can warn or stop: empty for one made without a name.</summary>
    private static List<string> BarsMadeInCodeThatCanWarn(string code)
    {
        List<string> names = [];
        // Words can hold a semicolon or a brace, so they are taken out first.
        string wordless = Regex.Replace(code, @"""(?:\\.|[^""\\\n])*""", "\"\"");
        foreach (Match made in Regex.Matches(wordless, @"(?:(?<name>\w+) = )?new InfoBar\b|\bInfoBar\?? (?<name>\w+) = new\b"))
        {
            string name = made.Groups["name"].Value;
            Match written = Regex.Match(RestOfTheStatement(wordless, made.Index + made.Length), @"\bSeverity = ([^,;}\n]+)");
            if ((written.Success && !IsQuiet(written.Groups[1].Value)) || (name.Length > 0 && IsSetToWarn(wordless, name))) names.Add(name);
        }
        return names;
    }

    /// <summary>From <paramref name="start"/> to the semicolon that ends the statement, past any inside braces.</summary>
    private static string RestOfTheStatement(string code, int start)
    {
        int depth = 0, end = start;
        while (end < code.Length && (code[end] != ';' || depth > 0))
        {
            if (code[end] == '{') depth++;
            if (code[end] == '}') depth--;
            end++;
        }
        return code[start..end];
    }

    private static bool IsSetToWarn(string code, string bar) =>
        Regex.Matches(code, $@"\b{bar}\.Severity = ([^;]+);").Any(set => !IsQuiet(set.Groups[1].Value));

    /// <summary>The page or window a source belongs to: MainWindow for MainWindow.xaml, MainWindow.xaml.cs and MainWindow.Guidance.cs.</summary>
    private static string Page(string file) => file.Split('.')[0];

    private static IEnumerable<(string File, string Text)> Files(string extension) =>
        Lines(() => { }).Where(line => line.File.EndsWith(extension, StringComparison.Ordinal))
            .GroupBy(line => line.File).Select(file => (file.Key, string.Join("\n", file.Select(line => line.Line))));

    /// <summary>Every line of the app's own sources, with its file's name.</summary>
    private static IEnumerable<(string File, string Line)> Lines(Action countAFile)
    {
        foreach (string path in Directory.EnumerateFiles(App, "*.*", SearchOption.AllDirectories))
        {
            if (Path.GetRelativePath(App, path).Split(Path.DirectorySeparatorChar)[0] is "bin" or "obj") continue;
            if (Path.GetExtension(path) is not (".cs" or ".xaml")) continue;
            countAFile();
            foreach (string line in File.ReadAllLines(path)) yield return (Path.GetFileName(path), line);
        }
    }

    /// <summary>The WCAG contrast ratio of two colours given as six hex digits.</summary>
    private static double Contrast(string first, string second)
    {
        double one = Luminance(first), other = Luminance(second);
        return (Math.Max(one, other) + 0.05) / (Math.Min(one, other) + 0.05);
    }

    private static double Luminance(string hex) => 0.2126 * Linear(hex[..2]) + 0.7152 * Linear(hex[2..4]) + 0.0722 * Linear(hex[4..6]);

    private static double Linear(string channel)
    {
        double value = int.Parse(channel, NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
        return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }
}
