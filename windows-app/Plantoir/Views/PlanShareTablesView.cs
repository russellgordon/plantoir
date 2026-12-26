using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Models;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;

namespace Plantoir.Views;

/// <summary>
/// The files of a share in two tables, Shared and Not shared (#833, #848), as
/// File Explorer's Details view does it: click a column's heading to sort, Ctrl
/// and Shift choose several, drag the chosen rows across. A button each way, and
/// the same on a row's right-click menu, do it from the keyboard. What is where
/// is <see cref="PlanShareTables"/>'s; this only draws it.
/// </summary>
/// <remarks>WinUI has no table control: a table here is a ListView under a row of headings, their columns the same widths.</remarks>
public sealed class PlanShareTablesView : UserControl
{
    // MARK: - Stored properties

    private static readonly (PlanShareColumn Column, string Heading, double Share)[] s_columns =
    {
        (PlanShareColumn.Name, PlanShareTableWording.ColumnName, 3),
        (PlanShareColumn.Unit, PlanShareTableWording.ColumnUnit, 1.6),
        (PlanShareColumn.Folder, PlanShareTableWording.ColumnFolder, 1.2),
        (PlanShareColumn.Kind, PlanShareTableWording.ColumnKind, 0.9),
        (PlanShareColumn.Note, PlanShareTableWording.ColumnNote, 2),
    };

    private readonly PlanShareTables _tables;
    private readonly Table _shared;
    private readonly Table _notShared;
    private readonly TextBlock _counts = new() { TextWrapping = TextWrapping.Wrap };

    /// <summary>The rows being dragged, and from which table; null while none are.</summary>
    private (PlanShareTable From, IReadOnlyList<string> Places)? _dragged;

    /// <summary>One of the two tables as drawn.</summary>
    private sealed record Table(PlanShareTable Which, TextBlock Header, Grid Headings, ListView Rows, TextBlock Empty, Button MoveAway);

    // MARK: - Initializer

    public PlanShareTablesView(PlanShareTables tables, double tableHeight)
    {
        _tables = tables;
        _shared = MakeTable(PlanShareTable.Shared, tableHeight);
        _notShared = MakeTable(PlanShareTable.NotShared, tableHeight);

        var sideBySide = new Grid { ColumnSpacing = 8 };
        sideBySide.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        sideBySide.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        sideBySide.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var moves = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        moves.Children.Add(_shared.MoveAway);
        moves.Children.Add(_notShared.MoveAway);
        FrameworkElement left = Framed(_shared), right = Framed(_notShared);
        Grid.SetColumn(moves, 1);
        Grid.SetColumn(right, 2);
        sideBySide.Children.Add(left);
        sideBySide.Children.Add(moves);
        sideBySide.Children.Add(right);

        AutomationProperties.SetAutomationId(_counts, "planShareCounts");
        var content = new StackPanel { Spacing = 10 };
        content.Children.Add(FormBuilders.DialogExplanation(PlanSharingWording.ListsByName));
        content.Children.Add(MakeFilters());
        content.Children.Add(sideBySide);
        content.Children.Add(new TextBlock
        {
            Text = PlanShareTableWording.OwnFilesLine.Replace("{n}", tables.Lists.OwnFiles.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            TextWrapping = TextWrapping.Wrap,
            Foreground = Themed("TextFillColorSecondaryBrush"),
        });
        content.Children.Add(_counts);
        Content = content;
        Draw();
    }

    // MARK: - Functions

    /// <summary>The search box, which carries Ctrl+F, the Unit popup and Answer Keys Only: what both tables show, never what is shared.</summary>
    private StackPanel MakeFilters()
    {
        var search = new AutoSuggestBox
        {
            PlaceholderText = PlanShareTableWording.SearchPrompt, QueryIcon = new SymbolIcon(Symbol.Find), Width = 260, Text = _tables.Query,
        };
        AutomationProperties.SetName(search, PlanShareTableWording.SearchPrompt);
        AutomationProperties.SetAutomationId(search, "planShareSearch");
        search.TextChanged += (_, _) => { _tables.Query = search.Text; Draw(); };
        var find = new KeyboardAccelerator { Key = VirtualKey.F, Modifiers = VirtualKeyModifiers.Control };
        find.Invoked += (_, args) => { args.Handled = true; search.Focus(FocusState.Keyboard); };
        search.KeyboardAccelerators.Add(find);

        var units = new ComboBox { MinWidth = 160 };
        AutomationProperties.SetName(units, PlanShareTableWording.UnitPopup);
        AutomationProperties.SetAutomationId(units, "planShareUnitPopup");
        units.Items.Add(new ComboBoxItem { Content = PlanShareTableWording.AllUnits });
        foreach (string unit in _tables.Units) units.Items.Add(new ComboBoxItem { Content = PlanShareTables.UnitShown(unit), Tag = unit });
        units.SelectedItem = units.Items.OfType<ComboBoxItem>().FirstOrDefault(item => (string?)item.Tag == _tables.Unit);
        units.SelectionChanged += (_, _) => { _tables.Unit = (units.SelectedItem as ComboBoxItem)?.Tag as string; Draw(); };

        var keysOnly = new CheckBox { Content = PlanShareTableWording.KeysOnly, IsChecked = _tables.KeysOnly };
        AutomationProperties.SetAutomationId(keysOnly, "planShareKeysOnly");
        keysOnly.Click += (_, _) => { _tables.KeysOnly = keysOnly.IsChecked == true; Draw(); };

        var filters = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        filters.Children.Add(search);
        filters.Children.Add(new TextBlock { Text = PlanShareTableWording.UnitPopup, VerticalAlignment = VerticalAlignment.Center });
        filters.Children.Add(units);
        filters.Children.Add(keysOnly);
        return filters;
    }

    private Table MakeTable(PlanShareTable which, double height)
    {
        bool isShared = which == PlanShareTable.Shared;
        string name = isShared ? "planShareShared" : "planShareNotShared";
        PlanShareTable other = isShared ? PlanShareTable.NotShared : PlanShareTable.Shared;

        var header = new TextBlock { FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
        AutomationProperties.SetHeadingLevel(header, AutomationHeadingLevel.Level2);
        AutomationProperties.SetAutomationId(header, name + "Header");

        var headings = Columns();
        for (int index = 0; index < s_columns.Length; index++)
        {
            PlanShareColumn column = s_columns[index].Column;
            var heading = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(4), Background = null, BorderThickness = new Thickness(0),
            };
            AutomationProperties.SetAutomationId(heading, $"{name}Sort{column}");
            heading.Click += (_, _) => { _tables.SortBy(which, column); Draw(); };
            Grid.SetColumn(heading, index);
            headings.Children.Add(heading);
        }

        var rows = new ListView
        {
            SelectionMode = ListViewSelectionMode.Extended, Height = height, CanDragItems = true, AllowDrop = true, CanReorderItems = false,
        };
        AutomationProperties.SetAutomationId(rows, name + "Table");
        rows.SelectionChanged += (_, _) => EnableTheMoves();
        rows.DragItemsStarting += (_, args) =>
        {
            List<string> places = args.Items.OfType<ListViewItem>().Select(row => (PlanShareDocument)row.Tag)
                                      .Where(document => document.Movable).Select(document => document.Place).ToList();
            if (places.Count == 0) { args.Cancel = true; return; }
            _dragged = (which, places);
            args.Data.RequestedOperation = DataPackageOperation.Move;
        };
        rows.DragItemsCompleted += (_, _) => _dragged = null;
        rows.DragOver += (_, args) =>
            args.AcceptedOperation = _dragged is { } dragged && dragged.From != which ? DataPackageOperation.Move : DataPackageOperation.None;
        rows.Drop += (_, args) =>
        {
            if (_dragged is not { } dragged || dragged.From == which) return;
            args.Handled = true;
            Move(dragged.Places, which);
        };

        var moveAway = new Button
        {
            Content = new FontIcon { Glyph = isShared ? Glyphs.ChevronRight : Glyphs.ChevronLeft, FontSize = 12 },
        };
        AutomationProperties.SetName(moveAway, isShared ? PlanShareTableWording.MoveToNotShared : PlanShareTableWording.MoveToShared);
        AutomationProperties.SetHelpText(moveAway, isShared ? PlanShareTableWording.MoveToNotSharedHelp : PlanShareTableWording.MoveToSharedHelp);
        AutomationProperties.SetAutomationId(moveAway, isShared ? "planShareMoveToNotShared" : "planShareMoveToShared");
        ToolTipService.SetToolTip(moveAway, isShared ? PlanShareTableWording.MoveToNotSharedHelp : PlanShareTableWording.MoveToSharedHelp);
        moveAway.Click += (_, _) => MoveTheChosen(which, other);

        var empty = new TextBlock
        {
            Text = PlanShareTableWording.EmptyTable, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(12),
            Foreground = Themed("TextFillColorSecondaryBrush"),
        };
        return new Table(which, header, headings, rows, empty, moveAway);
    }

    private static Grid Columns()
    {
        var grid = new Grid { ColumnSpacing = 8, Padding = new Thickness(8, 0, 8, 0) };
        foreach (var (_, _, share) in s_columns)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });
        return grid;
    }

    private static Grid Framed(Table table)
    {
        var body = new Grid();
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(table.Rows, 1);
        Grid.SetRow(table.Empty, 1);
        body.Children.Add(table.Headings);
        body.Children.Add(table.Rows);
        body.Children.Add(table.Empty);
        var frame = new Border
        {
            Child = body, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), BorderBrush = Themed("CardStrokeColorDefaultBrush"),
        };
        var column = new Grid { RowSpacing = 4 };
        column.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        column.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(frame, 1);
        column.Children.Add(table.Header);
        column.Children.Add(frame);
        return column;
    }

    // ---- Drawing ---------------------------------------------------------------

    private void Draw()
    {
        Draw(_shared);
        Draw(_notShared);
        _counts.Text = _tables.CountsSentence;
        EnableTheMoves();
    }

    private void Draw(Table table)
    {
        table.Header.Text = _tables.Header(table.Which);
        AutomationProperties.SetName(table.Rows, table.Header.Text);
        (PlanShareColumn sorted, bool ascending) = _tables.SortOf(table.Which);
        for (int index = 0; index < s_columns.Length; index++)
        {
            var heading = (Button)table.Headings.Children[index];
            bool isSorted = s_columns[index].Column == sorted;
            var words = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            words.Children.Add(new TextBlock { Text = s_columns[index].Heading, FontSize = 12 });
            if (isSorted) words.Children.Add(new FontIcon { Glyph = ascending ? Glyphs.ChevronUp : Glyphs.ChevronDown, FontSize = 8 });
            heading.Content = words;
            AutomationProperties.SetName(heading, s_columns[index].Heading);
        }

        // What was chosen and still shows stays chosen.
        var chosen = new HashSet<string>(ChosenIn(table).Select(document => document.Place), StringComparer.Ordinal);
        IReadOnlyList<PlanShareDocument> documents = _tables.Showing(table.Which);
        table.Rows.Items.Clear();
        foreach (PlanShareDocument document in documents)
        {
            ListViewItem row = MakeRow(table, document);
            table.Rows.Items.Add(row);
            if (chosen.Contains(document.Place)) table.Rows.SelectedItems.Add(row);
        }
        table.Empty.Visibility = documents.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private ListViewItem MakeRow(Table table, PlanShareDocument document)
    {
        string note = _tables.Note(document);
        string unit = PlanShareTables.UnitShown(document.Unit);
        string[] cells = { document.Name, unit, document.Folder, document.Kind, note };
        Grid line = Columns();
        line.Padding = new Thickness(0);
        for (int index = 0; index < cells.Length; index++)
        {
            var words = new TextBlock { Text = cells[index], FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
            // The whole text of one cut short, as File Explorer shows it.
            words.IsTextTrimmedChanged += (shown, _) => ToolTipService.SetToolTip(shown, shown.IsTextTrimmed ? shown.Text : null);
            FrameworkElement cell = words;
            if (index == cells.Length - 1 && _tables.Warns(document))
            {
                var marked = new Grid { ColumnSpacing = 4 };
                marked.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                marked.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var triangle = new FontIcon { Glyph = Glyphs.Warning, FontSize = 12 };
                StatusColour.WearOnARow(triangle);
                marked.Children.Add(triangle);
                Grid.SetColumn(words, 1);
                marked.Children.Add(words);
                cell = marked;
            }
            Grid.SetColumn(cell, index);
            line.Children.Add(cell);
        }
        var row = new ListViewItem
        {
            Content = line, Tag = document, HorizontalContentAlignment = HorizontalAlignment.Stretch, MinHeight = 28, Padding = new Thickness(8, 2, 8, 2),
        };
        AutomationProperties.SetName(row, string.Join(", ", cells.Where(cell => cell.Length > 0)));
        PlanShareTable other = table.Which == PlanShareTable.Shared ? PlanShareTable.NotShared : PlanShareTable.Shared;
        // A right-click menu leaves out what cannot be used, and never dims it
        // (shared-rules.json → subjectMenus.rule, #1014): here that is its one item.
        if (document.Movable)
        {
            var move = new MenuFlyoutItem
            {
                Text = table.Which == PlanShareTable.Shared ? PlanShareTableWording.MoveToNotShared : PlanShareTableWording.MoveToShared,
            };
            move.Click += (_, _) => MoveTheChosen(table.Which, other);
            row.ContextFlyout = new MenuFlyout { Items = { move } };
        }
        // As File Explorer: a right-click on a row that is not chosen chooses it alone.
        row.ContextRequested += (_, _) => { if (!row.IsSelected) table.Rows.SelectedItem = row; };
        return row;
    }

    // ---- Moving ------------------------------------------------------------------

    private static List<PlanShareDocument> ChosenIn(Table table) =>
        table.Rows.SelectedItems.OfType<ListViewItem>().Select(row => (PlanShareDocument)row.Tag).ToList();

    private void EnableTheMoves()
    {
        _shared.MoveAway.IsEnabled = ChosenIn(_shared).Any(document => document.Movable);
        _notShared.MoveAway.IsEnabled = ChosenIn(_notShared).Any(document => document.Movable);
    }

    private void MoveTheChosen(PlanShareTable from, PlanShareTable to) =>
        Move(ChosenIn(from == PlanShareTable.Shared ? _shared : _notShared).Select(document => document.Place).ToList(), to);

    private void Move(IReadOnlyList<string> places, PlanShareTable to)
    {
        if (_tables.Move(places, to) is not { } said) return;
        Draw();
        FrameworkElementAutomationPeer.CreatePeerForElement(_counts)?.RaiseNotificationEvent(
            AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.MostRecent, said, "planShareMoved");
    }

    private static Brush Themed(string key) => (Brush)Application.Current.Resources[key];
}
