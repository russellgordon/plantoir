using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Assist;

namespace Plantoir.Views;

/// <summary>
/// A list of names in a message, the house's one table for it (ruling 190):
/// a name to a row, with one column, or two where each has something said of it
/// (ruling 224.1), or as many as the caller gives widths for. Read only, unless
/// one row is to be chosen (#723). The headings are above the list, inside the one
/// border, so only the rows scroll. <see cref="PageTableLayout.MostListRows"/>
/// rows and part of the next show, then it scrolls. The look is the plan
/// table's (<see cref="SectionVerbDialog"/>).
/// </summary>
internal sealed class PageListTable
{
    // MARK: - Stored properties

    /// <summary>The whole table, for the dialog's content.</summary>
    internal Border Table { get; }

    /// <summary>The rows, which scroll.</summary>
    internal ListView List { get; }

    /// <summary>The headings, which do not.</summary>
    internal Grid Heading { get; }

    // MARK: - Initializer

    /// <param name="identifier">What the automation ids begin with: Column (and Column2), Table, and Row0 onward.</param>
    /// <param name="headings">One or two, or as many as there are <paramref name="widths"/>.</param>
    /// <param name="rows">Each row's cells, as many as there are headings. A row is known by its place, never by its name.</param>
    /// <param name="widths">Each column's width, when it is not the list of names'.</param>
    /// <param name="oneIsChosen">One row can be chosen; none is at first.</param>
    internal PageListTable(string identifier, IReadOnlyList<string> headings, IReadOnlyList<IReadOnlyList<string>> rows,
                           IReadOnlyList<GridLength>? widths = null, bool oneIsChosen = false)
    {
        Heading = Columns(headings.Count, widths);
        Heading.Padding = new Thickness(PageTableLayout.RowPadding, 6, PageTableLayout.RowPadding, 6);
        for (int column = 0; column < headings.Count; column++)
        {
            var heading = new TextBlock { Text = headings[column], FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
            AutomationProperties.SetAutomationId(heading, identifier + (column == 0 ? "Column" : $"Column{column + 1}"));
            Grid.SetColumn(heading, column);
            Heading.Children.Add(heading);
        }
        Grid.SetRow(Heading, 0);

        List = new ListView
        {
            SelectionMode = oneIsChosen ? ListViewSelectionMode.Single : ListViewSelectionMode.None,
            IsItemClickEnabled = false,
            MaxHeight = PageTableLayout.MostListHeight,
        };
        Grid.SetRow(List, 1);
        AutomationProperties.SetAutomationId(List, identifier + "Table");
        AutomationProperties.SetName(List, string.Join(", ", headings));

        for (int position = 0; position < rows.Count; position++)
        {
            var cells = Columns(headings.Count, widths);
            for (int column = 0; column < headings.Count; column++)
            {
                var cell = new TextBlock
                {
                    Text = rows[position][column],
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    TextWrapping = TextWrapping.NoWrap,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                // A cell's tooltip carries its whole text, as the plan table's do.
                ToolTipService.SetToolTip(cell, rows[position][column]);
                Grid.SetColumn(cell, column);
                cells.Children.Add(cell);
            }
            var row = new ListViewItem
            {
                Content = cells,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                MinHeight = PlanTableLayout.RowPitch,
                Padding = new Thickness(PageTableLayout.RowPadding, 0, PageTableLayout.RowPadding, 0),
            };
            AutomationProperties.SetAutomationId(row, $"{identifier}Row{position}");
            // Narrator reads a row as its page, then what it is now.
            AutomationProperties.SetName(row, string.Join(", ", rows[position]));
            List.Items.Add(row);
        }

        var table = new Grid();
        table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        table.Children.Add(Heading);
        table.Children.Add(List);
        Table = new Border
        {
            Child = table,
            BorderThickness = new Thickness(PageTableLayout.TableBorder),
            CornerRadius = new CornerRadius(4),
        };
        if (Application.Current.Resources.TryGetValue("CardStrokeColorDefaultBrush", out var stroke) && stroke is Brush brush)
            Table.BorderBrush = brush;
    }

    // MARK: - Functions

    private static Grid Columns(int count, IReadOnlyList<GridLength>? widths)
    {
        var grid = new Grid { ColumnSpacing = PageTableLayout.ColumnSpacing };
        if (widths is not null)
        {
            foreach (GridLength width in widths) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            return grid;
        }
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        if (count > 1) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(PageTableLayout.ListSecondColumn) });
        return grid;
    }
}
