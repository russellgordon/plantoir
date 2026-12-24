using System.Xml.Linq;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// The course page's Settings | Planning tabs (#801), read from the source: no
/// unit test can mount the page. What the window does is
/// <c>PlanningTabUiTests</c>; which plans are listed is <see cref="PlanningTabTests"/>.
/// </summary>
public class CoursePageTabsTests
{
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static string Source(string file) =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", file)).Replace("\r\n", "\n");

    private static string Tabs => Source("CourseSettingsView.Planning.cs");

    private static string Page => Source("CourseSettingsView.xaml.cs");

    private static string Planning => Source("PlanningTabView.cs");

    private static XElement Named(string name) =>
        XDocument.Parse(Source("CourseSettingsView.xaml")).Descendants().Single(e => (string?)e.Attribute(X + "Name") == name);

    /// <summary>Everything a teacher used to see under the header is inside the settings' own area, in the order it was, and nothing else is.</summary>
    [Fact]
    public void SettingsHoldsEverythingThePageShowed()
    {
        Assert.Equal(new[] { "FolderNotice", "FormScroll", "Strip", "NotWritten" },
                     Named("SettingsArea").Elements().Select(e => (string?)e.Attribute(X + "Name")).OfType<string>());
        Assert.Equal(new[] { "0", "1", "2", "3" },
                     Named("SettingsArea").Elements().Where(e => e.Attribute(X + "Name") is not null).Select(e => (string?)e.Attribute("Grid.Row")));
        Assert.Equal("SettingsArea", (string?)Assert.Single(Named("TabArea").Elements()).Attribute(X + "Name"));
        // The header is the page's, on both tabs.
        Assert.DoesNotContain(Named("TabArea").Descendants(), e => (string?)e.Attribute(X + "Name") is "HeaderCode" or "HeaderName" or "ObsidianButton");
    }

    /// <summary>The section page's bar, not there until an assistant is, opening on Settings; its words are the contract's.</summary>
    [Fact]
    public void TheBarIsASelectorBarThatOpensOnSettings()
    {
        var bar = Named("CourseTabs");
        Assert.Equal("SelectorBar", bar.Name.LocalName);
        Assert.Equal("Collapsed", (string?)bar.Attribute("Visibility"));
        Assert.Equal(new[] { "SettingsTabItem", "PlanningTabItem" }, bar.Elements().Select(e => (string?)e.Attribute(X + "Name")));
        Assert.Equal("True", (string?)Named("SettingsTabItem").Attribute("IsSelected"));
        Assert.Null(Named("PlanningTabItem").Attribute("IsSelected"));
        Assert.All(bar.Elements(), item => Assert.Null(item.Attribute("Text")));
        Assert.Contains("SettingsTabItem.Text = PlanningTabWording.TabSettings;", Tabs);
        Assert.Contains("PlanningTabItem.Text = PlanningTabWording.TabPlanning;", Tabs);
    }

    /// <summary><c>tabCases</c> through the one rule; absent, never disabled; asked again when what is installed changes.</summary>
    [Fact]
    public void TheBarFollowsTheContractsRule()
    {
        Assert.Contains("PlanningTab.IsShown(OutsideAssistantPresence.ClaudeIsInstalled, OutsideAssistantPresence.CodexIsInstalled,", Tabs);
        Assert.Contains("ReferenceCourse.IsKeptForReference(_course));", Tabs);
        Assert.Contains("OutsideAssistantPresence.Changed += AssistantsChanged;", Tabs);
        Assert.Contains("OutsideAssistantPresence.Changed -= AssistantsChanged;", Tabs);
        Assert.Contains("_window.Activated -= LookAgainAsTheWindowComesBack;", Tabs);
        Assert.Contains("FollowWhatThePlanningTabNeeds(true);", Page);
        int letGo = Page.IndexOf("internal void LetGo()", StringComparison.Ordinal);
        Assert.True(letGo > 0 && Page.IndexOf("FollowWhatThePlanningTabNeeds(false);", letGo, StringComparison.Ordinal) > letGo);
        Assert.DoesNotContain("PlanningTabItem.IsEnabled", Tabs);
    }

    /// <summary>The keyboard is on the tab before the settings are collapsed, so a box being typed in is left and written.</summary>
    [Fact]
    public void TheKeyboardLeavesSettingsBeforeTheyGo()
    {
        int focus = Tabs.IndexOf("PlanningTabItem.Focus(FocusState.Programmatic);", StringComparison.Ordinal);
        int gone = Tabs.IndexOf("SettingsArea.Visibility = Visibility.Collapsed;", StringComparison.Ordinal);
        Assert.True(focus > 0 && gone > focus);
    }

    /// <summary>What an Undo shows: a page made anew keeps the tab and the unit, and either way the plans are looked at again.</summary>
    [Fact]
    public void AnUndoKeepsTheTabAndLooksAgain()
    {
        Assert.Contains("        _autosave.SettingsWereReadAgain();\n        LookAtThePlansAgain();\n", Page);
        Assert.Contains("        TakeOverThePlanningTab(earlier);\n", Page);
        Assert.Contains("tab.TakeOverFrom(before);", Tabs);
        Assert.Contains("internal void TakeOverFrom(PlanningTabView earlier) => _chosen = earlier._chosen;", Planning);
    }

    /// <summary>The list is Core's, off the window's thread; its words and the empty tab's are the contract's.</summary>
    [Fact]
    public void ThePlanningTabShowsWhatCoreReads()
    {
        Assert.Contains("await Task.Run(() => PlanningTab.LookIn(planning, course));", Planning);
        Assert.Contains("if (thisLook != _looks) return;", Planning);
        Assert.Contains("PlanningTab.ChoiceAfterALook(_chosen, look, DateOnly.FromDateTime(DateTime.Now));", Planning);
        Assert.Contains("foreach (PlanningTab.Choice choice in _look.Choices)", Planning);
        Assert.Contains("PlanningTab.TitleFor(choice, _look.Plans)", Planning);
        Assert.Contains("Text = PlanningTabWording.EmptyTitle", Planning);
        Assert.Contains("Text = PlanningTabWording.EmptyDescription", Planning);
        // Two windows' lists never share a group, so neither takes the other's tick.
        Assert.Contains("\"planningUnits-\" + Guid.NewGuid()", Planning);
        Assert.DoesNotContain("DispatcherTimer", Planning);
        Assert.DoesNotContain("FileSystemWatcher", Planning);
    }

    /// <summary>#824's bar has its row: the last, as tall as what is in it, and gone with the list on the empty tab.</summary>
    [Fact]
    public void TheShareBarHasItsPlace()
    {
        Assert.Contains("internal Border ShareBarSlot { get; }", Planning);
        Assert.Contains("public PlanningTabView(Course course, string workingFolder)", Planning);
        Assert.Contains("Grid.SetRow(ShareBarSlot, 2);", Planning);
        Assert.Contains("_bar.Visibility = PlanArea.Visibility = ShareBarSlot.Visibility = hasPlans", Planning);
    }
}
