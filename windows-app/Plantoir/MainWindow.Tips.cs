using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Models;
using Plantoir.Views;

namespace Plantoir;

/// <summary>
/// This window's tips (#851): where each points, and what draws them
/// (<see cref="WindowTips"/>).
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>The menu item the tip about Revise With names. Windows has none until #903.</summary>
    internal const string SetUpAnAssistantTitle = "Set Up an Assistant…";

    private WindowTips? _tips;

    private void AttachTheTips() => _tips = new WindowTips(this, Root, TipPlaces, () => Workspace.WorkspacePath);

    /// <summary>Something a tip may point at changed: look once, when the window has been laid out.</summary>
    internal void LookAtTheTipsSoon() => _tips?.LookSoon();

    /// <summary>A page was made anew with <paramref name="now"/> where <paramref name="before"/> was: a tip there stays.</summary>
    internal void TheTipsPlaceIsNow(Control before, Control now) => _tips?.ThePlaceIsNow(before, now);

    /// <summary>Every tip's place in this window, on the screen or not.</summary>
    private IReadOnlyList<TipPlace> TipPlaces()
    {
        // The picker, and a folder still opening, have none: the first place to stand would take the day's tip.
        if (Workspace.State != WorkspaceState.Ready) return [];
        var places = new List<TipPlace>();
        places.AddRange(Sidebar.TipPlaces());
        if (DetailHost.Content is CourseSettingsView course) places.AddRange(course.TipPlaces());
        if (DetailHost.Content is SectionDetailView section) places.AddRange(section.TipPlaces());
        places.Add(TipPlace.At("findAnswersInHelp", HelpMenu));
        // The assistants under Revise With are dimmed until a section is selected.
        places.Add(TipPlace.At("revisePagesWithAnAssistant", SectionMenu,
                               stands: Workspace.Selection is SidebarSelection.SectionItem,
                               canBeUsed: TheMenuOffersToSetUpAnAssistant));
        return places;
    }

    /// <summary>
    /// Whether Section ▸ Revise With holds the item the tip names. #903 adds it
    /// in <see cref="AddReviseWith"/>, and the tip then comes in its turn with
    /// nothing changed here.
    /// </summary>
    private bool TheMenuOffersToSetUpAnAssistant =>
        SectionMenu.Items.OfType<MenuFlyoutSubItem>()
            .Where(sub => AutomationProperties.GetAutomationId(sub) == "sectionReviseWith")
            .SelectMany(sub => sub.Items.OfType<MenuFlyoutItem>())
            .Any(item => item.Text == SetUpAnAssistantTitle);

    /// <summary>Help ▸ Show Tips Again (#851): a tip whose place is ready comes at once.</summary>
    private void ShowTipsAgain() => _ = App.Tips.ShowTipsAgainAsync();
}
