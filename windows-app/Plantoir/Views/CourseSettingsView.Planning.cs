using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Services;

namespace Plantoir.Views;

/// <summary>
/// The course page's two tabs, Settings and Planning (#801, the mac's
/// <c>CourseDetailView</c>): <c>shared-rules.json</c> →
/// <c>unitPlanning.tab</c>.
/// </summary>
/// <remarks>
/// <para><b>Only the chosen tab is drawn.</b> The other is collapsed, and WinUI
/// gives a collapsed element neither the keyboard nor a place in the Tab
/// order. The keyboard is moved to the tab before the settings are collapsed,
/// so a box being typed in is LEFT, and what was typed is written as any
/// finished change is (#986).</para>
///
/// <para>Every course's page opens on Settings. The tab and the page of the plan
/// last as long as the page does, and pass to the page that takes its place
/// after an Undo (<see cref="TakeOverFrom"/>).</para>
/// </remarks>
public sealed partial class CourseSettingsView
{
    /// <summary>The Planning tab, made the first time it is chosen and kept for the life of this page.</summary>
    private PlanningTabView? _planning;

    private bool _followsWhatThePlanningTabNeeds;

    private bool PlanningIsShowing => _planning is { Visibility: Visibility.Visible };

    private void NameTheTabs()
    {
        SettingsTabItem.Text = PlanningTabWording.TabSettings;
        PlanningTabItem.Text = PlanningTabWording.TabPlanning;
        // The bar is named by the page it switches, in words already on the screen, as on the mac (#993).
        AutomationProperties.SetName(CourseTabs, ReferenceCourse.ShownCode(_course));
        ShowOrHideTheTabs();
    }

    /// <summary>Whether an assistant is installed, and the window coming to the front. Safe twice.</summary>
    private void FollowWhatThePlanningTabNeeds(bool follow)
    {
        if (follow == _followsWhatThePlanningTabNeeds) return;
        _followsWhatThePlanningTabNeeds = follow;
        if (follow)
        {
            OutsideAssistantPresence.Changed += AssistantsChanged;
            _window.Activated += LookAgainAsTheWindowComesBack;
            ShowOrHideTheTabs();   // what was found before this page listened
        }
        else
        {
            OutsideAssistantPresence.Changed -= AssistantsChanged;
            _window.Activated -= LookAgainAsTheWindowComesBack;
            _planning?.LetGo();
        }
    }

    /// <summary>Raised on the thread that looked for the assistants.</summary>
    private void AssistantsChanged() => DispatcherQueue?.TryEnqueue(ShowOrHideTheTabs);

    /// <summary><c>tabCases</c>: absent, never disabled. A tab chosen and then taken away shows Settings.</summary>
    private void ShowOrHideTheTabs()
    {
        bool shown = PlanningTab.IsShown(OutsideAssistantPresence.ClaudeIsInstalled, OutsideAssistantPresence.CodexIsInstalled,
                                         OutsideAssistantPresence.CopilotIsInstalled,
                                         ReferenceCourse.IsKeptForReference(_course));
        CourseTabs.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        if (!shown && PlanningIsShowing) SettingsTabItem.IsSelected = true;
        _planning?.ShowTheDoors();
        _window.LookAtTheTipsSoon();
    }

    /// <summary>
    /// A click, the arrow keys on the bar, or a tab chosen in code: the
    /// keyboard stays on the bar. Between one tab and the next the bar may
    /// have none chosen, which shows nothing else.
    /// </summary>
    private void CourseTabs_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (sender.SelectedItem is { } chosen) ShowTheTab(planning: ReferenceEquals(chosen, PlanningTabItem));
    }

    /// <summary>
    /// Where this page's tips point (#851): the Planning tab, absent with no
    /// outside assistant installed, and Language and region for a French course
    /// (#1194), under the Settings tab.
    /// </summary>
    internal IEnumerable<TipPlace> TipPlaces()
    {
        yield return TipPlace.At("planYourUnits", PlanningTabItem);
        if (_localeBox is not { } localeBox) yield break;
        SubjectTipSelection selected = PlanningIsShowing ? SubjectTipSelection.CoursePlanning : SubjectTipSelection.CourseSettings;
        var course = SubjectTips.PlaceOf(_course, selected, FolderActions.ObsidianIsInstalled);
        foreach (TipPlace place in TipPlace.OfTheSubject(course, localeBox)) yield return place;
    }

    private void ShowTheTab(bool planning)
    {
        if (planning == PlanningIsShowing) return;
        if (!planning)
        {
            SettingsTabItem.Focus(FocusState.Programmatic);
            _planning!.Visibility = Visibility.Collapsed;
            SettingsArea.Visibility = Visibility.Visible;
            return;
        }
        if (ThePlanningTab() is not { } tab) return;
        App.Tips.Used("planYourUnits");
        PlanningTabItem.Focus(FocusState.Programmatic);
        SettingsArea.Visibility = Visibility.Collapsed;
        tab.Visibility = Visibility.Visible;
        tab.Appear();
    }

    private PlanningTabView? ThePlanningTab()
    {
        if (_planning is not null) return _planning;
        if (_window.Workspace.WorkspacePath is not { } folder) return null;
        _planning = new PlanningTabView(_course, folder) { Visibility = Visibility.Collapsed };
        AutomationProperties.SetAutomationId(_planning, "planningTab");
        TabArea.Children.Add(_planning);
        return _planning;
    }

    /// <summary>The teacher comes back from the terminal where an assistant was building the plan (<c>whenItLooksAgain</c>).</summary>
    private void LookAgainAsTheWindowComesBack(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState != WindowActivationState.Deactivated) LookAtThePlansAgain();
    }

    private void LookAtThePlansAgain()
    {
        if (PlanningIsShowing && !TheFolderIsAway) _planning!.LookAgain();
    }

    /// <summary>This page took the place of <paramref name="earlier"/>: its Planning tab goes on where it was.</summary>
    private void TakeOverThePlanningTab(CourseSettingsView earlier)
    {
        if (earlier._planning is not { } before || ThePlanningTab() is not { } tab) return;
        bool goesOn = earlier.PlanningIsShowing && CourseTabs.Visibility == Visibility.Visible;
        tab.TakeOverFrom(before, goesOn);
        if (!goesOn) return;
        // Settings first: with both marked, the bar tells of Settings and then
        // of Planning once it is laid out, and the tab would appear twice.
        SettingsTabItem.IsSelected = false;
        PlanningTabItem.IsSelected = true;
        // This page is not in the window yet, so the bar may tell of its choice only later.
        ShowTheTab(planning: true);
    }
}
