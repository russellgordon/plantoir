using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Models;
using Plantoir.Services;
using Windows.System;

namespace Plantoir.Views;

/// <summary>
/// "My progress" in Course Settings (#595; <c>shared-rules.json</c> →
/// <c>myProgress.settings</c>; the mac's <c>MyProgressSettingsView</c>): the
/// switch, and the list of headings, whose rows are typed in where they are.
/// Every rule is <see cref="SuccessCriteriaHeadingsList"/>'s; this draws it
/// and tells it what the teacher does.
/// </summary>
internal sealed class MyProgressSettingsView
{
    // ---- Stored properties -------------------------------------------------------------

    public StackPanel Root { get; } = new() { Spacing = 6 };

    private readonly SuccessCriteriaHeadingsList _headings;
    private readonly ListView _list;
    private readonly ToggleSwitch _switch;
    private readonly TextBlock _label;
    private readonly Button _add;
    private readonly Button _remove;
    private readonly StackPanel _sentences = new() { Spacing = 4 };

    /// <summary>The box of each open row, kept while the list is drawn round it: its caret and its keyboard stay.</summary>
    private readonly Dictionary<string, RefusedEntry> _boxes = new(StringComparer.Ordinal);

    /// <summary>What each row last showed, by its item.</summary>
    private readonly Dictionary<ListViewItem, (string Id, string Shape)> _drawn = new();

    private bool _isDrawing;

    /// <summary>A press on the list is held down: a row that leaves its place now takes the click with it.</summary>
    private bool _isPressed;

    /// <summary>The row whose box was left by that press.</summary>
    private string? _leftByThePress;

    private bool _isDrawnAgainSoon;

    /// <summary>The form was drawn again and another took its place.</summary>
    private bool _isGone;

    // ---- Initializer -------------------------------------------------------------------

    /// <param name="settings">The course's settings as they are now.</param>
    /// <param name="headings">The page's one list, kept while the form is drawn again.</param>
    /// <param name="switched">The switch was pressed: the page notices the change.</param>
    public MyProgressSettingsView(Func<CourseConfiguration> settings, SuccessCriteriaHeadingsList headings, Action switched)
    {
        _headings = headings;

        // What the build reads for section 1, whatever sections there are (the contract's `switch`).
        _switch = new ToggleSwitch { IsOn = settings().IncludesMyProgress(1), OnContent = "", OffContent = "" };
        AutomationProperties.SetAutomationId(_switch, "includeMyProgressToggle");
        _switch.Toggled += (_, _) =>
        {
            // What is typed is kept, by the same rules, before the list greys.
            TakeWhatIsTyped();
            _headings.FinishTheRowBeingTyped();
            settings().SetIncludesMyProgress(_switch.IsOn);
            switched();
            Draw();
        };
        Root.Children.Add(FormBuilders.LabeledRow(CourseSettingsWording.MyProgressInclude, _switch));

        _label = new TextBlock
        {
            Text = CourseSettingsWording.MyProgressHeadingsLabel,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            FontSize = 13,
            Margin = new Thickness(0, 8, 0, 0),
        };
        Root.Children.Add(_label);

        _list = new ListView
        {
            SelectionMode = ListViewSelectionMode.Extended,
            MaxHeight = 260,
            BorderThickness = new Thickness(1),
            BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
            CornerRadius = new CornerRadius(4),
            // Rows change places as they are typed: nothing slides.
            ItemContainerTransitions = new Microsoft.UI.Xaml.Media.Animation.TransitionCollection(),
        };
        AutomationProperties.SetAutomationId(_list, "successCriteriaHeadings");
        AutomationProperties.SetName(_list, CourseSettingsWording.MyProgressHeadingsLabel);
        _list.SelectionChanged += (_, _) => RowsWereChosen();
        _list.DoubleTapped += (_, args) => RenameTheRowOf(args.OriginalSource as DependencyObject);
        _list.KeyDown += ListKeyDown;
        _list.PreviewKeyDown += ListPreviewKeyDown;
        FollowThePress();
        Root.Children.Add(_list);

        _add = IconButton(Glyphs.Add, "Add", "addSuccessCriteriaHeading");
        _add.Click += (_, _) => Act(_headings.Add);
        _remove = IconButton(Glyphs.Remove, "Remove", "removeSuccessCriteriaHeading");
        _remove.Click += (_, _) => Act(_headings.RemoveSelected);
        Root.Children.Add(_sentences);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Children = { _add, _remove } };
        buttons.PreviewKeyDown += FormBuilders.SpendF2;
        Root.Children.Add(buttons);
        Draw();
    }

    // ---- What the page tells it --------------------------------------------------------

    /// <summary>The row now typed in has the keyboard, or null: asked before the form is drawn again.</summary>
    public (string Row, int Caret)? RowWithTheKeyboard()
    {
        foreach (var (id, entry) in _boxes)
        {
            if (entry.Box.FocusState != FocusState.Unfocused) return (id, ((TextBox)entry.Box).SelectionStart);
        }
        return null;
    }

    /// <summary>After the form was drawn again: the edit goes on, or, with no box to go on in, was left.</summary>
    public void GiveTheKeyboardBack((string Row, int Caret) to)
    {
        if (_boxes.TryGetValue(to.Row, out RefusedEntry? entry) && entry.Box.Focus(FocusState.Programmatic))
        {
            var box = (TextBox)entry.Box;
            box.SelectionStart = Math.Min(to.Caret, box.Text.Length);
            return;
        }
        _headings.EndEdit(to.Row);
        Draw();
    }

    /// <summary>The form is about to be drawn again: nothing that still arrives here touches the list.</summary>
    public void LetGo()
    {
        _isGone = true;
        _boxes.Clear();
    }

    /// <summary>TextChanged arrives late in WinUI: what the boxes hold is taken before anything ends an edit.</summary>
    public void TakeWhatIsTyped()
    {
        foreach (var (id, entry) in _boxes.ToList()) _headings.Type(((TextBox)entry.Box).Text, id);
    }

    /// <summary>The settings were read again.</summary>
    public void Draw()
    {
        if (_isGone) return;
        _isDrawing = true;
        try
        {
            bool isOn = _switch.IsOn;
            IReadOnlyList<SuccessCriteriaHeadingsList.Row> rows = _headings.Rows();
            foreach (string gone in _boxes.Keys.Where(id => _headings.OpenRows.All(row => row.Id != id)).ToList()) _boxes.Remove(gone);
            // Only what changed is taken away or put in: a row that is being
            // clicked, or typed in, keeps its place on the screen.
            var wanted = rows.ToDictionary(row => row.Id, row => ShapeOf(row, isOn), StringComparer.Ordinal);
            foreach (ListViewItem item in _list.Items.Cast<ListViewItem>().ToList())
            {
                var (id, shape) = _drawn[item];
                if (wanted.TryGetValue(id, out string? now) && now == shape) continue;
                if (item.Content is Grid holder) holder.Children.Clear();
                _drawn.Remove(item);
                _list.Items.Remove(item);
            }
            for (int at = 0; at < rows.Count; at++)
            {
                if (at < _list.Items.Count && _drawn[(ListViewItem)_list.Items[at]].Id == rows[at].Id) continue;
                if (_list.Items.Cast<ListViewItem>().FirstOrDefault(other => _drawn[other].Id == rows[at].Id) is { } misplaced)
                {
                    _list.Items.Remove(misplaced);
                    _list.Items.Insert(at, misplaced);
                    continue;
                }
                ListViewItem item = NewItem(rows[at], isOn);
                _drawn[item] = (rows[at].Id, wanted[rows[at].Id]);
                _list.Items.Insert(at, item);
            }

            IReadOnlySet<string> selected = isOn ? _headings.SelectedRowIds() : new HashSet<string>();
            foreach (ListViewItem item in _list.Items.Cast<ListViewItem>()) item.IsSelected = selected.Contains(_drawn[item].Id);
            foreach (SuccessCriteriaHeadingsList.OpenRow row in _headings.OpenRows)
            {
                if (_boxes.TryGetValue(row.Id, out RefusedEntry? entry))
                    entry.Show(isOn && row.Repeats is { } repeated ? CourseSettingsWording.MyProgressHeadingRepeated(repeated) : null);
            }
            ShowTheSentences(isOn ? _headings.RepeatedHeadings : Array.Empty<string>());

            _list.IsEnabled = isOn;
            _add.IsEnabled = isOn;
            _remove.IsEnabled = isOn && _headings.CanRemove;
        }
        finally { _isDrawing = false; }
    }

    // ---- What the teacher does ---------------------------------------------------------

    /// <summary>One act on the list: what is typed is taken first, and the row it opened gets the keyboard.</summary>
    private void Act(Action act)
    {
        TakeWhatIsTyped();
        _leftByThePress = null;
        bool aBoxHadIt = RowWithTheKeyboard() is not null;
        act();
        Draw();
        if (_headings.RowBeingTyped is { } typed) TakeTheKeyboard(typed.Id);
        else if (aBoxHadIt && RowWithTheKeyboard() is null) _list.Focus(FocusState.Programmatic);
    }

    private void Rename(string heading)
    {
        Act(() => _headings.Rename(heading));
        // Marked already: its box takes the keyboard again.
        if (_headings.RowBeingTyped is null && _headings.Current is { } marked) TakeTheKeyboard(marked.Id);
    }

    private void TakeTheKeyboard(string id)
    {
        if (!_boxes.TryGetValue(id, out RefusedEntry? entry)) return;
        var box = (TextBox)entry.Box;
        // A row out of sight has not been made yet.
        if (_list.Items.Cast<ListViewItem>().FirstOrDefault(item => item.Content is Grid holder && holder.Children.Contains(entry)) is { } row)
            _list.ScrollIntoView(row);
        void Take()
        {
            if (box.Focus(FocusState.Programmatic)) box.SelectAll();
        }
        if (box.IsLoaded) { Take(); return; }
        void WhenLoaded(object sender, RoutedEventArgs args)
        {
            box.Loaded -= WhenLoaded;
            if (_boxes.TryGetValue(id, out RefusedEntry? now) && ReferenceEquals(now, entry)) Take();
        }
        box.Loaded += WhenLoaded;
    }

    private void RowsWereChosen()
    {
        if (_isDrawing || !_switch.IsOn) return;
        TakeWhatIsTyped();
        _leftByThePress = null;   // the click ends that edit itself
        _headings.Select(_list.SelectedItems.OfType<ListViewItem>().Where(_drawn.ContainsKey).Select(item => _drawn[item].Id).ToList());
        // Not from inside the list's own change of selection.
        DrawSoon();
    }

    private void DrawSoon()
    {
        if (_isDrawnAgainSoon) return;
        _isDrawnAgainSoon = _list.DispatcherQueue.TryEnqueue(() =>
        {
            _isDrawnAgainSoon = false;
            Draw();
        });
    }

    /// <summary>
    /// A press on another row takes the keyboard from the box before the
    /// click is one. Ending the edit then would move the rows from under the
    /// pointer, so it waits for the press to end, one way or another.
    /// </summary>
    private void FollowThePress()
    {
        _list.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, _) => _isPressed = true), handledEventsToo: true);
        var ended = new PointerEventHandler((_, _) => ThePressEnded());
        _list.AddHandler(UIElement.PointerReleasedEvent, ended, handledEventsToo: true);
        _list.AddHandler(UIElement.PointerCanceledEvent, ended, handledEventsToo: true);
        _list.AddHandler(UIElement.PointerCaptureLostEvent, ended, handledEventsToo: true);
        _list.AddHandler(UIElement.PointerExitedEvent, ended, handledEventsToo: true);
    }

    private void ThePressEnded()
    {
        if (!_isPressed) return;
        _isPressed = false;
        // After the list has said which rows were chosen, if any were.
        _list.DispatcherQueue.TryEnqueue(() =>
        {
            if (_isPressed || _leftByThePress is not { } left) return;
            _leftByThePress = null;
            EndTheEditOf(left);
        });
    }

    private void BoxWasLeft(string id)
    {
        if (!_boxes.ContainsKey(id)) return;
        TakeWhatIsTyped();
        if (_isPressed)
        {
            _leftByThePress = id;
            return;
        }
        // Another app in front, or a menu: the row goes on being typed in.
        if (_list.XamlRoot is not { } root || FocusManager.GetFocusedElement(root) is not DependencyObject now || MainWindow.IsInTheMenus(now)) return;
        if (_boxes.TryGetValue(id, out RefusedEntry? entry) && entry.Box.FocusState != FocusState.Unfocused) return;
        EndTheEditOf(id);
    }

    private void EndTheEditOf(string id)
    {
        _headings.EndEdit(id);
        // Left for a marked row's box: that row is the one highlighted.
        if (RowWithTheKeyboard() is { } now) _headings.BoxTookTheKeyboard(now.Row);
        Draw();
    }

    private void BoxKeyDown(string id, KeyRoutedEventArgs args)
    {
        if (args.Key is not (VirtualKey.Enter or VirtualKey.Escape)) return;
        args.Handled = true;
        TakeWhatIsTyped();
        if (args.Key == VirtualKey.Enter) _headings.EndEdit(id);
        else _headings.CancelEdit(id);
        Draw();
        // A row that is a row again: the list has the keyboard, as before the edit.
        if (_headings.OpenRows.All(row => row.Id != id)) _list.Focus(FocusState.Programmatic);
    }

    private void ListKeyDown(object sender, KeyRoutedEventArgs args)
    {
        // While a row is typed in, Delete belongs to the text.
        if (args.Key != VirtualKey.Delete || !_list.IsEnabled || args.OriginalSource is TextBox) return;
        args.Handled = true;
        if (_remove.IsEnabled) Act(_headings.RemoveSelected);
    }

    /// <summary>
    /// F2 opens the one selected heading for typing, as Rename in its menu does,
    /// or does nothing (ruling 223.17). Spent before anything is asked, and on
    /// its way down, or the Course menu's F2 would rename the COURSE.
    /// </summary>
    private void ListPreviewKeyDown(object sender, KeyRoutedEventArgs args)
    {
        if (args.Key != VirtualKey.F2) return;
        args.Handled = true;
        // A key held down asks once; in a row being typed in it does nothing.
        if (args.KeyStatus.WasKeyDown || !_list.IsEnabled || args.OriginalSource is TextBox) return;
        if (_list.SelectedItems.Count != 1 || DialogGate.Holds(_list.XamlRoot, "F2")) return;
        if (_list.SelectedItems[0] is not ListViewItem item || !_drawn.TryGetValue(item, out var drawn)) return;
        if (RowOf(drawn.Id) is not { IsPlaceholder: false } row) return;
        // A marked row is open already: its box takes the keyboard again.
        if (row.Open is { } open) TakeTheKeyboard(open.Id);
        else Rename(row.Name);
    }

    private void RenameTheRowOf(DependencyObject? tapped)
    {
        for (DependencyObject? at = tapped; at is not null; at = VisualTreeHelper.GetParent(at))
        {
            if (at is TextBox) return;
            if (at is not ListViewItem item) continue;
            if (_drawn.TryGetValue(item, out var row) && RowOf(row.Id) is { IsPlaceholder: false } heading) Rename(heading.Name);
            return;
        }
    }

    // ---- Drawing -----------------------------------------------------------------------

    private SuccessCriteriaHeadingsList.Row? RowOf(string id) => _headings.Rows().FirstOrDefault(row => row.Id == id);

    /// <summary>What decides how a row is drawn; a box's own text is not part of it.</summary>
    private static string ShapeOf(SuccessCriteriaHeadingsList.Row row, bool isOn) =>
        row.Open is { } open && isOn ? "box|" + open.Id
        : (isOn && !row.IsPlaceholder ? "row|" : "grey|") + (row.Open?.Text ?? row.Name);

    private ListViewItem NewItem(SuccessCriteriaHeadingsList.Row row, bool isOn)
    {
        var item = new ListViewItem
        {
            MinHeight = 32,
            Padding = new Thickness(8, 0, 4, 0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            IsHitTestVisible = !row.IsPlaceholder,
            IsTabStop = !row.IsPlaceholder,
        };
        string name = row.Open?.Text ?? row.Name;
        AutomationProperties.SetAutomationId(item, "successCriteriaHeading:" + (row.Open is { Original: null } ? "" : row.Name));
        AutomationProperties.SetName(item, name.Length > 0 ? name : CourseSettingsWording.MyProgressHeadingsLabel);
        if (row.Open is { } open && isOn)
        {
            // The box is kept from one drawing to the next, in a holder that is not.
            RefusedEntry entry = BoxFor(open);
            (entry.Parent as Panel)?.Children.Remove(entry);
            var holder = new Grid();
            holder.Children.Add(entry);
            item.Content = holder;
            item.Padding = new Thickness(0);
            return item;
        }
        var text = new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        if (!isOn || row.IsPlaceholder) text.Foreground = (Brush)Application.Current.Resources["TextFillColorDisabledBrush"];
        item.Content = text;
        if (isOn && !row.IsPlaceholder) item.ContextFlyout = RowMenu(row.Name);
        return item;
    }

    private RefusedEntry BoxFor(SuccessCriteriaHeadingsList.OpenRow open)
    {
        if (_boxes.TryGetValue(open.Id, out RefusedEntry? kept)) return kept;
        string id = open.Id;
        // As high as the row it stands in, so no row moves.
        var box = new TextBox { Text = open.Text, MinHeight = 30, Height = 30, Padding = new Thickness(8, 3, 6, 3), IsSpellCheckEnabled = false };
        AutomationProperties.SetAutomationId(box, "successCriteriaHeadingField");
        AutomationProperties.SetName(box, CourseSettingsWording.MyProgressHeadingsLabel);
        box.TextChanged += (_, _) =>
        {
            if (!_boxes.ContainsKey(id)) return;
            _headings.Type(box.Text, id);
            Draw();
        };
        box.GotFocus += (_, _) =>
        {
            _headings.BoxTookTheKeyboard(id);
            DrawSoon();
        };
        box.LostFocus += (_, _) => BoxWasLeft(id);
        box.KeyDown += (_, args) => BoxKeyDown(id, args);
        var entry = new RefusedEntry(box, sentenceId: null);
        _boxes[id] = entry;
        return entry;
    }

    /// <summary>Rename for one row only, then Remove for every row the menu is for: those selected, when the row clicked is one of them.</summary>
    private MenuFlyout RowMenu(string heading)
    {
        var menu = new MenuFlyout();
        bool offersRename = false, renamesOnceClosed = false;
        menu.Opening += (_, _) =>
        {
            renamesOnceClosed = false;
            List<string> rows = _headings.Selected.Contains(heading) ? _headings.Selected.ToList() : new List<string> { heading };
            menu.Items.Clear();
            offersRename = rows.Count == 1;
            if (offersRename)
            {
                // The key is the list's own; the menu shows it (ruling 223.17).
                var rename = new MenuFlyoutItem { Text = "Rename" };
                rename.KeyboardAcceleratorTextOverride = "F2";
                AutomationProperties.SetAutomationId(rename, "renameSuccessCriteriaHeading");
                rename.Click += (_, _) => Rename(heading);
                menu.Items.Add(rename);
                menu.Items.Add(new MenuFlyoutSeparator());
            }
            var remove = new MenuFlyoutItem { Text = "Remove" };
            AutomationProperties.SetAutomationId(remove, "removeSuccessCriteriaHeadingFromTheMenu");
            remove.Click += (_, _) => Act(() => _headings.RemoveFromTheRowMenu(rows));
            menu.Items.Add(remove);
        };
        // The open menu is drawn outside the list, so it hears F2 itself: what
        // it shows beside Rename, and nothing where it has no Rename. The row is
        // opened once the menu has closed and given the keyboard back, or the
        // menu would take it from the new box.
        KeyEventHandler heard = (_, args) =>
        {
            if (args.Key != VirtualKey.F2) return;
            args.Handled = true;
            if (!offersRename || args.KeyStatus.WasKeyDown) return;
            renamesOnceClosed = true;
            menu.Hide();
        };
        menu.Opened += (_, _) => FormBuilders.HearKeysIn(menu.Items[0], heard);
        menu.Closed += (_, _) =>
        {
            if (!renamesOnceClosed) return;
            renamesOnceClosed = false;
            Rename(heading);
        };
        // An empty menu does not open, so it is never empty.
        menu.Items.Add(new MenuFlyoutItem { Text = "Remove" });
        return menu;
    }

    private void ShowTheSentences(IReadOnlyList<string> repeated)
    {
        // Before the sentences: one said in a panel put away is heard by no one.
        _sentences.Visibility = repeated.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        while (_sentences.Children.Count > repeated.Count) _sentences.Children.RemoveAt(_sentences.Children.Count - 1);
        for (int at = 0; at < repeated.Count; at++)
        {
            if (at == _sentences.Children.Count) _sentences.Children.Add(RefusedEntry.NewSentence("successCriteriaHeadingRepeated"));
            RefusedEntry.Say((TextBlock)_sentences.Children[at], CourseSettingsWording.MyProgressHeadingRepeated(repeated[at]));
        }
    }

    private static Button IconButton(string glyph, string name, string automationId)
    {
        var button = new Button
        {
            Content = new FontIcon { Glyph = glyph, FontSize = 12 },
            MinWidth = 28,
            MinHeight = 24,
            Padding = new Thickness(0),
            // A click leaves the keyboard in the row being typed in, so that − acts on that row.
            AllowFocusOnInteraction = false,
        };
        ToolTipService.SetToolTip(button, name);
        AutomationProperties.SetName(button, name);
        AutomationProperties.SetAutomationId(button, automationId);
        return button;
    }
}
