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
    /// No view has a caution or critical colour of its own. The two states of
    /// the progress panel that are no problem ("Cancelled", "Waiting for your
    /// answer…") are #1005's, not this rule's, and are named.
    /// </summary>
    [Fact]
    public void EveryPlaceAsksTheHelper()
    {
        var own = new Regex(@"SystemFillColor(Caution|Critical)Brush|SystemErrorTextColor|Colors\.(Orange|DarkOrange|OrangeRed|Red|DarkRed|Crimson|Firebrick)\b|Foreground=""(Orange|Red|DarkOrange|DarkRed)""");
        var found = new List<string>();
        int files = 0;
        foreach (string path in Directory.EnumerateFiles(App, "*.*", SearchOption.AllDirectories))
        {
            string inside = Path.GetRelativePath(App, path);
            if (inside.Split(Path.DirectorySeparatorChar)[0] is "bin" or "obj" || Path.GetExtension(path) is not (".cs" or ".xaml")) continue;
            files++;
            foreach (string line in File.ReadAllLines(path))
                if (own.IsMatch(line)) found.Add(Path.GetFileName(path) + ": " + line.Trim());
        }
        Assert.True(files > 50, "the scan found the app's sources");
        Assert.Equal(new[]
        {
            "TaskProgressView.xaml.cs: private Brush Caution() => (Brush)Application.Current.Resources[\"SystemFillColorCautionBrush\"];",
            "TaskProgressView.xaml: <FontIcon Glyph=\"&#xE897;\" FontSize=\"14\" Foreground=\"{ThemeResource SystemFillColorCautionBrush}\" />",
            "TaskProgressView.xaml: <TextBlock Text=\"Waiting for your answer…\" Foreground=\"{ThemeResource SystemFillColorCautionBrush}\" />",
        }.Order(StringComparer.Ordinal), found.Order(StringComparer.Ordinal));
    }

    /// <summary>What stops the teacher is red.</summary>
    [Theory]
    [InlineData("AddSectionDialog.cs", "StatusColour.Say(_warningSlot, waits ?? \" \", StatusKind.Blocking);")]
    [InlineData("AddSectionDialog.cs", "StatusColour.Say(_warningSlot, error.Message, StatusKind.Blocking);")]
    [InlineData("AssistantSettingsPane.cs", "StatusColour.Say(failure, reason, StatusKind.Blocking);")]
    [InlineData("CourseSettingsView.xaml.cs", "StatusColour.SayOrHide(howITeachProblem, problem, StatusKind.Blocking);")]
    [InlineData("CourseSettingsView.xaml", "Foreground=\"{ThemeResource StatusBlockingBrush}\"")]
    [InlineData("TaskProgressView.xaml", "Foreground=\"{ThemeResource StatusBlockingBrush}\"")]
    [InlineData("WorkspacePickerView.xaml", "Foreground=\"{ThemeResource StatusBlockingBrush}\"")]
    [InlineData("TaskProgressView.xaml.cs", "private Brush Critical() => StatusColour.Blocking();")]
    [InlineData("NewCourseDialog.cs", "Foreground = StatusColour.Blocking(),")]
    [InlineData("PlanShareDialog.cs", "line.Foreground = StatusColour.Blocking();")]
    [InlineData("RefusedEntry.cs", "BorderBrush = StatusColour.Blocking(),")]
    [InlineData("RefusedEntry.cs", "Foreground = StatusColour.Blocking(),")]
    [InlineData("SectionScheduleDialog.cs", "private void SayWhatIsWrong(string words) => Say(words, StatusKind.Blocking);")]
    [InlineData("SidebarPane.xaml.cs", "StatusColour.SayOrHide(warning, problem ?? replaces, problem is null ? StatusKind.Warning : StatusKind.Blocking);")]
    [InlineData("SidebarPane.Reference.cs", "var trouble = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Foreground = StatusColour.Blocking() };")]
    [InlineData("SidebarPane.Reference.cs", "Text = ReferenceImport.TickSomething, TextWrapping = TextWrapping.Wrap, Foreground = StatusColour.Blocking() }")]
    [InlineData("SidebarPane.ReferenceGroups.cs", "Foreground = StatusColour.Blocking() };")]
    public void WhatStopsTheTeacherIsRed(string file, string wears) => Assert.Contains(wears, Source(file));

    /// <summary>The two rename sheets, and the two sheets of a course kept for reference, each have one.</summary>
    [Fact]
    public void BothOfAPairAreRed()
    {
        Assert.Equal(2, Source("CourseSettingsView.xaml.cs").Split("Foreground = StatusColour.Blocking(),").Length - 1);
        Assert.Equal(2, Source("SidebarPane.Reference.cs").Split("var warning = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Foreground = StatusColour.Blocking() };").Length - 1);
    }

    /// <summary>What the teacher can go past is orange.</summary>
    [Theory]
    [InlineData("AssistantSettingsPane.cs", "StatusColour.SayOrHide(_smallerCaution, sc, StatusKind.Warning);")]
    [InlineData("AssistantSettingsPane.cs", "StatusColour.SayOrHide(_largerCaution, lc, StatusKind.Warning);")]
    [InlineData("AssistantSettingsPane.cs", "StatusColour.SayOrHide(_confirmationCaution,")]
    [InlineData("BackupsSettingsPane.cs", "Glyph = Glyphs.Warning, FontSize = 16, Foreground = StatusColour.Warning(),")]
    [InlineData("BackupsSettingsPane.cs", "TextWrapping = TextWrapping.Wrap, Foreground = StatusColour.Warning(), MaxWidth")]
    [InlineData("CourseSettingsView.xaml.cs", "StatusColour.Say(slot, warning, StatusKind.Warning);")]
    [InlineData("CourseSettingsView.xaml.cs", "UnitWordRenameWording.InterruptedRename(oldWord, interruptedTarget), StatusKind.Warning);")]
    [InlineData("CoverageTabView.cs", "Foreground = StatusColour.Warning(),")]
    [InlineData("DeployTokenRows.cs", "_panel.NeedsAttention(now, TimeZoneInfo.Local) ? StatusKind.Warning : null);")]
    [InlineData("FormBuilders.cs", "StatusColour.Say(caption, text, StatusKind.Warning);")]
    [InlineData("NewCourseDialog.cs", "StatusColour.SayOrHide(_gradeWarningSlot, warning, StatusKind.Warning);")]
    [InlineData("PlanShareBarView.cs", "Glyph = Glyphs.Warning, FontSize = 14, IsTextScaleFactorEnabled = false, Foreground = StatusColour.Warning() }")]
    [InlineData("PlanShareTablesView.cs", "StatusColour.WearOnARow(triangle);")]
    [InlineData("SidebarPane.xaml.cs", "=> StatusColour.WearOnARow((FontIcon)sender);")]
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
    }

    /// <summary>Colour is never the only sign: a caution has its triangle, and a problem beside a row or on a status line the red circle.</summary>
    [Fact]
    public void ACautionHasItsTriangleAndAStatusLineItsCircle()
    {
        string helper = Source("StatusColour.cs");
        Assert.Contains("new Run { Text = Glyphs.Warning,", helper);
        Assert.Contains("AutomationProperties.SetName(line, words);", helper);
        Assert.Contains("place.Children.Add(RefusedEntry.Mark(MarkSize));", helper);
        foreach (var (file, marked) in new[]
        {
            ("AssistantSettingsPane.cs", "StatusColour.WithItsMark(failure)"),
            ("CourseSettingsView.xaml.cs", "StatusColour.WithItsMark(howITeachProblem)"),
            ("CourseSettingsView.xaml.cs", "StatusColour.PutItsMarkBefore(NotWrittenText);"),
            ("SidebarPane.Reference.cs", "StatusColour.WithItsMark(trouble)"),
            ("TaskProgressView.xaml.cs", "StatusColour.PutItsMarkBefore(LaunchProblemText);"),
            ("WorkspacePickerView.xaml.cs", "StatusColour.PutItsMarkBefore(ProblemText);"),
        })
            Assert.Contains(marked, Source(file));
    }

    // ---- Functions ---------------------------------------------------------------------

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
