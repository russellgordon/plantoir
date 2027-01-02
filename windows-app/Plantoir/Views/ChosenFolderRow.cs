using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Models;

namespace Plantoir.Views;

/// <summary>
/// A folder a course remembers: its trail, Choose… beside it, and what is said
/// under it; never a text box. A course's deploy folders (#986) and the folder
/// for its materials (#1257) are both this one (the mac's <c>ChosenFolderRow</c>).
/// </summary>
internal sealed class ChosenFolderRow
{
    private readonly FolderTrail _trail;
    private readonly TextBlock _line;
    private readonly TextBlock? _caption;
    private readonly Button _choose;

    public ChosenFolderRow(Panel into, string label, string trailId, string chooseId, string lineId, Action choose, string? caption)
    {
        var row = new Grid { ColumnSpacing = 8 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _trail = new FolderTrail { Identifier = trailId, SpokenName = label, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(_trail);
        _choose = new Button { Content = "Choose…" };
        AutomationProperties.SetAutomationId(_choose, chooseId);
        _choose.Click += (_, _) => choose();
        Grid.SetColumn(_choose, 1);
        row.Children.Add(_choose);
        into.Children.Add(FormBuilders.LabeledRow(label, row));
        // Plain text, neither coloured nor with a symbol (deployFolderRow.howToRead).
        _line = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        AutomationProperties.SetAutomationId(_line, lineId);
        into.Children.Add(_line);
        if (caption is null) return;
        _caption = FormBuilders.ExampleCaption(caption);
        into.Children.Add(_caption);
    }

    /// <summary>Whether Choose… can be pressed.</summary>
    public bool CanChoose
    {
        get => _choose.IsEnabled;
        set => _choose.IsEnabled = value;
    }

    public void LookAgain() => _trail.LookAgain();

    public void Show(DeployFolderRow row)
    {
        bool drawn = row.Shown != DeployFolderRow.Trail.None;
        _trail.Visibility = drawn ? Visibility.Visible : Visibility.Collapsed;
        if (drawn) _trail.Show(row.Path, lastIsQuestioned: row.Shown == DeployFolderRow.Trail.Questioned);
        _line.Text = row.Line ?? "";
        _line.Visibility = row.Line is null ? Visibility.Collapsed : Visibility.Visible;
        if (_caption is not null) _caption.Visibility = row.Line is null ? Visibility.Visible : Visibility.Collapsed;
    }
}
