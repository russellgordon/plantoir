using System.Text.RegularExpressions;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #1154: every box that refuses what was typed in it wears the one mark
/// (<c>shared-rules.json</c> → <c>savingSettings.refusedEntry</c>), and it is
/// drawn in one place. That it is really there, and clear of what is typed, is
/// <c>RefusedEntryUiTests</c>'.
/// </summary>
public sealed class RefusedEntryTests
{
    /// <summary>Each box the contract names, and the line of this app that puts it in the mark.</summary>
    private static readonly IReadOnlyDictionary<string, (string File, string Marked)> Boxes =
        new Dictionary<string, (string, string)>(StringComparer.Ordinal)
        {
            ["Course Settings: Success criteria headings"] = ("MyProgressSettingsView.cs", "new RefusedEntry(box, sentenceId: null)"),
            ["Course Settings: a section's custom domain"] = ("CourseSettingsView.xaml.cs", "new RefusedEntry(domainBox, fieldId + \"-problem\")"),
            ["Course Settings: a folder's new name"] = ("CourseSettingsView.xaml.cs", "new RefusedEntry(field, \"renameProblem\")"),
            ["Course Settings: the new word for a unit"] = ("CourseSettingsView.xaml.cs", "new RefusedEntry(field, \"renameUnitWordProblem\")"),
            ["Roll Over: the short word for a new address"] = ("SectionVerbDialog.cs", "new RefusedEntry(box, \"rollOverAddressWordUsed\")"),
            ["Roll Over: the changed custom domain"] = ("SectionVerbDialog.cs", "new RefusedEntry(box, \"rollOverDomainNotPossible\")"),
            ["New Course: course code"] = ("NewCourseDialog.cs", "new RefusedEntry(_codeBox, \"newCourseCodeWarning\")"),
            ["New Course: timetable section numbers"] = ("NewCourseDialog.cs", "new RefusedEntry(_sectionsBox, \"newCourseSectionsProblem\")"),
            ["New Course: the word for a unit, or a club's page word"] = ("NewCourseDialog.cs", "new RefusedEntry(_unitWordBox, \"newCourseUnitWordProblem\")"),
            ["New Course: a club's folder for its pages"] = ("NewCourseDialog.cs", "new RefusedEntry(_classFolderBox, \"clubClassFolderProblem\")"),
            ["Sidebar: renaming a course"] = ("SidebarPane.xaml.cs", "new RefusedEntry(codeBox, \"renameCourseProblem\")"),
            ["Add Section: section number"] = ("AddSectionDialog.cs", "new RefusedEntry(_numberBox, sentenceId: null)"),
            ["Keep a Copy for Reference: folder name"] = ("SidebarPane.Reference.cs", "new RefusedEntry(nameBox, \"keepACopyNameProblem\")"),
            ["A group of reference courses: its name"] = ("SidebarPane.ReferenceGroups.cs", "new RefusedEntry(name, \"referenceGroupNameProblem\")"),
            ["Settings, Deploying: Cloudflare Account ID"] = ("DeployingSettingsPane.cs", "new RefusedEntry(_field, \"cloudflareAccountProblem\")"),
            ["Pasting a token, and the other answers that sheet asks for"] = ("DeployTokenRows.cs", "new RefusedEntry(box, null)"),
        };

    private static string ViewsFolder => Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views");

    private static string Source(string file) => File.ReadAllText(Path.Combine(ViewsFolder, file));

    [Fact]
    public void EveryBoxTheContractNamesWearsTheOneMark()
    {
        List<string> named = ContractLoader.LoadJson("shared-rules.json")["savingSettings"]!["refusedEntry"]!["boxes"]!.AsArray()
            .Select(box => box!.ToString()).ToList();
        var held = NamedGapLedger.GapsIn(NamedGapLedger.BoxesThatRefuse, named, Boxes.Keys);
        Assert.Equal(named.Except(held).Order(StringComparer.Ordinal), Boxes.Keys.Order(StringComparer.Ordinal));
        foreach (var (box, (file, marked)) in Boxes)
            Assert.True(Source(file).Contains(marked, StringComparison.Ordinal), $"{box}: {file} does not have {marked}");
    }

    /// <summary>One piece of code for the mark: no other view draws it, and each box in it is told what to show.</summary>
    [Fact]
    public void TheMarkIsDrawnInOnePlaceAndEveryBoxIsToldWhatToShow()
    {
        foreach (string path in Directory.GetFiles(ViewsFolder, "*.cs"))
        {
            string name = Path.GetFileName(path), source = File.ReadAllText(path);
            if (name != "RefusedEntry.cs") Assert.False(source.Contains("ExclamationGlyph") || source.Contains("\\uF13C"), $"{name} draws the mark itself");
        }
        foreach (string told in new[] { "_codeEntry.Show(problem);", "_sectionsEntry.Show(problem);", "_unitWordEntry.Show(ClassPageTerm.Problem(typed));", "_classFolderEntry.Show(ClubClassFolderProblem());" })
            Assert.Contains(told, Source("NewCourseDialog.cs"));
        Assert.Contains("_entry.Show(DeployingSettings.Problem(_field.Text, editHasEnded))", Source("DeployingSettingsPane.cs"));
        Assert.Contains("_numberEntry.Show(refused);", Source("AddSectionDialog.cs"));
        // An emptied number box is the contract's "" (entryProblems), never "0".
        Assert.Contains("string entry = double.IsNaN(_numberBox.Value) ? \"\" : CurrentValue.ToString();", Source("AddSectionDialog.cs"));
        Assert.Contains("domainEntry.Show(isMarked ? AssistWording.RollOverDomainNotPossible : null);", Source("SectionVerbDialog.cs"));
        Assert.Contains("wordEntry.Show(question.IsUsed ? AssistWording.MenuRollOverWordUsed : null);", Source("SectionVerbDialog.cs"));
        Assert.Contains("entry.Show(problem);", Source("SidebarPane.xaml.cs"));
        Assert.Contains("nameEntry.Show(refused);", Source("SidebarPane.Reference.cs"));
        Assert.Contains("nameEntry.Show(found is null", Source("SidebarPane.ReferenceGroups.cs"));
        Assert.Contains("entry.Show(why);", Source("CourseSettingsView.xaml.cs"));
        Assert.Contains("entry.Show(SpecialFolderRenamer.Problem(", Source("CourseSettingsView.xaml.cs"));
    }

    /// <summary>
    /// Ruling 222.8: a task's outcome that went wrong wears the mark a refused
    /// box wears, in a section's window, and no plain cross in red. A cancelled
    /// task is no problem and keeps its own cross. In a dialog the outcome has
    /// no mark: <see cref="AnOutcomeInADialogHasNoMark"/>.
    /// </summary>
    [Fact]
    public void AnOutcomeThatWentWrongWearsTheSameMark()
    {
        string panel = Source("TaskProgressView.xaml.cs"), share = Source("PlanShareDialog.cs");
        // Made afresh at each outcome, so its colours are the theme's of that moment, and made nowhere else.
        Assert.Matches(@"private void OutcomeWentWrong\(string label, string\? detail\)\s*\{[^}]*OutcomeMark\.Children\.Clear\(\);\s*OutcomeMark\.Children\.Add\(RefusedEntry\.Mark\(OutcomeIcon\.FontSize\)\);\s*OutcomeMark\.Visibility = Visibility\.Visible;", panel);
        Assert.Equal(1, panel.Split("RefusedEntry.Mark(").Length - 1);
        Assert.Contains("OutcomeWentWrong(\"Some destinations failed\",", panel);
        Assert.Equal(2, panel.Split("OutcomeWentWrong(\"Something went wrong\", _runner.FailureExplanation);").Length - 1);
        // The mark goes wherever the glyph is put away or changed, and with it for the message that Cloudflare has no room (#723): four places.
        Assert.Equal(4, panel.Split("OutcomeMark.Visibility = Visibility.Collapsed;").Length - 1);
        Assert.DoesNotContain("Glyphs.Cancel, Critical", panel);
        Assert.DoesNotContain("Glyphs.Cancel", share);
        Assert.Equal(2, panel.Split("Outcome(\"Cancelled\", Glyphs.Cancel, Primary,").Length - 1);
        string notMarked = ContractLoader.LoadJson("shared-rules.json")["savingSettings"]!["refusedEntry"]!["notMarked"]!.ToString();
        Assert.Contains("On Windows a status line has the same circle (ruling 222.8)", notMarked);
    }

    /// <summary>
    /// Ruling 273.1: the line that says a finished dialog failed is the words
    /// alone. New Course's dialog shows the same panel as a section's window, so
    /// it tells the panel that it is in a dialog; the window does not.
    /// </summary>
    [Fact]
    public void AnOutcomeInADialogHasNoMark()
    {
        string panel = Source("TaskProgressView.xaml.cs");
        // One that could not start has only its sentence, and that loses its mark too.
        Assert.Contains("if (value) StatusColour.TakeItsMarkFrom(LaunchProblemRow);", panel);
        string colours = Source("StatusColour.cs");
        Assert.Contains("row.Children.Insert(0, mark);", colours);
        Assert.Matches(@"public static void TakeItsMarkFrom\(Grid row\)\s*\{\s*row\.Children\.RemoveAt\(0\);[^\n]*\s*row\.ColumnSpacing = 0;", colours);
        // The glyph is put away in both; only a window goes on to draw the mark.
        Assert.Matches(@"private void OutcomeWentWrong\(string label, string\? detail\)\s*\{\s*Outcome\(label, """", Critical, detail\);\s*OutcomeIcon\.Visibility = Visibility\.Collapsed;\s*if \(IsInADialog\) return;[^\n]*\s*OutcomeMark\.Children\.Clear\(\);", panel);
        Assert.Contains("private readonly TaskProgressView _progress = new() { IsInADialog = true };", Source("NewCourseDialog.cs"));
        // Every place that makes the panel, told or not: a new one is looked at, then added here.
        string app = Path.GetDirectoryName(ViewsFolder)!;
        var makesOne = new Regex(@"\bnew\s+(Views\.)?TaskProgressView\b|\bTaskProgressView\??\s+\w+\s*=\s*new\b|<\w+:TaskProgressView\b");
        var makers = new List<string>();
        foreach (string path in Directory.EnumerateFiles(app, "*.*", SearchOption.AllDirectories))
        {
            string file = Path.GetRelativePath(app, path).Replace('\\', '/');
            if (file.StartsWith("bin/", StringComparison.Ordinal) || file.StartsWith("obj/", StringComparison.Ordinal)) continue;
            if (!file.EndsWith(".cs", StringComparison.Ordinal) && !file.EndsWith(".xaml", StringComparison.Ordinal)) continue;
            string source = File.ReadAllText(path);
            bool isTold = source.Contains("IsInADialog = true", StringComparison.Ordinal) || source.Contains("IsInADialog=\"", StringComparison.Ordinal);
            int count = makesOne.Matches(source).Count;
            if (count > 0 || isTold) makers.Add($"{file}: {count}{(isTold ? ", in a dialog" : "")}");
        }
        Assert.Equal(new[] { "Services/MarketingShotCapturer.cs: 1", "Views/NewCourseDialog.cs: 1, in a dialog", "Views/SectionDetailView.xaml: 1" },
            makers.Order(StringComparer.Ordinal));
        // The unit plans' dialog.
        Assert.DoesNotContain("RefusedEntry.Mark(", Source("PlanShareDialog.cs"));
        string notMarked = ContractLoader.LoadJson("shared-rules.json")["savingSettings"]!["refusedEntry"]!["notMarked"]!.ToString();
        Assert.Contains("has NO sign before it, on both computers (ruling 273.1, which changes 221.16 and 222.8 for that line)", notMarked);
    }

    /// <summary>
    /// In High Contrast the red of a problem and the inverse text colour are
    /// one colour, so a mark in those two is a plain disc. InfoBar's own two
    /// for its error sign differ in every theme.
    /// </summary>
    [Fact]
    public void TheMarkIsInInfoBarsOwnTwoColours()
    {
        string source = Source("RefusedEntry.cs");
        Assert.Contains("const string circleColour = \"InfoBarErrorSeverityIconBackground\";", source);
        Assert.Contains("const string exclamationColour = \"InfoBarErrorSeverityIconForeground\";", source);
        Assert.Contains("Glyph(CircleGlyph, circleColour, size)", source);
        Assert.Contains("Glyph(ExclamationGlyph, exclamationColour, size)", source);
        Assert.DoesNotContain("TextFillColorInverseBrush", source);
    }

    /// <summary>
    /// A custom domain half typed when another app comes to the front is not
    /// marked: its edit has not ended (<c>customDomainAtTheEndOfAnEdit</c>).
    /// In the real window: <c>ADomainThatCannotBeAnAddressIsNeverWrittenHoweverTheEditEnds</c>.
    /// </summary>
    [Fact]
    public void AnotherAppInFrontMarksNoHalfTypedDomain() =>
        Assert.Contains("if (!GoesOnBeingTypedIn(box)) EndTheDomainsEdit(domain);", Source("CourseSettingsView.xaml.cs"));

    /// <summary>The Account ID's box has no least width: in a narrow Settings its end, where the mark is, was cut off.</summary>
    [Fact]
    public void TheAccountIdsBoxIsNeverWiderThanItsPane()
    {
        string source = Source("DeployingSettingsPane.cs");
        Assert.DoesNotContain("MinWidth", source);
        Assert.Contains("_entry.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = 420 });", source);
    }

    /// <summary>The sentence is announced and is the box's help text; the sign is not read.</summary>
    [Fact]
    public void AScreenReaderHearsTheSentenceAndNotTheSign()
    {
        string source = Source("RefusedEntry.cs");
        Assert.Contains("AutomationProperties.SetHelpText(Box, problem ?? \"\");", source);
        Assert.Contains("RaiseAutomationEvent(AutomationEvents.LiveRegionChanged)", source);
        Assert.Contains("AutomationProperties.SetAccessibilityView(drawn, AccessibilityView.Raw);", source);
        Assert.Contains("AutomationProperties.SetHelpText(_typedIn, Problem ?? \"\");", source);
    }

    /// <summary>
    /// A box refused before it is on the screen: its spacing is left alone
    /// until its parts are found, taken once however often it is looked at
    /// again while marked, and given back when the entry is put right.
    /// </summary>
    [Fact]
    public void TheBoxsOwnSpacingIsTakenOnceAndComesBack()
    {
        var room = new RoomForTheMark(22);
        Assert.Null(room.Wanted(isMarked: true));
        Assert.Null(room.Wanted(isMarked: false));
        room.PartsWereFound(6);
        for (int time = 0; time < 3; time++)
        {
            Assert.Equal(28, room.Wanted(isMarked: true));
            room.PartsWereFound(28);
        }
        Assert.Equal(6, room.Wanted(isMarked: false));
    }
}
