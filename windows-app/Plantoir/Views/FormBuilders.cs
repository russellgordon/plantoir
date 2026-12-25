using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using System.Threading.Tasks;
using Microsoft.UI.Xaml.Automation;
using Plantoir.Core.Catalogs;
using RollOverAddressWord = Plantoir.Core.Assist.RollOverAddressWord;
using Plantoir.Core.Models;
using Plantoir.Services;

namespace Plantoir.Views;

/// <summary>
/// The shared form vocabulary: section headers, quiet "e.g." captions,
/// orange warnings, recessed sample boxes, list editors. One place, so a
/// setting and its preview always read the same way.
/// </summary>
public static class FormBuilders
{
    public static TextBlock SectionHeader(string title, string? caption = null)
    {
        var panel = new StackPanel { Spacing = 2, Margin = new Thickness(0, 18, 0, 4) };
        var header = new TextBlock
        {
            Text = title,
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
        };
        if (caption is null) return header;
        return header;   // caption callers use SectionHeaderWithCaption
    }

    public static UIElement SectionHeaderWithCaption(string title, string? caption)
    {
        var panel = new StackPanel { Spacing = 2, Margin = new Thickness(0, 18, 0, 4) };
        panel.Children.Add(new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeights.SemiBold });
        if (caption is not null) panel.Children.Add(ExampleCaption(caption));
        return panel;
    }

    /// <summary>Quiet guidance under a control — never embedded in its label.</summary>
    public static TextBlock ExampleCaption(string text) => new()
    {
        Text = text,
        FontSize = 12,
        TextWrapping = TextWrapping.Wrap,
        Opacity = 0.7,
    };

    /// <summary>
    /// The explanation under a dialog's title (#491 item 3; the mac's two-line
    /// <c>SheetTitle</c>): FIRST in the dialog's content, in the secondary text
    /// colour at body size, so the five dialogs that carry one — Add Section,
    /// Keep a Copy for Reference, Class Dates, Special Folders and a
    /// credential request — read as one shape under WinUI's own title, which
    /// stays a plain string everywhere (DialogTitleScanTests). Before, each
    /// drew its own: 12 at 70% opacity, 13 at 80%, the default at 70%, and Keep
    /// a Copy's at the BOTTOM.
    /// </summary>
    public static TextBlock DialogExplanation(string text) => new()
    {
        Text = text,
        FontSize = 14,
        TextWrapping = TextWrapping.Wrap,
        MaxWidth = 460,
        HorizontalAlignment = HorizontalAlignment.Left,
        Margin = new Thickness(0, 0, 0, 12),
        Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
    };

    /// <summary>Orange: worth a second look, but the control still does what it says.</summary>
    public static TextBlock WarningCaption(string text) => new()
    {
        Text = text,
        FontSize = 12,
        TextWrapping = TextWrapping.Wrap,
        Foreground = (Brush)Application.Current.Resources["SystemFillColorCautionBrush"],
    };

    /// <summary>Rendered previews sit in a recessed rounded box — illustrations, not settings.</summary>
    public static Border SampleBox(UIElement content) => new()
    {
        Child = content,
        Background = (Brush)Application.Current.Resources["CardBackgroundFillColorSecondaryBrush"],
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(14, 10, 14, 10),
        Margin = new Thickness(8, 4, 8, 0),
        HorizontalAlignment = HorizontalAlignment.Stretch,
    };

    /// <summary>
    /// A label above its control, and the label is the control's accessible
    /// name too. Without it a switch built with empty On/Off content (every
    /// ToggleSwitch here) had NO name at all, so a screen reader said only
    /// "toggle switch, off" and the teacher could not tell which setting it
    /// was — found by the #426 empty-name UiFact on the v1.4.3 cut. An
    /// explicitly set name wins; LabeledBy keeps the label and the control
    /// tied together for assistive technology as well.
    /// </summary>
    public static StackPanel LabeledRow(string label, FrameworkElement control)
    {
        var panel = new StackPanel { Spacing = 4, Margin = new Thickness(0, 6, 0, 0) };
        var text = new TextBlock { Text = label, FontSize = 13 };
        panel.Children.Add(text);
        panel.Children.Add(control);
        // A box that can be refused is named itself, not what it is drawn in (#1154).
        if (((control as RefusedEntry)?.Box ?? control as Control) is { } named)
        {
            AutomationProperties.SetLabeledBy(named, text);
            if (string.IsNullOrWhiteSpace(AutomationProperties.GetName(named)))
                AutomationProperties.SetName(named, label);
        }
        return panel;
    }

    // ---- The keyboard when a form is drawn again ---------------------------

    /// <summary>What a list's panel carries as its Tag: the list's title, and what gives the list the keyboard.</summary>
    private sealed record KeyboardOfAList(string Title, Action Take);

    /// <summary>The title of the folder or file list with the keyboard, or null: asked before the form is drawn again.</summary>
    public static string? ListWithTheKeyboard(Panel form)
    {
        if (form.XamlRoot is not { } root) return null;
        for (var at = FocusManager.GetFocusedElement(root) as DependencyObject; at is not null; at = VisualTreeHelper.GetParent(at))
        {
            if (at is StackPanel { Tag: KeyboardOfAList list }) return list.Title;
        }
        return null;
    }

    /// <summary>After the form was drawn again: the keyboard goes to the list now in that one's place.</summary>
    public static void GiveTheKeyboardToTheList(Panel form, string title)
    {
        foreach (UIElement drawn in form.Children)
        {
            if (drawn is StackPanel { Tag: KeyboardOfAList list } && list.Title == title)
            {
                list.Take();
                return;
            }
        }
    }

    // ---- F2 in a list (ruling 222.10) ------------------------------------

    /// <summary>F2 where nothing can be renamed: spent, or the Course menu's F2 would rename the COURSE.</summary>
    internal static void SpendF2(object sender, KeyRoutedEventArgs args)
    {
        if (args.Key == Windows.System.VirtualKey.F2) args.Handled = true;
    }

    /// <summary>
    /// Gives <paramref name="heard"/> the keys pressed in an open menu or note,
    /// which is drawn outside the list it belongs to. Asked each time it opens,
    /// with something drawn in it. On its presenter, and on the popup round
    /// that: a note with nothing in it to press leaves the keyboard on the
    /// popup itself.
    /// </summary>
    internal static void HearKeysIn(UIElement inside, KeyEventHandler heard)
    {
        void Hear(UIElement element)
        {
            // The same presenter comes back at the next opening: heard once.
            element.PreviewKeyDown -= heard;
            element.PreviewKeyDown += heard;
        }
        for (DependencyObject? at = inside; at is not null; at = VisualTreeHelper.GetParent(at))
        {
            if (at is not (FlyoutPresenter or MenuFlyoutPresenter)) continue;
            var presenter = (UIElement)at;
            Hear(presenter);
            foreach (var popup in VisualTreeHelper.GetOpenPopupsForXamlRoot(inside.XamlRoot))
            {
                if (popup.Child == presenter) Hear(popup);
            }
            return;
        }
    }

    // ---- Protected rows -------------------------------------------------

    /// <summary>
    /// The width a blocked row's ⓘ flyout is given, in effective pixels.
    ///
    /// <para>A FIXED width, with the text wrapping inside it. A flyout whose
    /// text only has a maximum is measured as ONE line and truncates: the mac
    /// shipped exactly that and it passed every unit test, showing "Each
    /// section needs at least one folder for it…". Sized against
    /// <see cref="SpecialNames.LastGradedFolderBlocked"/>, the longest
    /// sentence there is — a test names it, so a future longer one fails
    /// rather than quietly becoming the case nobody checked.</para>
    /// </summary>
    public const double BlockedReasonFlyoutWidth = 300;

    /// <summary>
    /// The ⓘ on a row the course needs, with the flyout saying why and naming
    /// the switch to turn off first. It stands outside the greyed control,
    /// which in WinUI shows no tooltip and takes no focus.
    ///
    /// <para><paramref name="onShown"/> is how the refusal reaches the
    /// activity trail — "I could not remove the folder" is a report support
    /// will receive, and the line says which rule refused.</para>
    /// </summary>
    public static Button BlockedReasonButton(string reason, string display, Action? onShown = null, string cannotBe = "removed")
    {
        var button = new Button
        {
            Content = new FontIcon { Glyph = Glyphs.Info, FontSize = 12 },
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            MinWidth = 28,
            MinHeight = 24,
            Padding = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        ToolTipService.SetToolTip(button, $"Why “{display}” cannot be {cannotBe}");
        AutomationProperties.SetAutomationId(button, "blockedReason:" + display);
        AutomationProperties.SetName(button, $"Why {display} cannot be {cannotBe}");

        var text = new TextBlock
        {
            Text = reason,
            TextWrapping = TextWrapping.Wrap,
            Width = BlockedReasonFlyoutWidth,
        };
        AutomationProperties.SetAutomationId(text, "blockedReasonText");
        var flyout = new Flyout { Content = text };
        button.Flyout = flyout;
        flyout.Opened += (_, _) => HearKeysIn(text, SpendF2);
        if (onShown is not null) flyout.Opened += (_, _) => onShown();
        return button;
    }

    /// <summary>
    /// A folder/file list editor: rows with remove buttons and an add field
    /// whose + is always enabled (empty input is simply ignored). ".md" is
    /// never shown, always stored; "Media" is reserved for the toolchain.
    ///
    /// <para><paramref name="onRemoved"/> and <paramref name="onAdded"/> are
    /// how Course Settings records an exclusion and its undoing. They fire
    /// AFTER the list has changed, with the stored name (extension included),
    /// and only when something really moved — the wizard passes neither,
    /// because a course that does not exist yet has nothing to exclude
    /// from.</para>
    ///
    /// <para><paramref name="protectionFor"/> says which rows the course needs:
    /// − is greyed for those, and any other goes at once, asking nothing
    /// (<c>specialNames.neededItemsAreGreyed</c>). <b>It is not optional in spirit.</b> An
    /// editor wired to <paramref name="onRemoved"/> and given no protection
    /// makes every removal permanent — the name goes into
    /// <c>excluded_items</c>, which the build treats as authoritative — so
    /// removing "All Classes" would quietly stop the next-class button and the
    /// schedule publishing anything.</para>
    /// </summary>
    public static StackPanel StringListEditor(string title, bool hidesMarkdownExtension,
                                              Func<List<string>> get, Action<List<string>> set,
                                              Action changed,
                                              Action<string>? onRemoved = null,
                                              Action<string>? onAdded = null,
                                              Func<string, ItemProtection>? protectionFor = null,
                                              Action<string, string>? onRemovalBlocked = null,
                                              Action<string>? onRenameRequested = null,
                                              Func<string, ItemProtection>? protectionWhenActedOn = null,
                                              Action<Action>? givesRedraw = null,
                                              Func<bool>? renameCanBeUsed = null,
                                              Action<Action>? givesRenameLook = null)
    {
        // Every way to Rename… asks once more at the press: the folder it moves
        // may be on a drive that is not connected (#1068, ruling 225.5).
        bool CanRename() => renameCanBeUsed?.Invoke() ?? true;
        if (onRenameRequested is { } begin)
            onRenameRequested = folder => { if (CanRename()) begin(folder); };
        var pencils = new List<Button>();
        // The answer at the CLICK may need fresher facts than the drawing had
        // (Course Settings walks the disk again, #348); without one, the
        // drawing's own rule is asked again.
        protectionWhenActedOn ??= protectionFor;
        var panel = new StackPanel { Spacing = 6, Margin = new Thickness(0, 8, 0, 0) };
        panel.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 13 });

        // A TABLE with a selection, +/− at its lower left (#269, mac #266):
        // − removes the SELECTED row, Delete does the same, + asks for a name
        // in a small flyout. Replaces a − on every row and an always-visible
        // add field. Single selection only — removing several at once would
        // put several protection answers behind one gesture (rejected on the mac).
        var list = new ListView
        {
            SelectionMode = ListViewSelectionMode.Single,
            MaxHeight = 260,
            BorderThickness = new Thickness(1),
            BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
            CornerRadius = new CornerRadius(4),
        };
        AutomationProperties.SetAutomationId(list, "list:" + title);
        AutomationProperties.SetName(list, title);
        panel.Children.Add(list);
        var empty = new TextBlock { Text = "None", Opacity = 0.7, FontSize = 12, Margin = new Thickness(8, 4, 0, 4) };

        var addButton = new Button { Content = new FontIcon { Glyph = Glyphs.Add, FontSize = 12 }, MinWidth = 28, MinHeight = 24, Padding = new Thickness(0) };
        var removeButton = new Button { Content = new FontIcon { Glyph = Glyphs.Remove, FontSize = 12 }, MinWidth = 28, MinHeight = 24, Padding = new Thickness(0) };
        var neededAsDrawn = new HashSet<string>(StringComparer.Ordinal);

        string? Selected() => (list.SelectedItem as ListViewItem)?.Content is Grid { Tag: string item } ? item : null;

        // − is live for a selected row the course can do without, from the
        // protection the table was drawn with.
        void GreyRemove() => removeButton.IsEnabled = Selected() is { } item && !neededAsDrawn.Contains(item);
        list.SelectionChanged += (_, _) => GreyRemove();

        string Display(string item) =>
            hidesMarkdownExtension && item.EndsWith(".md", StringComparison.Ordinal) ? item[..^3] : item;

        // A removal draws every row again, so the keyboard's row is gone. It
        // goes back to the table, or to + when the table is left empty.
        void KeepTheKeyboardHere()
        {
            list.UpdateLayout();
            if (!list.Focus(FocusState.Programmatic)) addButton.Focus(FocusState.Programmatic);
        }

        // A row's own menu, the mac's: Rename… where renaming is offered, then
        // Remove behind a divider, left out for what the course needs while −
        // stays greyed (specialNames.neededItemsAreGreyed). It acts on the row
        // it was opened on, selected or not; Shift+F10 and the Menu key open it
        // on the row with the keyboard. A row that can do neither has no menu.
        MenuFlyout? RowMenu(string item, string display)
        {
            bool canRemove = !neededAsDrawn.Contains(item);
            bool canRename = onRenameRequested is not null && CanRename();
            if (!canRename && !canRemove) return null;
            var menu = new MenuFlyout();
            if (canRename)
            {
                // The key is the lists' own, below; the menu shows it (ruling 222.10).
                var rename = new MenuFlyoutItem { Text = "Rename…" };
                rename.KeyboardAcceleratorTextOverride = "F2";
                AutomationProperties.SetAutomationId(rename, $"rowMenuRename:{title}:{display}");
                rename.Click += (_, _) => onRenameRequested!(item);
                menu.Items.Add(rename);
            }
            if (canRemove)
            {
                if (menu.Items.Count > 0) menu.Items.Add(new MenuFlyoutSeparator());
                var remove = new MenuFlyoutItem { Text = "Remove" };
                AutomationProperties.SetAutomationId(remove, $"rowMenuRemove:{title}:{display}");
                bool chosen = false;
                remove.Click += (_, _) => chosen = true;
                // Carried out once the menu has closed and given the keyboard
                // back. Before that the form could be drawn again while the
                // menu still had it, and no list would have it afterwards.
                menu.Closed += (_, _) =>
                {
                    if (!chosen) return;
                    chosen = false;
                    Remove(item);
                    KeepTheKeyboardHere();
                };
                menu.Items.Add(remove);
            }
            // F2 here is what the menu shows beside "Rename…": the folder the
            // menu is for, as if that item were pressed. Without it, nothing.
            KeyEventHandler heard = (_, args) =>
            {
                if (args.Key != Windows.System.VirtualKey.F2) return;
                args.Handled = true;
                if (onRenameRequested is null || !CanRename() || args.KeyStatus.WasKeyDown) return;
                menu.Hide();
                onRenameRequested(item);
            };
            menu.Opened += (_, _) => HearKeysIn(menu.Items[0], heard);
            return menu;
        }

        void Rebuild()
        {
            string? selected = Selected();
            list.Items.Clear();
            neededAsDrawn.Clear();
            pencils.Clear();
            var items = get();
            empty.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (string item in items)
            {
                string display = Display(item);
                var row = new Grid { ColumnSpacing = 8, Tag = item };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(new TextBlock { Text = display, VerticalAlignment = VerticalAlignment.Center });

                // Captured only to decide what this row LOOKS like: a blocked
                // row carries its ⓘ, so the reason can be read before trying.
                var protection = protectionFor?.Invoke(item) ?? ItemProtection.Ordinary;
                var trailing = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
                if (onRenameRequested is not null)
                {
                    var rename = new Button
                    {
                        Content = new FontIcon { Glyph = Glyphs.Edit, FontSize = 12 },
                        Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                        BorderThickness = new Thickness(0),
                        MinWidth = 28,
                        MinHeight = 24,
                        Padding = new Thickness(0),
                        VerticalAlignment = VerticalAlignment.Center,
                    };
                    ToolTipService.SetToolTip(rename, $"Rename {display}…");
                    AutomationProperties.SetAutomationId(rename, "rename:" + display);
                    // Icon-only, so a screen reader needs the tooltip's words (#426).
                    AutomationProperties.SetName(rename, $"Rename {display}…");
                    string toRename = item;
                    rename.Click += (_, _) => onRenameRequested(toRename);
                    rename.IsEnabled = CanRename();
                    pencils.Add(rename);
                    trailing.Children.Add(rename);
                }
                if (protection.IsBlocked)
                {
                    neededAsDrawn.Add(item);
                    trailing.Children.Add(BlockedReasonButton(protection.Reason, display,
                        () => onRemovalBlocked?.Invoke(item, protection.Reason)));
                }
                Grid.SetColumn(trailing, 1);
                row.Children.Add(trailing);

                var entry = new ListViewItem { Content = row, MinHeight = 32, Padding = new Thickness(8, 0, 4, 0) };
                AutomationProperties.SetAutomationId(entry, $"row:{title}:{display}");
                AutomationProperties.SetName(entry, display);
                entry.ContextFlyout = RowMenu(item, display);
                list.Items.Add(entry);
                if (item == selected) list.SelectedItem = entry;
            }
            GreyRemove();
        }

        // The drive went or came back: the rows stay as they are, with their
        // selection and the keyboard, and only their Rename… changes.
        void ShowWhetherRenameCanBeUsed()
        {
            foreach (Button pencil in pencils) pencil.IsEnabled = CanRename();
            foreach (object at in list.Items)
            {
                if (at is ListViewItem { Content: Grid { Tag: string item } } entry)
                    entry.ContextFlyout = RowMenu(item, Display(item));
            }
        }

        // The one removal path, for −, Delete and the row's menu alike. Asked AGAIN at the
        // moment of acting: a row is drawn once and acted on much later, and
        // the answer moves underneath it (removing a graded folder from one
        // list changes whether the last one in ANOTHER list may go). A row
        // that became needed stays, nothing is said, and the table is drawn
        // again, now greyed.
        void RemoveSelected()
        {
            if (!list.IsEnabled || Selected() is not { } item) return;
            Remove(item);
        }

        void Remove(string item)
        {
            if (protectionWhenActedOn?.Invoke(item) is { IsBlocked: true })
            {
                Rebuild();
                return;
            }
            var updated = get();
            if (!updated.Remove(item)) return;
            set(updated);
            onRemoved?.Invoke(item);
            changed();
            Rebuild();
        }

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        ToolTipService.SetToolTip(addButton, hidesMarkdownExtension ? "Add new file…" : "Add new folder…");
        ToolTipService.SetToolTip(removeButton, "Remove the selected row");
        AutomationProperties.SetAutomationId(addButton, "add:" + title);
        AutomationProperties.SetName(addButton, hidesMarkdownExtension ? "Add new file" : "Add new folder");
        AutomationProperties.SetAutomationId(removeButton, "remove:" + title);
        AutomationProperties.SetName(removeButton, "Remove " + title);
        removeButton.Click += (_, _) => RemoveSelected();

        // Delete removes the selected row through the same path as −. A
        // disabled list ignores it: the mac found `.disabled` did not stop its
        // keys, so the handler asks rather than assuming WinUI does.
        list.KeyDown += (_, args) =>
        {
            if (args.Key != Windows.System.VirtualKey.Delete || !list.IsEnabled) return;
            args.Handled = true;
            if (!removeButton.IsEnabled) return;
            RemoveSelected();
            KeepTheKeyboardHere();
        };

        // A double-click renames, where renaming is offered (the mac's
        // primaryAction). One on the row's own buttons is theirs.
        if (onRenameRequested is not null)
        {
            list.DoubleTapped += (_, args) =>
            {
                if (!list.IsEnabled) return;
                for (var at = args.OriginalSource as DependencyObject; at is not null; at = VisualTreeHelper.GetParent(at))
                {
                    if (at is Microsoft.UI.Xaml.Controls.Primitives.ButtonBase) return;
                    if (at is not ListViewItem { Content: Grid { Tag: string item } }) continue;
                    args.Handled = true;
                    onRenameRequested(item);
                    return;
                }
            };
        }

        // + asks for a name in a flyout anchored to it, with the rules the add
        // field always had: .md appended to a file, Media refused, duplicates ignored.
        var field = new TextBox { PlaceholderText = hidesMarkdownExtension ? "New file name" : "New folder name", MinWidth = 220 };
        AutomationProperties.SetAutomationId(field, "addField:" + title);
        // A name of its own, the placeholder's words (the mac's, #1012, #1020).
        AutomationProperties.SetName(field, hidesMarkdownExtension ? "New file name" : "New folder name");
        var confirm = new Button { Content = "Add" };
        var addPanel = new StackPanel { Spacing = 8 };
        addPanel.Children.Add(field);
        addPanel.Children.Add(confirm);
        var addFlyout = new Flyout { Content = addPanel };
        addButton.Flyout = addFlyout;
        addFlyout.Opened += (_, _) => { field.Text = ""; field.Focus(FocusState.Programmatic); };

        // F2 renames the selected folder, and does nothing where there is none
        // to rename: a list of files, an empty list, no row selected (ruling
        // 222.10). It is spent every time, or the Course menu's F2 would open
        // Rename for the whole COURSE. On its way DOWN: Microsoft's order of
        // events puts PreviewKeyDown before every keyboard accelerator, and one
        // that is handled stops them. On the whole panel, so + and − are in it too.
        panel.PreviewKeyDown += (_, args) =>
        {
            if (args.Key != Windows.System.VirtualKey.F2) return;
            args.Handled = true;
            if (onRenameRequested is null || !list.IsEnabled) return;
            // A key held down asks once; the + flyout has the keyboard to itself.
            if (args.KeyStatus.WasKeyDown || addFlyout.IsOpen) return;
            if (Selected() is not { } item || DialogGate.Holds(list.XamlRoot, "F2")) return;
            onRenameRequested(item);
        };
        // The + flyout is drawn outside the panel: F2 on its field or its Add
        // button renames neither the folder nor the course.
        addPanel.PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Windows.System.VirtualKey.F2) args.Handled = true;
        };

        void Add()
        {
            string name = field.Text.Trim();
            addFlyout.Hide();
            if (name.Length == 0) return;
            // Case-INSENSITIVE, because the filesystem is: "media" typed here
            // was accepted and then collided with the folder Plantoir links in.
            if (string.Equals(name, "Media", StringComparison.OrdinalIgnoreCase)) return;
            if (hidesMarkdownExtension && !name.EndsWith(".md", StringComparison.Ordinal)) name += ".md";
            var items = get();
            if (items.Contains(name)) return;
            items.Add(name);
            set(items);
            onAdded?.Invoke(name);
            changed();
            Rebuild();
        }
        confirm.Click += (_, _) => Add();
        field.KeyDown += (_, args) =>
        {
            if (args.Key == Windows.System.VirtualKey.Enter) { Add(); args.Handled = true; }
        };

        buttons.Children.Add(addButton);
        buttons.Children.Add(removeButton);
        panel.Children.Add(empty);
        panel.Children.Add(buttons);
        Rebuild();
        givesRedraw?.Invoke(Rebuild);
        givesRenameLook?.Invoke(ShowWhetherRenameCanBeUsed);
        panel.Tag = new KeyboardOfAList(title, KeepTheKeyboardHere);
        return panel;
    }

    /// <summary>
    /// Membership toggles over the sidebar items. Legacy members that no
    /// longer exist are preserved untouched — never "cleaned" on save.
    ///
    /// <para><paramref name="protectionFor"/> guards an UNTICK the same way
    /// the list editor guards a removal. A box that must stay ticked is greyed
    /// and an ⓘ beside it says why: the Marks list is where the last graded folder
    /// would otherwise be un-ticked into an empty pool, which shows every
    /// expectation as never evaluated and reads as a bug in the coverage map
    /// rather than a choice the teacher made.</para>
    /// </summary>
    public static StackPanel MembershipToggleList(string title, IReadOnlyList<string> allItems,
                                                  Func<List<string>> get, Action<List<string>> set,
                                                  Action changed,
                                                  Func<string, ItemProtection>? protectionFor = null,
                                                  Action<string, string>? onRemovalBlocked = null,
                                                  Func<string, ItemProtection>? protectionWhenActedOn = null)
    {
        protectionWhenActedOn ??= protectionFor;
        var panel = new StackPanel { Spacing = 4, Margin = new Thickness(0, 8, 0, 0) };
        // Its rows cannot be renamed (ruling 222.10).
        panel.PreviewKeyDown += SpendF2;
        panel.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 13 });
        if (allItems.Count == 0)
        {
            panel.Children.Add(new TextBlock { Text = "No folders or files defined yet.", Opacity = 0.7, FontSize = 12 });
            return panel;
        }
        var members = get();
        // Each row's own answer moves with every other row's tick: a second
        // folder ticked frees the first, one unticked greys the one left.
        var redraws = new List<Action>();
        void RedrawEveryRow()
        {
            foreach (Action redraw in redraws) redraw();
        }
        foreach (string item in allItems)
        {
            string display = item.EndsWith(".md", StringComparison.Ordinal) ? item[..^3] : item;
            var check = new CheckBox { Content = display, IsChecked = members.Contains(item), MinHeight = 30 };
            // Prefixed with the LIST, because three of these are on the
            // Course Settings page at once -- Hide, Expandable and Marks --
            // and a bare "member:Tasks" matches all three. Found by driving
            // the real app, where the ambiguity made the marks list look as
            // though it were offering files it was not.
            AutomationProperties.SetAutomationId(check, $"member:{title}:{display}");

            var row = new Grid { ColumnSpacing = 4 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(check);

            // Re-read on every interaction rather than closing over the value:
            // ticking a SECOND folder is exactly what un-blocks the first, and a
            // captured answer would still refuse.
            Button? reasonButton = null;
            void RefreshReason()
            {
                var protection = protectionFor?.Invoke(item) ?? ItemProtection.Ordinary;
                bool wanted = protection.IsBlocked && check.IsChecked == true;
                check.IsEnabled = !wanted;
                if (wanted && reasonButton is null)
                {
                    reasonButton = BlockedReasonButton(protection.Reason, display,
                        () => onRemovalBlocked?.Invoke(item, protection.Reason), cannotBe: "unticked");
                    Grid.SetColumn(reasonButton, 1);
                    row.Children.Add(reasonButton);
                }
                else if (!wanted && reasonButton is not null)
                {
                    row.Children.Remove(reasonButton);
                    reasonButton = null;
                }
            }

            // Putting a tick back re-enters Checked. Without this guard that
            // would write the config -- and on a course whose marks pool had
            // never been set, it would materialise one.
            bool puttingItBack = false;

            check.Checked += (_, _) =>
            {
                if (puttingItBack) return;
                var updated = get();
                if (!updated.Contains(item)) updated.Add(item);
                set(updated);
                changed();
                RedrawEveryRow();
            };
            check.Unchecked += (_, _) =>
            {
                var protection = protectionWhenActedOn?.Invoke(item) ?? ItemProtection.Ordinary;
                if (protection.IsBlocked)
                {
                    puttingItBack = true;
                    check.IsChecked = true;
                    puttingItBack = false;
                    // Needed since it was drawn: drawn again, now greyed.
                    RedrawEveryRow();
                    return;
                }
                var updated = get();
                updated.Remove(item);
                set(updated);
                changed();
                RedrawEveryRow();
            };

            RefreshReason();
            redraws.Add(RefreshReason);
            panel.Children.Add(row);
        }
        return panel;
    }

    /// <summary>
    /// Hide and Expandable as ONE table with two checkbox columns —
    /// Hide | Expandable | Folder or file (#269, mac #266; Russell's choice) —
    /// so a folder's two sidebar settings sit on one row. Each column writes
    /// only its own list. Rows are de-duplicated by exact name: the lists are
    /// by name, so a shared and a per-section folder of one name could only
    /// ever flip together. Each checkbox has its OWN accessible name ("Hide
    /// Tasks", "Expandable: Tasks"); Space on a focused checkbox flips it
    /// through the same handler as a click, and the row's context menu offers
    /// both.
    /// </summary>
    public static StackPanel SidebarVisibilityTable(IReadOnlyList<string> allItems,
        Func<List<string>> getHidden, Action<List<string>> setHidden,
        Func<List<string>> getExpandable, Action<List<string>> setExpandable,
        Action changed)
    {
        var panel = new StackPanel { Spacing = 2, Margin = new Thickness(0, 8, 0, 0) };
        AutomationProperties.SetAutomationId(panel, "sidebarVisibilityTable");
        // Its rows cannot be renamed (ruling 222.10).
        panel.PreviewKeyDown += SpendF2;
        var items = allItems.Distinct(StringComparer.Ordinal).ToList();
        if (items.Count == 0)
        {
            panel.Children.Add(new TextBlock { Text = "No folders or files defined yet.", Opacity = 0.7, FontSize = 12 });
            return panel;
        }

        Grid Row()
        {
            var grid = new Grid { ColumnSpacing = 8 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(88) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            return grid;
        }

        var header = Row();
        foreach (var (text, column) in new[] { ("Hide", 0), ("Expandable", 1), ("Folder or file", 2) })
        {
            var cell = new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, FontSize = 12 };
            Grid.SetColumn(cell, column);
            header.Children.Add(cell);
        }
        panel.Children.Add(header);

        void Toggle(Func<List<string>> get, Action<List<string>> set, string item, bool on)
        {
            var updated = get();
            if (on && !updated.Contains(item)) updated.Add(item);
            if (!on) updated.Remove(item);
            set(updated);
            changed();
        }

        foreach (string item in items)
        {
            string display = item.EndsWith(".md", StringComparison.Ordinal) ? item[..^3] : item;
            var row = Row();
            var hide = new CheckBox { IsChecked = getHidden().Contains(item), MinWidth = 0, MinHeight = 28 };
            var expand = new CheckBox { IsChecked = getExpandable().Contains(item), MinWidth = 0, MinHeight = 28 };
            AutomationProperties.SetName(hide, "Hide " + display);
            AutomationProperties.SetName(expand, "Expandable: " + display);
            AutomationProperties.SetAutomationId(hide, "hide:" + display);
            AutomationProperties.SetAutomationId(expand, "expandable:" + display);
            hide.Checked += (_, _) => Toggle(getHidden, setHidden, item, true);
            hide.Unchecked += (_, _) => Toggle(getHidden, setHidden, item, false);
            expand.Checked += (_, _) => Toggle(getExpandable, setExpandable, item, true);
            expand.Unchecked += (_, _) => Toggle(getExpandable, setExpandable, item, false);
            Grid.SetColumn(expand, 1);
            var name = new TextBlock { Text = display, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(name, 2);
            row.Children.Add(hide);
            row.Children.Add(expand);
            row.Children.Add(name);

            var hideItem = new ToggleMenuFlyoutItem { Text = "Hide in the Sidebar" };
            var expandItem = new ToggleMenuFlyoutItem { Text = "Expandable in the Sidebar" };
            hideItem.Click += (_, _) => hide.IsChecked = hideItem.IsChecked;
            expandItem.Click += (_, _) => expand.IsChecked = expandItem.IsChecked;
            var menu = new MenuFlyout();
            menu.Items.Add(hideItem);
            menu.Items.Add(expandItem);
            menu.Opening += (_, _) => { hideItem.IsChecked = hide.IsChecked == true; expandItem.IsChecked = expand.IsChecked == true; };
            menu.Opened += (_, _) => HearKeysIn(hideItem, SpendF2);
            row.ContextFlyout = menu;
            row.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);   // so a right-click anywhere on the row lands
            panel.Children.Add(row);
        }
        return panel;
    }

    /// <summary>
    /// The box for a club's short label: it takes no 13th character
    /// (<see cref="ClubShortLabel"/>; TextBox.MaxLength counts UTF-16 units,
    /// so an emoji would be two). Text that Plantoir itself puts there is
    /// <paramref name="setting"/>'s and is never cut, and neither is a text the
    /// box has already held: the box's own Undo arrives here as typing does.
    /// </summary>
    public static TextBox ClubShortLabelBox(string text, Func<string>? setting = null)
    {
        var box = new TextBox { Text = text };
        var held = new HashSet<string>(StringComparer.Ordinal) { text };
        // What the box is to hold instead of what was just put in it, and where the caret goes.
        (string Kept, int Caret)? instead = null;
        box.BeforeTextChanging += (_, args) =>
        {
            instead = null;
            string typed = args.NewText;
            if (held.Contains(typed)) return;
            if (setting is not null && typed == setting())
            {
                held.Add(typed);
                return;
            }
            // The box still has its text from before the edit, but its caret is
            // already where the edit puts it (measured, 2026-12-23).
            string afterTheCaret = typed[Math.Min(typed.Length, box.SelectionStart + box.SelectionLength)..];
            string kept = ClubShortLabel.Held(typed, box.Text, afterTheCaret);
            if (kept == typed)
            {
                held.Add(typed);
                return;
            }
            if (kept == box.Text) args.Cancel = true;   // the typing is not taken, and the caret stays
            else instead = (kept, kept.EndsWith(afterTheCaret, StringComparison.Ordinal) ? kept.Length - afterTheCaret.Length : kept.Length);
        };
        // Raised before the text is drawn: a longer paste shows only what fits.
        box.TextChanging += (_, _) =>
        {
            if (instead is not { } put) return;
            instead = null;
            box.Text = put.Kept;
            box.SelectionStart = put.Caret;
        };
        return box;
    }

    /// <summary>
    /// The box for the short word in a new website's address (#915): letters
    /// and digits, capitals made small, at most twelve
    /// (<see cref="RollOverAddressWord.Settled(string, string)"/>), settled
    /// before the text is drawn, so the box and the word are never apart. A
    /// letter typed into a full box is refused where it is typed.
    /// </summary>
    public static TextBox AddressWordBox(string word)
    {
        var box = new TextBox { Text = word, IsSpellCheckEnabled = false, IsTextPredictionEnabled = false };
        // What the box is to hold instead of what was just put in it, and where the caret goes.
        (string Kept, int Caret)? instead = null;
        box.BeforeTextChanging += (_, args) =>
        {
            instead = null;
            string typed = args.NewText;
            // The caret is already where the edit puts it (as in ClubShortLabelBox).
            int caret = Math.Min(typed.Length, box.SelectionStart + box.SelectionLength);
            (string before, string after) = RollOverAddressWord.Settled(typed[..caret], typed[caret..]);
            string kept = before + after;
            if (kept == typed) return;
            if (kept == box.Text) args.Cancel = true;   // the typing is not taken, and the caret stays
            else instead = (kept, before.Length);
        };
        box.TextChanging += (_, _) =>
        {
            if (instead is not { } put) return;
            instead = null;
            box.Text = put.Kept;
            box.SelectionStart = put.Caret;
        };
        return box;
    }

    /// <summary>Preset menu + one-emoji field + a hint at the system panel (Win+.).</summary>
    public static StackPanel EmojiChoiceField(string label, Func<string> get, Action<string> set, Action changed,
                                              Action<TextBox, Action>? follow = null)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var field = new TextBox
        {
            Text = get(),
            Width = 52,
            TextAlignment = TextAlignment.Center,
            MaxLength = 8,   // ZWJ sequences are long in UTF-16
        };
        // Only an emoji chosen in THIS field is written (#986).
        var shown = new TypedText(field.Text);
        void Show(string text)
        {
            field.Text = text;
            shown.Put(text);
        }
        var presets = new DropDownButton { Content = "Presets" };
        var flyout = new MenuFlyout();
        foreach (string emoji in EmojiCatalog.Presets)
        {
            var item = new MenuFlyoutItem { Text = emoji };
            item.Click += (_, _) =>
            {
                field.Text = emoji;
                shown.Put(emoji);
                set(emoji);
                changed();
            };
            flyout.Items.Add(item);
        }
        presets.Flyout = flyout;

        void Settle()
        {
            bool typed = shown.IsNewlyTyped(field.Text, get());
            string entry = (typed ? field.Text : get()).Trim();
            // Settle on one emoji: an empty field restores the current
            // choice; anything with content keeps its first emoji cluster.
            if (entry.Length == 0) { Show(get()); return; }
            var info = new System.Globalization.StringInfo(entry);
            string first = info.LengthInTextElements > 0 ? info.SubstringByTextElements(0, 1) : get();
            // Compared with the STORED value's first emoji, not the stored
            // value: a hand-edited "📚🔬" read as "📚" must not be written back
            // merely because focus passed through the field (#387, mac #373
            // freshOpenCases — the file keeps what it has until the teacher chooses).
            var stored = new System.Globalization.StringInfo(get());
            string storedFirst = stored.LengthInTextElements > 0 ? stored.SubstringByTextElements(0, 1) : "";
            if (typed && first != storedFirst) { set(first); changed(); }
            Show(first);
        }
        field.LostFocus += (_, _) => Settle();
        follow?.Invoke(field, Settle);

        row.Children.Add(presets);
        row.Children.Add(field);
        var panel = LabeledRow(label, row);
        panel.Children.Add(ExampleCaption("Press Win+. for the full emoji panel."));
        return panel;
    }

    // ---- Live previews (shared by the wizard and Course Settings) --------

    /// <summary>
    /// A live sample in the actual typeface. The bundled TTFs are referenced
    /// by an ms-appx URI (path#family) — a bare filesystem path is NOT a valid
    /// FontFamily source in WinUI, so it would silently fall back to the
    /// default font and the preview would never change. For an unpackaged app,
    /// ms-appx:/// resolves next to the executable, where the Toolchain lives.
    /// "Helvetica, Arial" previews as the system sans, and so does any name
    /// that is not a font Plantoir offers (<see cref="FontCatalog.BundledFile"/>).
    /// </summary>
    public static FontFamily BundledFontFamily(string familyName)
    {
        if (FontCatalog.BundledFile(familyName) is not { } file) return new FontFamily("Segoe UI");
        string path = BundledToolchain.SupportPath("fonts/" + file);
        return System.IO.File.Exists(path)
            ? new FontFamily($"ms-appx:///Toolchain/support/fonts/{file}#{familyName.Trim()}")
            : new FontFamily("Segoe UI");
    }

    /// <summary>Fill a horizontal row with a "Preview:" label and the scheme's swatches.</summary>
    public static void FillSwatchRow(StackPanel row, IEnumerable<string> swatchValues)
    {
        row.Children.Clear();
        row.Children.Add(new TextBlock { Text = "Preview:", FontSize = 12, Opacity = 0.7 });
        foreach (string value in swatchValues)
        {
            row.Children.Add(new Border
            {
                Width = 22,
                Height = 14,
                CornerRadius = new CornerRadius(3),
                BorderThickness = new Thickness(1),
                BorderBrush = (Brush)Application.Current.Resources["ControlStrokeColorDefaultBrush"],
                Background = new SolidColorBrush(ColorFromCss(value)),
            });
        }
    }

    /// <summary>Parse a Quartz scheme colour — #rgb, #rrggbb, or rgba(...) — degrading to mid-grey.</summary>
    public static Windows.UI.Color ColorFromCss(string value)
    {
        try
        {
            string v = value.Trim();
            if (v.StartsWith("rgba(", StringComparison.Ordinal))
            {
                var parts = v[5..].TrimEnd(')').Split(',');
                return Windows.UI.Color.FromArgb(
                    (byte)(double.Parse(parts[3], System.Globalization.CultureInfo.InvariantCulture) * 255),
                    byte.Parse(parts[0]), byte.Parse(parts[1]), byte.Parse(parts[2]));
            }
            if (v.StartsWith('#')) v = v[1..];
            if (v.Length == 3) v = string.Concat(v.Select(c => $"{c}{c}"));
            byte r = Convert.ToByte(v[..2], 16);
            byte g = Convert.ToByte(v[2..4], 16);
            byte b = Convert.ToByte(v[4..6], 16);
            return Windows.UI.Color.FromArgb(255, r, g, b);
        }
        catch
        {
            return Windows.UI.Color.FromArgb(255, 128, 128, 128);   // mid-grey, like the terminal picker
        }
    }
}
