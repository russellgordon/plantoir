using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Views;

/// <summary>
/// What a full disk stopped, above Copy a Page's Copy and Cancel (ruling
/// 222.1; the mac's <c>CopyPageStoppedView</c>): a table with one row per page,
/// as <see cref="PicturesMissingDialog"/> lists pictures, and under it, in red
/// after the red circle (ruling 282.2), the sentence that says the disk is full. The table shows
/// <see cref="CopyStoppedByAFullDisk.RowsBeforeItScrolls"/> rows and then
/// scrolls inside itself, so the sentence and the buttons stay in sight.
/// With one page there is no table; with nothing to say, nothing is there.
/// </summary>
internal sealed class CopyPageStoppedPanel : StackPanel
{
    // MARK: - Stored properties

    private readonly ListView _rows;
    private readonly Border _table;
    private readonly TextBlock _sentence = RefusedEntry.NewSentence("copyPageProblem");

    /// <summary>Return pressed on the table, which would otherwise keep the key from the dialog's default button.</summary>
    public event Action? ReturnPressed;

    // MARK: - Computed properties

    /// <summary>Whether it says anything now.</summary>
    public bool IsShown => Visibility == Visibility.Visible;

    // MARK: - Initializer

    public CopyPageStoppedPanel()
    {
        Spacing = 10;
        Visibility = Visibility.Collapsed;
        var heading = new TextBlock
        {
            Text = AssistWording.MenuPlanPageColumn,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Padding = new Thickness(PageTableLayout.RowPadding, 6, PageTableLayout.RowPadding, 6),
        };
        AutomationProperties.SetAutomationId(heading, "copyPageStoppedColumn");
        Grid.SetRow(heading, 0);
        _rows = new ListView { SelectionMode = ListViewSelectionMode.None, IsItemClickEnabled = false };
        AutomationProperties.SetAutomationId(_rows, "copyPageStoppedTable");
        AutomationProperties.SetName(_rows, AssistWording.MenuPlanPageColumn);
        Grid.SetRow(_rows, 1);
        _rows.PreviewKeyDown += (_, args) =>
        {
            if (args.Key != Windows.System.VirtualKey.Enter) return;
            args.Handled = true;
            ReturnPressed?.Invoke();
        };

        // Only the rows scroll: the heading is above the list, inside the table's one border.
        var table = new Grid();
        table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        table.Children.Add(heading);
        table.Children.Add(_rows);
        _table = new Border
        {
            Child = table,
            BorderThickness = new Thickness(PageTableLayout.TableBorder),
            CornerRadius = new CornerRadius(4),
        };
        if (Application.Current.Resources.TryGetValue("CardStrokeColorDefaultBrush", out var stroke) && stroke is Brush brush)
            _table.BorderBrush = brush;
        Children.Add(_table);
        Children.Add(StatusColour.WithItsMark(_sentence));

        // Put back on the dialog after "Saving a copy…", the sentence is given
        // its words before it is on the screen: a screen reader hears it as it arrives.
        _sentence.Loaded += (_, _) =>
        {
            if (IsShown) FrameworkElementAutomationPeer.CreatePeerForElement(_sentence)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        };
    }

    // MARK: - Functions

    /// <summary>Says what a full disk stopped; null puts it away.</summary>
    public void Show(CopyStoppedByAFullDisk? stopped)
    {
        IReadOnlyList<string> rows = stopped?.Rows ?? [];
        _rows.Items.Clear();
        for (int position = 0; position < rows.Count; position++) _rows.Items.Add(Row(rows[position], position));
        _rows.MaxHeight = CopyStoppedByAFullDisk.RowsHeight(rows.Count);
        _table.Visibility = rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Visibility = stopped is null ? Visibility.Collapsed : Visibility.Visible;
        RefusedEntry.Say(_sentence, stopped?.Sentence);
    }

    private static ListViewItem Row(string line, int position)
    {
        var cell = new TextBlock
        {
            Text = line,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            VerticalAlignment = VerticalAlignment.Center,
        };
        // A row's tooltip carries its whole text, as the plan table's cells do.
        ToolTipService.SetToolTip(cell, line);
        var row = new ListViewItem
        {
            Content = cell,
            MinHeight = PlanTableLayout.RowPitch,
            Padding = new Thickness(PageTableLayout.RowPadding, 0, PageTableLayout.RowPadding, 0),
        };
        AutomationProperties.SetAutomationId(row, $"copyPageStoppedRow{position}");
        AutomationProperties.SetName(row, line);
        return row;
    }
}
