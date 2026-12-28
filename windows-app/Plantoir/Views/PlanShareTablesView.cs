using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Models;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.System;

namespace Plantoir.Views;

/// <summary>
/// The files of a share in two tables, Shared and Not shared (#833, #848), as
/// File Explorer's Details view does it: click a column's heading to sort, Ctrl
/// and Shift choose several, drag the chosen rows across. A button each way, with
/// a key of its own (ruling 257.5), and the same on a row's right-click menu, do
/// it from the keyboard. What is where is <see cref="PlanShareTables"/>'s; this
/// only draws it, in all the room it is given.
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

    private const double HeadingPadding = 4;

    /// <summary>The key of each move, the arrow pointing the way the file goes. How it is shown is <see cref="PlanShareTableWording"/>'s.</summary>
    private const VirtualKey KeyToNotShared = VirtualKey.Right;
    private const VirtualKey KeyToShared = VirtualKey.Left;
    private const VirtualKeyModifiers ModifiersToNotShared = VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift;
    private const VirtualKeyModifiers ModifiersToShared = VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift;

    /// <summary>What each heading needs with its sorting arrow: no column is narrower.</summary>
    private readonly double[] _headingWidths = s_columns.Select(column => WidthOfHeading(column.Heading)).ToArray();

    private readonly PlanShareTables _tables;
    private readonly Table _shared;
    private readonly Table _notShared;
    private readonly TextBlock _counts = new() { TextWrapping = TextWrapping.Wrap };

    /// <summary>The rows being dragged, and from which table; null while none are.</summary>
    private (PlanShareTable From, IReadOnlyList<string> Places)? _dragged;

    /// <summary>One of the two tables as drawn.</summary>
    private sealed record Table(PlanShareTable Which, TextBlock Header, Grid Headings, ListView Rows, TextBlock Empty, Button MoveAway);

    // MARK: - Initializer

    public PlanShareTablesView(PlanShareTables tables)
    {
        _tables = tables;
        _shared = MakeTable(PlanShareTable.Shared);
        _notShared = MakeTable(PlanShareTable.NotShared);

        var sideBySide = new Grid { ColumnSpacing = 8 };
        sideBySide.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        sideBySide.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        sideBySide.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var moves = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        moves.Children.Add(WithItsTip(_shared.MoveAway, PlanShareTableWording.MoveToNotSharedTip));
        moves.Children.Add(WithItsTip(_notShared.MoveAway, PlanShareTableWording.MoveToSharedTip));
        FrameworkElement left = Framed(_shared), right = Framed(_notShared);
        Grid.SetColumn(moves, 1);
        Grid.SetColumn(right, 2);
        sideBySide.Children.Add(left);
        sideBySide.Children.Add(moves);
        sideBySide.Children.Add(right);
        GiveItsKey(_shared.MoveAway, KeyToNotShared, ModifiersToNotShared, sideBySide);
        GiveItsKey(_notShared.MoveAway, KeyToShared, ModifiersToShared, sideBySide);

        AutomationProperties.SetAutomationId(_counts, "planShareCounts");
        TextBlock byName = FormBuilders.DialogExplanation(PlanSharingWording.ListsByName);
        AutomationProperties.SetAutomationId(byName, "planShareByName");
        var ownFiles = new TextBlock
        {
            Text = PlanShareTableWording.OwnFilesLine.Replace("{n}", tables.Lists.OwnFiles.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            TextWrapping = TextWrapping.Wrap,
            Foreground = Themed("TextFillColorSecondaryBrush"),
        };
        AutomationProperties.SetAutomationId(ownFiles, "planShareOwnFiles");

        // The words take what they need, and the tables, which scroll, the rest.
        var content = new Grid { RowSpacing = 10 };
        foreach (FrameworkElement part in new FrameworkElement[] { byName, MakeFilters(), sideBySide, ownFiles, _counts })
        {
            Grid.SetRow(part, content.RowDefinitions.Count);
            content.RowDefinitions.Add(new RowDefinition { Height = part == sideBySide ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            content.Children.Add(part);
        }
        Content = new RoomOffered(content);
        Draw();
    }

    // MARK: - Functions

    /// <summary>The search box, which carries Ctrl+F, the Unit popup and Answer Keys Only: what both tables show, never what is shared.</summary>
    private WrapRow MakeFilters()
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
        foreach (string name in _tables.Units) units.Items.Add(new ComboBoxItem { Content = PlanShareTables.UnitShown(name), Tag = name });
        units.SelectedItem = units.Items.OfType<ComboBoxItem>().FirstOrDefault(item => (string?)item.Tag == _tables.Unit);
        units.SelectionChanged += (_, _) => { _tables.Unit = (units.SelectedItem as ComboBoxItem)?.Tag as string; Draw(); };

        var keysOnly = new CheckBox { Content = PlanShareTableWording.KeysOnly, IsChecked = _tables.KeysOnly };
        AutomationProperties.SetAutomationId(keysOnly, "planShareKeysOnly");
        keysOnly.Click += (_, _) => { _tables.KeysOnly = keysOnly.IsChecked == true; Draw(); };

        var unit = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        unit.Children.Add(new TextBlock { Text = PlanShareTableWording.UnitPopup, VerticalAlignment = VerticalAlignment.Center });
        unit.Children.Add(units);
        return new WrapRow(new UIElement[] { search, unit, keysOnly }, Array.Empty<UIElement>(), spacing: 12);
    }

    private Table MakeTable(PlanShareTable which)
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
                Padding = new Thickness(HeadingPadding), Background = null, BorderThickness = new Thickness(0),
            };
            AutomationProperties.SetAutomationId(heading, $"{name}Sort{column}");
            heading.Click += (_, _) => { _tables.SortBy(which, column); Draw(); };
            Grid.SetColumn(heading, index);
            headings.Children.Add(heading);
        }

        var rows = new ListView
        {
            SelectionMode = ListViewSelectionMode.Extended, CanDragItems = true, AllowDrop = true, CanReorderItems = false,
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
        AutomationProperties.SetAcceleratorKey(moveAway, isShared ? PlanShareTableWording.MoveToNotSharedKey : PlanShareTableWording.MoveToSharedKey);
        moveAway.Click += (_, _) => MoveTheChosen(which, other);

        var empty = new TextBlock
        {
            Text = PlanShareTableWording.EmptyTable, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(12),
            Foreground = Themed("TextFillColorSecondaryBrush"),
        };
        return new Table(which, header, headings, rows, empty, moveAway);
    }

    /// <summary>
    /// The button's own frame, which holds its tooltip: a greyed button opens
    /// none (#1017), and the key shows whenever the pointer rests on it.
    /// </summary>
    private static Border WithItsTip(Button move, string tip)
    {
        var frame = new Border { Child = move, Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
        ToolTipService.SetToolTip(frame, tip);
        return frame;
    }

    /// <summary>
    /// The button's key: WinUI presses the button for it, and does nothing
    /// while the button is grey.
    /// </summary>
    /// <remarks>
    /// Each place it works in has an accelerator of its own. A list view takes
    /// the arrow keys for itself, whatever is held with them, and WinUI asks
    /// the accelerators that an element owns before that element's own
    /// <c>OnKeyDown</c>: so a list has to own one, and one owned by the area
    /// round them would come too late (read in WinUI's source, 1.8). In the
    /// search box, outside them all, the key still selects a word.
    /// </remarks>
    private void GiveItsKey(Button move, VirtualKey key, VirtualKeyModifiers modifiers, UIElement area)
    {
        move.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;   // its frame's tooltip says the key
        foreach (UIElement place in new[] { _shared.Rows, _notShared.Rows, area })
            move.KeyboardAccelerators.Add(new KeyboardAccelerator { Key = key, Modifiers = modifiers, ScopeOwner = place });
    }

    private Grid Columns()
    {
        var grid = new Grid { ColumnSpacing = 8, Padding = new Thickness(8, 0, 8, 0) };
        for (int index = 0; index < s_columns.Length; index++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(s_columns[index].Share, GridUnitType.Star), MinWidth = _headingWidths[index],
            });
        }
        return grid;
    }

    /// <summary>A heading's word, and the arrow of the column the table is sorted by.</summary>
    private static StackPanel HeadingWords(string heading, bool isSorted, bool ascending)
    {
        var words = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        words.Children.Add(new TextBlock { Text = heading, FontSize = 12 });
        if (isSorted) words.Children.Add(new FontIcon { Glyph = ascending ? Glyphs.ChevronUp : Glyphs.ChevronDown, FontSize = 8 });
        return words;
    }

    private static double WidthOfHeading(string heading)
    {
        StackPanel words = HeadingWords(heading, isSorted: true, ascending: true);
        words.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return Math.Ceiling(words.DesiredSize.Width) + 2 * HeadingPadding;
    }

    private static Grid Framed(Table table)
    {
        var body = new Grid();
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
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
        column.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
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
            heading.Content = HeadingWords(s_columns[index].Heading, isSorted, ascending);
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
                StatusColour.WearOnARow(triangle, StatusKind.Warning);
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
            bool isShared = table.Which == PlanShareTable.Shared;
            string key = isShared ? PlanShareTableWording.MoveToNotSharedKey : PlanShareTableWording.MoveToSharedKey;
            // The button's key, shown here as well; it is the button that answers to it.
            var move = new MenuFlyoutItem
            {
                Text = isShared ? PlanShareTableWording.MoveToNotShared : PlanShareTableWording.MoveToShared, KeyboardAcceleratorTextOverride = key,
            };
            AutomationProperties.SetAcceleratorKey(move, key);
            var menu = new MenuFlyout { Items = { move } };
            // As File Explorer: a right-click on a row that is not chosen chooses it alone. As the menu
            // opens: WinUI shows a row's menu before the row's ContextRequested, which then never comes.
            menu.Opening += (_, _) => { if (!row.IsSelected) table.Rows.SelectedItem = row; };
            move.Click += (_, _) =>
            {
                // WinUI raises this before it closes the menu, which still has the keyboard.
                List<string> places = ChosenIn(table).Select(chosen => chosen.Place).ToList();
                int index = PlaceAmongThoseThatStay(table, row, places);
                if (Move(places, other)) menu.Closed += (_, _) => FocusARowAgain(table, index, FocusState.Programmatic, places);
            };
            row.ContextFlyout = menu;
        }
        // The same for a row that has no menu.
        else row.ContextRequested += (_, _) => { if (!row.IsSelected) table.Rows.SelectedItem = row; };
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

    /// <returns>Whether a document moved, and so whether the rows were made again.</returns>
    private bool Move(IReadOnlyList<string> places, PlanShareTable to)
    {
        (Table Table, int Row, FocusState State)? focused = FocusedRow(places);
        if (_tables.Move(places, to) is not { } said) return false;
        Draw();
        if (focused is { } was) FocusARowAgain(was.Table, was.Row, was.State, places);
        FrameworkElementAutomationPeer.CreatePeerForElement(_counts)?.RaiseNotificationEvent(
            AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.MostRecent, said, "planShareMoved");
        return true;
    }

    /// <summary>The row with the keyboard, by its place among those of its table that stay; null when no row has it.</summary>
    private (Table Table, int Row, FocusState State)? FocusedRow(IReadOnlyList<string> leaving)
    {
        if (XamlRoot is null || FocusManager.GetFocusedElement(XamlRoot) is not ListViewItem focused) return null;
        foreach (Table table in new[] { _shared, _notShared })
        {
            if (table.Rows.Items.Contains(focused)) return (table, PlaceAmongThoseThatStay(table, focused, leaving), focused.FocusState);
        }
        return null;
    }

    private static int PlaceAmongThoseThatStay(Table table, ListViewItem row, IReadOnlyList<string> leaving) =>
        table.Rows.Items.OfType<ListViewItem>().TakeWhile(above => above != row).Select(above => (PlanShareDocument)above.Tag)
             .Count(document => !(document.Movable && leaving.Contains(document.Place)));

    /// <summary>
    /// The rows are made again by a move, so the keyboard would be left
    /// nowhere: it goes to the row now in the same place, or, once that table
    /// is empty, to what was moved out of it.
    /// </summary>
    private void FocusARowAgain(Table table, int index, FocusState state, IReadOnlyList<string> moved)
    {
        Table other = table == _shared ? _notShared : _shared;
        ListViewItem? row = table.Rows.Items.Count > 0
            ? table.Rows.Items[Math.Min(index, table.Rows.Items.Count - 1)] as ListViewItem
            : other.Rows.Items.OfType<ListViewItem>().FirstOrDefault(shown => moved.Contains(((PlanShareDocument)shown.Tag).Place));
        if (row is null) return;
        ListView rows = table.Rows.Items.Count > 0 ? table.Rows : other.Rows;
        rows.ScrollIntoView(row);
        rows.UpdateLayout();
        row.Focus(state);
    }

    private static Brush Themed(string key) => (Brush)Application.Current.Resources[key];
}
