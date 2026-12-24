using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Models;

namespace Plantoir.Views;

/// <summary>
/// The course page's Planning tab (#801, the mac's <c>PlanningTabView</c>): the
/// course's unit plans, read from <c>courses/&lt;CODE&gt;/.internal/planning</c>,
/// or, while there are none, the empty tab. Which plans are listed and which
/// one is chosen is Core's (<see cref="PlanningTab"/>), every word the
/// contract's (<see cref="PlanningTabWording"/>).
/// </summary>
/// <remarks>
/// <para><b>When it looks again</b> (<c>whenItLooksAgain</c>): when the tab is
/// chosen, when the window comes to the front, when a unit is chosen, and
/// after an Undo. No watcher and no timer.</para>
///
/// <para><b>The list is a drop-down button with a menu</b>, not a ComboBox: a
/// ComboBox says nothing when the entry it already names is chosen again, and
/// choosing an entry always shows it (<c>followsThePage</c>).</para>
/// </remarks>
public sealed class PlanningTabView : UserControl
{
    private readonly Course _course;
    private readonly string _planningFolder;

    /// <summary>This view's own, so that another window's list can never take the tick from this one's.</summary>
    private readonly string _unitGroup = "planningUnits-" + Guid.NewGuid().ToString("N");

    private PlanningTab.Look _look = new(Array.Empty<UnitPlans.Plan>(), Array.Empty<PlanningTab.Choice>());
    private PlanningTab.Choice? _chosen;

    /// <summary>How many looks have begun: only the newest is shown.</summary>
    private int _looks;

    private readonly Grid _bar = new() { Padding = new Thickness(16, 4, 16, 4), ColumnSpacing = 8, Visibility = Visibility.Collapsed };
    private readonly DropDownButton _unitButton = new() { MaxWidth = 460, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _unitTitle = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly MenuFlyout _unitMenu = new() { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft };
    private readonly StackPanel _empty = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        Spacing = 8, MaxWidth = 460, Visibility = Visibility.Collapsed,
    };

    /// <summary>Where the chosen plan's page goes.</summary>
    internal Grid PlanArea { get; } = new() { MinHeight = 0 };

    /// <summary>
    /// Where the bar that shares the plans goes (#824): the tab's last row, as
    /// tall as what is in it, so of no height while it is empty. Not there on
    /// the empty tab, as on the mac.
    /// </summary>
    internal Border ShareBarSlot { get; } = new() { Visibility = Visibility.Collapsed };

    /// <param name="course">The course whose plans these are.</param>
    /// <param name="workingFolder">The working folder, for the share bar.</param>
    public PlanningTabView(Course course, string workingFolder)
    {
        _course = course;
        _planningFolder = UnitPlans.PlanningFolder(course.DirectoryPath);

        BuildTheBar();
        BuildTheEmptyTab();
        AutomationProperties.SetAutomationId(ShareBarSlot, "planningShareBarSlot");

        var rows = new Grid();
        rows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rows.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 0 });
        rows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(PlanArea, 1);
        Grid.SetRow(_empty, 1);
        Grid.SetRow(ShareBarSlot, 2);
        rows.Children.Add(_bar);
        rows.Children.Add(PlanArea);
        rows.Children.Add(_empty);
        rows.Children.Add(ShareBarSlot);
        Content = rows;
    }

    // ---- Building -----------------------------------------------------------

    private void BuildTheBar()
    {
        _bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _bar.BorderBrush = (Brush)Application.Current.Resources["DividerStrokeColorDefaultBrush"];
        _bar.BorderThickness = new Thickness(0, 0, 0, 1);

        var label = new TextBlock { Text = PlanningTabWording.UnitPopup, VerticalAlignment = VerticalAlignment.Center };
        _unitButton.Content = _unitTitle;
        _unitButton.Flyout = _unitMenu;
        AutomationProperties.SetAutomationId(_unitButton, "planningUnitPopup");
        AutomationProperties.SetName(_unitButton, PlanningTabWording.UnitPopup);
        Grid.SetColumn(_unitButton, 1);
        _bar.Children.Add(label);
        _bar.Children.Add(_unitButton);
    }

    /// <summary>Drawn as the window's other empty panes are (<c>MainWindow.EmptyState</c>).</summary>
    private void BuildTheEmptyTab()
    {
        var title = new TextBlock
        {
            Text = PlanningTabWording.EmptyTitle, FontSize = 22, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        AutomationProperties.SetAutomationId(title, "planningEmptyTitle");
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        var description = new TextBlock
        {
            Text = PlanningTabWording.EmptyDescription, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Opacity = 0.7,
        };
        AutomationProperties.SetAutomationId(description, "planningEmptyDescription");
        _empty.Children.Add(title);
        _empty.Children.Add(description);
    }

    // ---- Looking ------------------------------------------------------------

    /// <summary>
    /// Reads the planning folder again and shows what it holds: the unit chosen
    /// while it is still there, otherwise the one the tab starts on. The disk is
    /// read off the window's thread; a look overtaken by a later one is dropped.
    /// </summary>
    internal async void LookAgain()
    {
        int thisLook = ++_looks;
        string planning = _planningFolder, course = _course.DirectoryPath;
        PlanningTab.Look look = await Task.Run(() => PlanningTab.LookIn(planning, course));
        if (thisLook != _looks) return;
        _look = look;
        _chosen = PlanningTab.ChoiceAfterALook(_chosen, look, DateOnly.FromDateTime(DateTime.Now));
        DrawTheList();
        bool hasPlans = look.Choices.Count > 0;
        _bar.Visibility = PlanArea.Visibility = ShareBarSlot.Visibility = hasPlans ? Visibility.Visible : Visibility.Collapsed;
        _empty.Visibility = hasPlans ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>The page that takes this tab's page's place goes on with the unit chosen here.</summary>
    internal void TakeOverFrom(PlanningTabView earlier) => _chosen = earlier._chosen;

    // ---- The list -----------------------------------------------------------

    private void DrawTheList()
    {
        _unitMenu.Items.Clear();
        foreach (PlanningTab.Choice choice in _look.Choices)
        {
            var item = new RadioMenuFlyoutItem
            {
                Text = PlanningTab.TitleFor(choice, _look.Plans), GroupName = _unitGroup, IsChecked = choice == _chosen,
            };
            AutomationProperties.SetAutomationId(item, "planningUnit-" + choice.Written);
            item.Click += (_, _) => Choose(choice);
            _unitMenu.Items.Add(item);
        }
        string title = _chosen is null ? "" : PlanningTab.TitleFor(_chosen, _look.Plans);
        _unitTitle.Text = title;
        AutomationProperties.SetItemStatus(_unitButton, title);
    }

    private void Choose(PlanningTab.Choice choice)
    {
        _chosen = choice;
        LookAgain();
    }
}
