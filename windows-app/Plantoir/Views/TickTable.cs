using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Views;

/// <summary>
/// A list of pages to tick, as a bordered table with banded rows (#634, the
/// mac's #608): Page — the checkbox IS the title — then the other columns
/// (Folder and Date for Publish Pages… and Hide Pages…; Date for the question
/// about classes dated later, at Publish Pages… and at Deploy). ONE builder
/// for the three, so they cannot drift.
/// </summary>
/// <remarks>
/// <para><b>The tick rules</b> (the mac's, measured there on a real
/// <c>NSTableView</c>): a click on a box ticks it — and on its title, which is
/// the box's content; selecting a row ticks nothing; Space ticks the selected
/// row (or the row the focus is in); Return reaches the dialog's main button
/// with a row selected (a <c>ListView</c> keeps Return for itself — measured
/// for #548 — so it is caught on its way down). Space typed in Find a Page
/// never reaches the list: the field is its sibling.</para>
///
/// <para>Space is taken on its way DOWN only, and a held Space's repeats
/// (<c>KeyStatus.WasKeyDown</c>) are swallowed, so holding it ticks once.
/// MEASURED (2026-10-22, <c>PageTablesUiTests</c>): six downs and one up
/// ticked the row once, and failed with the guard taken out; Space (down AND
/// up) after a mouse click on the box flipped it once, with no key-up handler.
/// A focused <c>CheckBox</c> clicks on key-up, but a box whose key-down never
/// arrives has nothing to click on; the test did not read where the focus sat
/// after the click, so that is the reasoning, not a measurement.</para>
///
/// <para>A teacher moving through the ROWS hears the state the box shows, "on"
/// or "off", from the row's own toggle (<see cref="TickRow"/>, #777), and so a
/// change made while the focus stays on the row. Each page's row also carries
/// "ticked" or "not ticked" as its <c>AutomationProperties.ItemStatus</c>,
/// updated on every change. Narrator read that on arrival on 2026-11-12 and in
/// none of #1217's listens (to 2027-01-01): nothing that must be heard goes there.</para>
///
/// <para><b>Groups</b> (#900): Publish Pages… and Hide Pages… give rows that are
/// a unit or a folder, with the rows under them one step in. Such a row has a
/// chevron, a three-state box and its count in the last column. This class draws
/// them and passes a press on (<see cref="GroupPressed"/>,
/// <see cref="GroupOpened"/>); what is ticked and what is open is
/// <c>PageTickChoice</c>'s. Space on the row presses its box. Right opens a
/// closed group and otherwise goes to its first row; Left closes an open group
/// and otherwise goes to the group the row is in, as File Explorer's folder
/// tree does. Rejected: WinUI's <c>TreeView</c>, which has no columns and
/// decides for itself what a press on a mixed box changes.</para>
/// </remarks>
internal sealed class TickTable
{
    /// <summary>One page offered: its title, the box's own accessible name and id, the row's id, and the other cells.</summary>
    public sealed record Offer(string Title, string BoxName, string BoxId, string RowId, IReadOnlyList<string> Cells, bool Ticked)
    {
        /// <summary>How deep the row is in a tree; null in a plain list.</summary>
        public int? Depth { get; init; }

        /// <summary>The chevron's id, for a unit's or a folder's row; null for a page's.</summary>
        public string? ChevronId { get; init; }
    }

    public sealed class Row
    {
        public required int Index { get; init; }
        public required Offer Offer { get; init; }
        public required CheckBox Box { get; init; }
        public required TickRow Item { get; init; }
        public required Grid Cells { get; init; }

        /// <summary>A group's chevron and its count's cell; null for a page.</summary>
        public GroupChevron? Chevron { get; init; }
        public TextBlock? Count { get; init; }

        public bool IsGroup => Chevron is not null;
    }

    /// <summary>Plain words for Narrator, beside the box's own state.</summary>
    internal const string TickedStatus = "ticked", NotTickedStatus = "not ticked";

    private readonly double[] _otherWidths;
    private readonly List<Grid> _grids = new();
    private readonly List<Row> _rows = new();

    public ListView List { get; }
    public Grid Header { get; }

    /// <summary>The header and the table, together.</summary>
    public StackPanel Panel { get; }

    public IReadOnlyList<Row> Rows => _rows;

    /// <summary>A box was ticked or unticked, by any means.</summary>
    public event Action<Row>? Changed;

    /// <summary>A group's box was pressed: by the pointer, by Space or by a screen reader.</summary>
    public event Action<Row>? GroupPressed;

    /// <summary>A group was asked to open (true) or close.</summary>
    public event Action<Row, bool>? GroupOpened;

    /// <summary>Return with the table focused: the dialog's main button.</summary>
    public Action? Enter { get; set; }

    public TickTable(string id, string name, IReadOnlyList<string> otherHeaders, IReadOnlyList<double> otherWidths,
                     IReadOnlyList<Offer> offers)
    {
        _otherWidths = otherWidths.ToArray();
        List = new ListView
        {
            SelectionMode = ListViewSelectionMode.Single,
            IsItemClickEnabled = false,
            BorderThickness = new Thickness(PageTableLayout.TableBorder),
            CornerRadius = new CornerRadius(4),
        };
        if (Application.Current.Resources.TryGetValue("CardStrokeColorDefaultBrush", out var stroke) && stroke is Brush brush)
            List.BorderBrush = brush;
        AutomationProperties.SetAutomationId(List, id);
        AutomationProperties.SetName(List, name);

        Header = Columns();
        Header.Margin = new Thickness(PageTableLayout.TableBorder + PageTableLayout.RowPadding, 0,
                                      PageTableLayout.TableBorder + PageTableLayout.RowPadding, 0);
        var headers = new[] { AssistWording.MenuPlanPageColumn }.Concat(otherHeaders).ToList();
        for (int i = 0; i < headers.Count; i++)
        {
            var cell = new TextBlock { Text = headers[i], FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
            Grid.SetColumn(cell, i);
            Header.Children.Add(cell);
        }

        Brush? quiet = Application.Current.Resources.TryGetValue("TextFillColorSecondaryBrush", out var secondary) ? secondary as Brush : null;
        for (int index = 0; index < offers.Count; index++)
        {
            var offer = offers[index];
            var grid = Columns();
            // The row is made below, and pressed only once it is there.
            Row? made = null;
            GroupChevron? chevron = offer.ChevronId is { } chevronId ? Chevron(chevronId, offer, () => Open(made!, !made!.Item.IsOpen)) : null;
            CheckBox box = chevron is null ? new CheckBox() : new GroupTickBox(() => GroupPressed?.Invoke(made!));
            box.Content = new TextBlock { Text = offer.Title, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap };
            box.IsChecked = offer.Ticked;
            box.MinWidth = 0;
            box.VerticalAlignment = VerticalAlignment.Center;
            if (offer.Depth is { } depth)
            {
                double before = depth * PageTableLayout.TreeStep;
                box.Margin = new Thickness(before + PageTableLayout.TreeStep, 0, 0, 0);
                if (chevron is not null)
                {
                    chevron.Margin = new Thickness(before, 0, 0, 0);
                    chevron.HorizontalAlignment = HorizontalAlignment.Left;
                    grid.Children.Add(chevron);
                }
            }
            ToolTipService.SetToolTip(box, offer.Title);
            AutomationProperties.SetName(box, offer.BoxName);
            AutomationProperties.SetAutomationId(box, offer.BoxId);
            grid.Children.Add(box);
            TextBlock? lastCell = null;
            for (int c = 0; c < offer.Cells.Count; c++)
            {
                var cell = new TextBlock
                {
                    Text = offer.Cells[c],
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    TextWrapping = TextWrapping.NoWrap,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                if (quiet is not null) cell.Foreground = quiet;
                if (offer.Cells[c].Length > 0) ToolTipService.SetToolTip(cell, offer.Cells[c]);
                Grid.SetColumn(cell, c + 1);
                grid.Children.Add(cell);
                lastCell = cell;
            }
            var item = new TickRow(box)
            {
                Content = grid,
                MinHeight = PlanTableLayout.RowPitch,
                Padding = new Thickness(PageTableLayout.RowPadding, 0, PageTableLayout.RowPadding, 0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
            };
            AutomationProperties.SetAutomationId(item, offer.RowId);
            AutomationProperties.SetName(item, string.Join(", ", new[] { offer.Title }.Concat(offer.Cells.Where(text => text.Length > 0))));
            if (offer.Depth is { } level) AutomationProperties.SetLevel(item, level + 1);
            var row = new Row
            {
                Index = index, Offer = offer, Box = box, Item = item, Cells = grid,
                Chevron = chevron, Count = chevron is null ? null : lastCell,
            };
            made = row;
            _rows.Add(row);
            if (row.IsGroup)
            {
                item.MakeAGroup(() => GroupPressed?.Invoke(row), open => Open(row, open));
                continue;
            }
            Status(row);
            box.Checked += (_, _) => { Status(row); Changed?.Invoke(row); };
            box.Unchecked += (_, _) => { Status(row); Changed?.Invoke(row); };
        }
        ShowOnly(_ => true);

        List.PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Windows.System.VirtualKey.Enter)
            {
                if (Enter is null) return;
                args.Handled = true;
                Enter();
                return;
            }
            if (RowWithTheFocus() is not { } row) return;
            if (args.Key is Windows.System.VirtualKey.Right or Windows.System.VirtualKey.Left)
            {
                if (row.Offer.Depth is null) return;
                args.Handled = true;
                if (args.Key == Windows.System.VirtualKey.Right) OpenOrGoIn(row);
                else CloseOrGoOut(row);
                return;
            }
            if (row.IsGroup) PressWithSpace(args, List, row.Item, () => GroupPressed?.Invoke(row));
            else TickWithSpace(args, List, row.Item, row.Box);
        };

        Panel = new StackPanel { Spacing = 4 };
        Panel.Children.Add(Header);
        Panel.Children.Add(List);
    }

    /// <summary>
    /// The question about classes dated after the next class (#475), at
    /// Publish Pages… and at Deploy: Page and Date, every class ticked. Each
    /// box is named by its title (it was "title — day" when the day was in the
    /// box's words), and its row "title, day".
    /// </summary>
    public static TickTable ForLaterClasses(IReadOnlyList<ClassesDatedLater.Page> flagged, string name)
    {
        var offers = new List<Offer>();
        for (int index = 0; index < flagged.Count; index++)
        {
            var page = flagged[index];
            string day = page.Date is { } date ? AssistWording.LaterClassesDay(date) : "";
            offers.Add(new Offer(page.Title, page.Title, $"laterClass{index}", $"laterClassRow{index}", new[] { day }, Ticked: true));
        }
        return new TickTable("laterClassesTable", name,
                             new[] { AssistWording.MenuPickDateColumn }, new[] { PageTableLayout.PickDate }, offers);
    }

    private static void Status(Row row) => Status(row.Item, row.Box);

    // ---- Groups (#900) -----------------------------------------------------

    /// <summary>The chevron of a unit or a folder, named by it.</summary>
    private static GroupChevron Chevron(string id, Offer offer, Action press)
    {
        var chevron = new GroupChevron(press);
        AutomationProperties.SetAutomationId(chevron, id);
        AutomationProperties.SetName(chevron, offer.Title);
        return chevron;
    }

    /// <summary>
    /// A group as the choice says it is: its box ticked, clear or mixed (null),
    /// its count beside it, and its chevron. To a screen reader the count is part
    /// of the row's name (ruling 350.6), as a page's folder and day are of its.
    /// </summary>
    /// <remarks>
    /// Rejected: the count as the row's <c>ItemStatus</c>, which Narrator never
    /// said on arriving at a row (#1217). Not kept beside the name either: Narrator
    /// did say it once on a change, so the count could be said twice. Nothing here
    /// raises an event for the name: WinUI tells UI Automation itself when an
    /// element's name changes, and a second telling could be said as well. The
    /// name is set before the box, whose change is told at once, so that what a
    /// screen reader then reads holds the new count.
    /// </remarks>
    public static void ShowGroup(Row row, bool? ticked, string count, bool open)
    {
        if (row.Count is { } cell) cell.Text = count;
        AutomationProperties.SetName(row.Item, PageTickTree.SaidOfAGroup(row.Offer.Title, count));
        row.Box.IsChecked = ticked;
        if (row.Chevron is { } chevron) chevron.IsOpen = open;
        row.Item.IsOpen = open;
    }

    /// <summary>Opens or closes a group. Closing it over the row the keyboard is in leaves the keyboard on the group, as File Explorer does.</summary>
    private void Open(Row row, bool open)
    {
        if (!open && RowWithTheFocus() is { } focused && IsUnder(focused, row))
        {
            if (HasTheKeyboard()) GoTo(row.Item);
            else List.SelectedItem = row.Item;
        }
        GroupOpened?.Invoke(row, open);
    }

    private bool HasTheKeyboard()
    {
        if (List.XamlRoot is not { } root) return false;
        var node = Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(root) as DependencyObject;
        while (node is not null && !ReferenceEquals(node, List)) node = VisualTreeHelper.GetParent(node);
        return node is not null;
    }

    private bool IsUnder(Row row, Row group)
    {
        if (row.Index <= group.Index) return false;
        for (int index = group.Index + 1; index <= row.Index; index++)
            if (_rows[index].Offer.Depth <= group.Offer.Depth) return false;
        return true;
    }

    private void OpenOrGoIn(Row row)
    {
        if (!row.IsGroup) return;
        if (!row.Item.IsOpen) { Open(row, true); return; }
        int next = List.Items.IndexOf(row.Item) + 1;
        if (next < List.Items.Count && List.Items[next] is ListViewItem first) GoTo(first);
    }

    private void CloseOrGoOut(Row row)
    {
        if (row.IsGroup && row.Item.IsOpen) { Open(row, false); return; }
        for (int index = row.Index - 1; index >= 0; index--)
        {
            if (!_rows[index].IsGroup || _rows[index].Offer.Depth >= row.Offer.Depth) continue;
            GoTo(_rows[index].Item);
            return;
        }
    }

    /// <summary>Selects a row and gives it the keyboard, scrolled into view first.</summary>
    private void GoTo(ListViewItem item)
    {
        List.SelectedItem = item;
        List.ScrollIntoView(item);
        List.UpdateLayout();
        item.Focus(FocusState.Keyboard);
    }

    // ---- The tick rules, shared with the Problems table (#734) -------------
    //
    // ONE copy of them, so the section's Problems table (SectionProblemsView)
    // ticks exactly as Publish Pages…, Hide Pages… and the question about
    // classes dated later do. That table is not built by this class — its
    // first column is a box with no title, one cell carries a button, and its
    // headers sort — so these are the rules alone, not the builder.

    /// <summary>The row's <c>ItemStatus</c> says whether its box is ticked. What Narrator says is the row's toggle (<see cref="TickRow"/>).</summary>
    internal static void Status(ListViewItem item, CheckBox box) =>
        AutomationProperties.SetItemStatus(item, box.IsChecked == true ? TickedStatus : NotTickedStatus);

    /// <summary>
    /// Space on its way DOWN ticks <paramref name="box"/> once, and a held
    /// Space's repeats are swallowed (<c>KeyStatus.WasKeyDown</c>), so holding
    /// it never flickers the box. The row is selected, as a click on it would.
    /// Anything but Space is left alone.
    /// </summary>
    internal static void TickWithSpace(Microsoft.UI.Xaml.Input.KeyRoutedEventArgs args, ListView list, ListViewItem item, CheckBox box)
    {
        PressWithSpace(args, list, item, () => box.IsChecked = box.IsChecked != true);
    }

    /// <summary>The same Space, for a box that does more than flip: a unit's or a folder's (#900).</summary>
    private static void PressWithSpace(Microsoft.UI.Xaml.Input.KeyRoutedEventArgs args, ListView list, ListViewItem item, Action press)
    {
        if (args.Key != Windows.System.VirtualKey.Space) return;
        args.Handled = true;
        if (args.KeyStatus.WasKeyDown) return;
        press();
        list.SelectedItem = item;
    }

    /// <summary>The item the keyboard focus is in, else the selected item — and only one the list is showing.</summary>
    internal static ListViewItem? ItemWithTheFocus(ListView list)
    {
        var showing = list.Items.OfType<ListViewItem>().ToHashSet();
        if (list.XamlRoot is { } root && Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(root) is DependencyObject focused)
        {
            for (var node = focused; node is not null; node = VisualTreeHelper.GetParent(node))
                if (node is ListViewItem item && showing.Contains(item))
                    return item;
        }
        return list.SelectedItem is ListViewItem selected && showing.Contains(selected) ? selected : null;
    }

    private Grid Columns()
    {
        var grid = new Grid { ColumnSpacing = PageTableLayout.ColumnSpacing };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        foreach (double width in _otherWidths)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width) });
        _grids.Add(grid);
        return grid;
    }

    /// <summary>The row the keyboard focus is in, else the selected row — and only a row the table is showing.</summary>
    private Row? RowWithTheFocus() =>
        ItemWithTheFocus(List) is { } item ? _rows.FirstOrDefault(row => ReferenceEquals(row.Item, item)) : null;

    /// <summary>
    /// Shows the rows <paramref name="shown"/> keeps, in their order, banded by
    /// their shown position. Ticks are kept. A row that stays is never taken out
    /// and put back, so it keeps the selection and the keyboard.
    /// </summary>
    public void ShowOnly(Func<Row, bool> shown)
    {
        var wanted = _rows.Where(shown).Select(row => (object)row.Item).ToList();
        var kept = wanted.ToHashSet();
        for (int at = List.Items.Count - 1; at >= 0; at--)
            if (!kept.Contains(List.Items[at])) List.Items.RemoveAt(at);
        for (int at = 0; at < wanted.Count; at++)
            if (at == List.Items.Count || !ReferenceEquals(List.Items[at], wanted[at])) List.Items.Insert(at, wanted[at]);
        Band(List);
    }

    /// <summary>The table's height, counted from the rows it is told — the dialog counts every page offered, never a search's leftovers.</summary>
    /// <returns>Whether the height changed, so a caller logs only a change.</returns>
    public bool SetRows(int rows)
    {
        double height = rows * PlanTableLayout.RowPitch + 2 * PageTableLayout.TableBorder;
        if (List.Height == height) return false;
        List.Height = height;
        return true;
    }

    /// <summary>
    /// Alternate rows take a quiet fill, counted by the rows SHOWN, so a search
    /// or a sort never leaves two bands together (#634, the mac's banded
    /// <c>.bordered(alternatesRowBackgrounds: true)</c>). Used by the plan table
    /// and Start of Year too, so the steps of one flow look alike.
    /// </summary>
    public static void Band(ListView list)
    {
        Brush? band = Application.Current.Resources.TryGetValue("SubtleFillColorSecondaryBrush", out var fill) ? fill as Brush : null;
        var clear = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        int shown = 0;
        foreach (var item in list.Items.OfType<ListViewItem>())
            item.Background = shown++ % 2 == 1 && band is not null ? band : clear;
    }
}
