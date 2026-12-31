using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Models;
using Plantoir.Core.Assist;
using Plantoir.Core.Undo;
using Plantoir.Services;
using Plantoir.ViewModels;
using Plantoir.Views;
using Windows.System;

namespace Plantoir;

/// <summary>
/// #949 E1b: Edit ▸ Undo (Ctrl+Z) and Edit ▸ Redo (Ctrl+Y), between File and
/// Course, on visible items. Each item's title and greyed state come only from
/// this window's own working folder's list (<see cref="EditMenuUndo"/>),
/// judged off the UI thread at the refresh points: this window activated or
/// deactivated (another window in front, a window closed), and a list's lock
/// given back in this process (<see cref="EditMenuUndo.ListGivenBack"/>), by
/// events and never a timer. The last answer is drawn when a menu opens
/// (<see cref="MenuIsOpening"/>, WinUI's MenuBarItem having no Opening event),
/// " (CODE)" decided then from this window; and as the Edit menu opens the
/// list is judged again and the open menu drawn with the answer (#1240), so
/// no answer outlives the look that gave it. A key pressed while its item is
/// greyed has the list judged first (<see cref="JudgeThenChoose"/>).
///
/// <para>A text box in focus keeps its own undo: with a <c>TextBox</c> or
/// <c>RichEditBox</c> the menus took the keyboard from, or focused when the key
/// was pressed (E3c, <see cref="EditMenuTakenBox{TBox}"/>), the
/// items say plain Undo and Redo, are enabled by its CanUndo and CanRedo, and
/// act on it, never on the step (Microsoft, Keyboard accelerators: a focused
/// TextBox's built-in accelerators come first).</para>
/// </summary>
public sealed partial class MainWindow
{
    // ---- Stored properties ---------------------------------------------------------

    private EditMenuUndo _editUndo = null!;

    private MenuFlyoutItem _editUndoItem = null!;

    private MenuFlyoutItem _editRedoItem = null!;

    /// <summary>#1240: Ctrl+Z on the Edit title, on only while Undo is greyed: WinUI turns a greyed item's own key off.</summary>
    private KeyboardAccelerator _undoKeyWhileGreyed = null!;

    /// <summary>#1240: Ctrl+Y on the Edit title, on only while Redo is greyed.</summary>
    private KeyboardAccelerator _redoKeyWhileGreyed = null!;

    /// <summary>#1071 D5a2: the greyed line under Undo saying why it is greyed, as the sidebar's note under Add Section; collapsed when there is none.</summary>
    private readonly MenuFlyoutItem _editUndoLine = new MenuFlyoutItem { IsEnabled = false, Visibility = Visibility.Collapsed };

    /// <summary>#1071 D5a2: the same line under Redo, fed only from Redo's own answer.</summary>
    private readonly MenuFlyoutItem _editRedoLine = new MenuFlyoutItem { IsEnabled = false, Visibility = Visibility.Collapsed };

    /// <summary>The two items as last drawn: a choice hands back the one drawn, so the step moved is the one its title named.</summary>
    private (EditMenuItemShown Undo, EditMenuItemShown Redo)? _editShown;

    /// <summary>
    /// E3c: the text box the menus took the keyboard from, learnt from the
    /// focus move (<see cref="KeyboardMoving"/>), for Undo, Redo, Cut, Copy and
    /// Paste alike; forgotten when the keyboard leaves the menus.
    /// </summary>
    private readonly EditMenuTakenBox<Control> _boxTheMenusTook = new();

    private MenuFlyoutItem _editCutItem = null!;

    private MenuFlyoutItem _editCopyItem = null!;

    private MenuFlyoutItem _editPasteItem = null!;

    // ---- Functions -------------------------------------------------------------------

    private void BuildEditMenu()
    {
        var edit = EditMenu.Items;
        _editUndoItem = Add(edit, "Undo", "editUndo", null, Key(VirtualKey.Z, VirtualKeyModifiers.Control, "Ctrl+Z"), () => ChooseEditItem(backward: true));
        // #1071 D5a2 (Round 40 number 3): each item's reason line directly under it.
        edit.Add(_editUndoLine);
        _editRedoItem = Add(edit, "Redo", "editRedo", null, Key(VirtualKey.Y, VirtualKeyModifiers.Control, "Ctrl+Y"), () => ChooseEditItem(backward: false));
        edit.Add(_editRedoLine);
        _editUndoItem.IsEnabled = false;
        _editRedoItem.IsEnabled = false;
        // #1240: the title says nothing of these keys (no tooltip): each is shown beside its item.
        EditMenu.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
        _undoKeyWhileGreyed = KeyWhileGreyed(VirtualKey.Z, "Ctrl+Z", backward: true);
        _redoKeyWhileGreyed = KeyWhileGreyed(VirtualKey.Y, "Ctrl+Y", backward: false);

        // #949 E3b (Round 34 number 4): Cut, Copy and Paste for the text box
        // that has the keyboard. Their keys are shown, never registered: the
        // text box's own Ctrl+X, Ctrl+C and Ctrl+V go on doing the work, so a
        // key is never handled twice. Greyed until a menu opens over a box.
        edit.Add(new MenuFlyoutSeparator());
        _editCutItem = Add(edit, "Cut", "editCut", null, null, () => UseTheClipboard(EditClipboardAction.Cut));
        _editCopyItem = Add(edit, "Copy", "editCopy", null, null, () => UseTheClipboard(EditClipboardAction.Copy));
        _editPasteItem = Add(edit, "Paste", "editPaste", null, null, () => UseTheClipboard(EditClipboardAction.Paste));
        ShowTheKey(_editCutItem, "Ctrl+X");
        ShowTheKey(_editCopyItem, "Ctrl+C");
        ShowTheKey(_editPasteItem, "Ctrl+V");
        _editCutItem.IsEnabled = false;
        _editCopyItem.IsEnabled = false;
        _editPasteItem.IsEnabled = false;

        // E1b review, HIGH 1: this window's own folder, never the app's
        // frontmost (at this window's activation that may still be the window
        // just left). HIGH 2: judged again when the folder changes or becomes Ready.
        _editUndo = new EditMenuUndo(TheWindowsOwnFolder, TheEditMenusObsidian());
        EditMenuUndo.ListGivenBack += EditListGivenBack;
        // #1071 D5b: coming to the front asks the host again about a Redo
        // Deploy offered; its answer, when it lands, is drawn here. Leaving
        // the window raises Activated too, and is not coming to the front.
        Activated += (_, args) =>
        {
            if (args.WindowActivationState != WindowActivationState.Deactivated) _editUndo.NoteCameToTheFront();
            JudgeTheEditMenuAgain();
        };
        _editUndo.JudgedAgainByTheHost += EditJudgedAgainByTheHost;
        Workspace.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(WorkspaceViewModel.WorkspacePath)
                or nameof(WorkspaceViewModel.State)) JudgeTheEditMenuAgain();
        };
        // E3c: every focus move in this window, whatever route opens the
        // menus (Alt and a letter, Tab to a title, or the pointer): the move
        // carries the box it left.
        FocusManager.GettingFocus += KeyboardMoving;
        Workspace.UndoResultShownHere += ShowTheUndoResultHere;
        Workspace.SettingsReadAgain += ShowTheSettingsReadAgainHere;
        Workspace.SettingsSaved += ShowTheSavedSettingsHere;
        Closed += (_, _) =>
        {
            Workspace.UndoResultShownHere -= ShowTheUndoResultHere;
            Workspace.SettingsReadAgain -= ShowTheSettingsReadAgainHere;
            Workspace.SettingsSaved -= ShowTheSavedSettingsHere;
            EditMenuUndo.ListGivenBack -= EditListGivenBack;
            _editUndo.JudgedAgainByTheHost -= EditJudgedAgainByTheHost;
            FocusManager.GettingFocus -= KeyboardMoving;
        };
        // #1240: the first item is Loaded each time this menu opens, whatever
        // opened it (measured, BuildMenus): the list is judged again then.
        _editUndoItem.Loaded += (_, _) => JudgeTheEditMenuAgain();
        JudgeTheEditMenuAgain();
    }

    /// <summary>
    /// #1240: an item's key on the Edit title, for while the item is greyed
    /// (Microsoft, Keyboard accelerators: "If a control is disabled, the
    /// associated accelerator is also disabled"). Through <c>Invoke</c>
    /// as every key is, so an open dialog holds it.
    /// </summary>
    private KeyboardAccelerator KeyWhileGreyed(VirtualKey key, string name, bool backward)
    {
        KeyboardAccelerator made = new MenuKey(key, VirtualKeyModifiers.Control, name).Make(this, null, () => JudgeThenChoose(backward));
        EditMenu.KeyboardAccelerators.Add(made);
        return made;
    }

    /// <summary>The working folder this window shows, or null (the no-folder list) when it has none Ready.</summary>
    private string? TheWindowsOwnFolder() => Workspace.State == WorkspaceState.Ready ? Workspace.WorkspacePath : null;

    /// <summary>A lock given back, on whatever thread gave it: judged again, drawn on this window's thread.</summary>
    private void EditListGivenBack()
    {
        if (IsClosed) return;
        DispatcherQueue.TryEnqueue(JudgeTheEditMenuAgain);
    }

    /// <summary>#1071 D5b: the host's answer judged in, on the thread pool: drawn on this window's thread.</summary>
    private void EditJudgedAgainByTheHost()
    {
        if (IsClosed) return;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (IsClosed || _editUndo is null) return;
            ApplyTheEditMenu(UndoOf(TheBoxToActOn()));
        });
    }

    /// <summary>A refresh point: the front folder's list judged off this thread, then drawn here.</summary>
    private async void JudgeTheEditMenuAgain()
    {
        if (IsClosed || _editUndo is null) return;
        try
        {
            await _editUndo.Refresh();
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"Edit menu could not be judged: {ex.Message}");
        }
        // Closing the window begins this too (it leaves the front), and the
        // answer can land once it has closed: nothing of it is asked then.
        if (IsClosed) return;
        ApplyTheEditMenu(UndoOf(TheBoxToActOn()));
    }

    /// <summary>The last answer drawn on both items, with the text box in focus (or none).</summary>
    private void ApplyTheEditMenu(EditUndoTextBox? focused)
    {
        if (IsClosed || _editUndoItem is null) return;
        (EditMenuItemShown undo, EditMenuItemShown redo) = _editUndo.Shown(Workspace.WorkspacePath, SelectedCourseCode(), focused);
        _editShown = (undo, redo);
        _editUndoItem.Text = undo.Title;
        _editUndoItem.IsEnabled = undo.IsEnabled;
        _editRedoItem.Text = redo.Title;
        _editRedoItem.IsEnabled = redo.IsEnabled;
        // One of the two has the key at a time, so a press is never taken twice.
        _undoKeyWhileGreyed.IsEnabled = !undo.IsEnabled;
        _redoKeyWhileGreyed.IsEnabled = !redo.IsEnabled;
        ShowTheLineUnder(_editUndoItem, _editUndoLine, undo.LineUnder);
        ShowTheLineUnder(_editRedoItem, _editRedoLine, redo.LineUnder);
    }

    /// <summary>
    /// #1071 D5a2: the greyed line under an item, drawn as the sidebar draws its
    /// note under Add Section (a disabled item, collapsed when there is none).
    /// A screen reader gets the same words as the greyed item's description.
    /// </summary>
    private static void ShowTheLineUnder(MenuFlyoutItem item, MenuFlyoutItem line, string? text)
    {
        line.Text = text ?? "";
        line.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
        if (text is null) item.ClearValue(AutomationProperties.FullDescriptionProperty);
        else AutomationProperties.SetFullDescription(item, text);
    }

    /// <summary>
    /// As a menu begins to open, by any route: drawn for the box an item would
    /// act on now. No route chooses the box here: the focus move does
    /// (<see cref="KeyboardMoving"/>), so a hover over the titles before the
    /// menus took the keyboard leaves nothing behind (E3b's review, MEDIUM 1).
    /// </summary>
    private void EditMenuIsOpening()
    {
        if (IsClosed || _editUndoItem is null) return;
        Control? box = TheBoxToActOn();
        ApplyTheEditMenu(UndoOf(box));
        ApplyTheClipboardItems(box);
    }

    /// <summary>
    /// E3c: the keyboard moving in any window on this thread; only this
    /// window's moves count. Into the menus from outside them, the element it
    /// left (<c>OldFocusedElement</c>) is the box the items act on, if it is one.
    /// </summary>
    private void KeyboardMoving(object? sender, GettingFocusEventArgs args)
    {
        if (IsClosed) return;
        if (!InThisWindow(args.NewFocusedElement) && !InThisWindow(args.OldFocusedElement)) return;
        // #1088: into a dialog (its popup is open before it takes the keyboard), the menus' letters go.
        if (DialogGate.IsOpen(Content?.XamlRoot)) TheLettersGiveWayToTheDialog();
        // To nothing (an item being chosen, the window losing the keyboard): where it was stands.
        if (args.NewFocusedElement is null) return;
        bool intoTheMenus = IsInTheMenus(args.NewFocusedElement);
        if (args.OldFocusedElement is null)
        {
            _boxTheMenusTook.KeyboardComesBack(intoTheMenus);
            return;
        }
        _boxTheMenusTook.KeyboardMoves(IsInTheMenus(args.OldFocusedElement), intoTheMenus, AsTextBox(args.OldFocusedElement));
    }

    /// <summary>Whether an element belongs to this window (its menus' flyouts share its root).</summary>
    private bool InThisWindow(DependencyObject? element) =>
        element is UIElement shown && Content?.XamlRoot is { } root && shown.XamlRoot == root;

    /// <summary>
    /// The text box an item acts on now: the one the menus took, with the
    /// keyboard in them, else the one with the keyboard; and only while it is
    /// still loaded and in this window. None once the window has closed: a
    /// closed window's content is not asked for.
    /// </summary>
    private Control? TheBoxToActOn()
    {
        if (IsClosed || Content?.XamlRoot is not { } root) return null;
        Control? focused = AsTextBox(FocusManager.GetFocusedElement(root) as DependencyObject);
        return _boxTheMenusTook.ToActOn(FocusIsInTheMenus(), focused,
                                        box => box.IsLoaded && box.XamlRoot == Content?.XamlRoot);
    }

    /// <summary>The key an item's own text box answers to, shown beside it as the other items' keys are.</summary>
    private static void ShowTheKey(MenuFlyoutItem item, string key) => item.KeyboardAcceleratorTextOverride = key;

    /// <summary>
    /// The element as a text box the items act on (a TextBox, including the
    /// one inside an AutoSuggestBox or NumberBox, or a RichEditBox), or null.
    /// </summary>
    private static Control? AsTextBox(DependencyObject? element) => element switch
    {
        TextBox box => box,
        RichEditBox rich => rich,
        _ => null,
    };

    /// <summary>What Cut, Copy and Paste need to know about a box; null for none.</summary>
    private static EditClipboardBox? FactsAbout(Control? box)
    {
        if (box is TextBox text)
        {
            return new EditClipboardBox(text.SelectionLength, text.IsReadOnly, text.CanPasteClipboardContent);
        }
        if (box is RichEditBox rich)
        {
            int length = Math.Abs(rich.TextDocument.Selection.Length);
            return new EditClipboardBox(length, rich.IsReadOnly, rich.TextDocument.CanPaste());
        }
        return null;
    }

    /// <summary>Cut, Copy and Paste greyed or not for the box an item would act on.</summary>
    private void ApplyTheClipboardItems(Control? box)
    {
        if (IsClosed || _editCutItem is null) return;
        (bool cut, bool copy, bool paste) = EditClipboardItems.Enabled(FactsAbout(box));
        _editCutItem.IsEnabled = cut;
        _editCopyItem.IsEnabled = copy;
        _editPasteItem.IsEnabled = paste;
    }

    private enum EditClipboardAction { Cut, Copy, Paste }

    /// <summary>
    /// An item chosen: the box the menus took the keyboard from does it with
    /// its own selection, asked again first (the clipboard may have changed),
    /// and the keyboard goes back to it.
    /// </summary>
    private void UseTheClipboard(EditClipboardAction action)
    {
        Control? box = TheBoxToActOn();
        (bool cut, bool copy, bool paste) = EditClipboardItems.Enabled(FactsAbout(box));
        bool can = action switch
        {
            EditClipboardAction.Cut => cut,
            EditClipboardAction.Copy => copy,
            _ => paste,
        };
        if (!can || box is null) return;
        if (box is TextBox text)
        {
            if (action == EditClipboardAction.Cut) text.CutSelectionToClipboard();
            else if (action == EditClipboardAction.Copy) text.CopySelectionToClipboard();
            else text.PasteFromClipboard();
        }
        else if (box is RichEditBox rich)
        {
            if (action == EditClipboardAction.Cut) rich.TextDocument.Selection.Cut();
            else if (action == EditClipboardAction.Copy) rich.TextDocument.Selection.Copy();
            else rich.TextDocument.Selection.Paste(0);
        }
        box.Focus(FocusState.Programmatic);
    }

    /// <summary>
    /// #1240: the key pressed while its item is greyed: the list judged at the
    /// press, then the step moved if there is one after all; still greyed, the
    /// press does nothing. A text box with the keyboard is asked, never the list.
    /// </summary>
    private async void JudgeThenChoose(bool backward)
    {
        if (DialogGate.IsOpen(Content?.XamlRoot)) return;
        if (TheBoxToActOn() is null)
        {
            try
            {
                await _editUndo.RefreshForAPress();
            }
            catch (Exception ex)
            {
                App.LogDiagnostic($"Edit menu could not be judged at a key: {ex.Message}");
                return;
            }
            if (IsClosed) return;
            ApplyTheEditMenu(UndoOf(TheBoxToActOn()));
            if (!(backward ? _editUndoItem : _editRedoItem).IsEnabled) return;
        }
        ChooseEditItem(backward);
    }

    /// <summary>
    /// An item chosen, from the menu or by its key: the focused text box's own
    /// undo, or the step the item named moved off this thread; then the step's
    /// course shown and the menu drawn again. A move that did not go ahead
    /// changes nothing and says its ruled words, if its reason has any (E3).
    /// </summary>
    private async void ChooseEditItem(bool backward)
    {
        // E3's review, MEDIUM 1: nothing moves under an open dialog. The keys
        // reach here only through Invoke, which has already asked
        // DialogGate.Holds (and recorded the key in a test run); this asks
        // again without recording, so no other way in can move a step under
        // a dialog. A text box inside the dialog keeps the key for its own
        // typing: its built-in Ctrl+Z and Ctrl+Y come before any accelerator.
        if (DialogGate.IsOpen(Content?.XamlRoot)) return;
        if (_editShown is not { } shown) return;
        EditUndoTextBox? box = UndoOf(TheBoxToActOn());
        EditMenuItemShown item = backward ? shown.Undo : shown.Redo;
        if (box is not null)
        {
            (EditMenuItemShown boxUndo, EditMenuItemShown boxRedo) = _editUndo.Shown(Workspace.WorkspacePath, SelectedCourseCode(), box);
            item = backward ? boxUndo : boxRedo;
        }
        EditMenuChoice choice;
        try
        {
            choice = await _editUndo.Choose(backward, item, box);
            // Nothing moved: said when that is because the folder is away (#1068, ruling
            // 225.5). Asked after, since a step in Settings needs no folder.
            while (!IsClosed && box is null && item.IsEnabled && !choice.MovedTheStep && !choice.ChoseCancel)
            {
                WhereTheFolderIs asked = await AskForTheFolderAsync();
                if (asked == WhereTheFolderIs.Here) break;
                if (asked == WhereTheFolderIs.Away)
                {
                    ApplyTheEditMenu(UndoOf(TheBoxToActOn()));
                    return;
                }
                // Back again: judged again first, or the step still reads as one that cannot be moved.
                await _editUndo.Refresh();
                (EditMenuItemShown undoNow, EditMenuItemShown redoNow) = _editUndo.Shown(Workspace.WorkspacePath, SelectedCourseCode(), null);
                item = backward ? undoNow : redoNow;
                choice = await _editUndo.Choose(backward, item, null);
            }
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"Edit menu {(backward ? "Undo" : "Redo")} failed: {ex}");
            return;
        }
        if (IsClosed)
        {
            // E4's review, LOW 1: this window closed while the step moved;
            // the folder's other windows are still shown the result.
            if (choice.MovedTheStep)
            {
                UndoResultShown.ShowTheResult(choice.WorkingFolder, choice.Course, (int?)choice.Section,
                                              null, WorkspaceViewModel.WindowModels, choice.RemovalBanners);
            }
            return;
        }
        if (choice.MovedTheStep) ShowTheResult(choice);
        ApplyTheEditMenu(UndoOf(TheBoxToActOn()));
        if (choice.Said is { } said)
        {
            await SayWhyNothingMoved(said);
        }
        // #949 S7c1 (the mac's askAboutTheNewWebsiteAfter): after the result
        // is shown and before the offer to deploy, the question about the new
        // website an Undo of Roll Over left in use.
        // Then #949 E6 (the mac's u7-15): the offer to deploy, in this window
        // only, while it still shows the step's folder.
        if (choice.MovedTheStep && (choice.NewWebsiteQuestion is not null || choice.DeployOffer is not null))
        {
            await UndoNewWebsiteAfterRollOver.AskThenOfferToDeploy(choice.NewWebsiteQuestion, choice.DeployOffer, choice.WorkingFolder,
                                                                   new AskAboutTheNewWebsiteHere(this), new OfferToDeployHere(this),
                                                                   () => ReadTheCoursesAgain(choice.WorkingFolder));
        }
    }

    /// <summary>
    /// #949 E5 (the mac's <c>chooseFromTheAssistantWindow</c>): the assistant
    /// window's "undo that" or "redo that", on ITS folder's list, judged now
    /// (never this window's front folder, never a text box's typing). A move
    /// is shown in every window on the folder (E4; the course selected here,
    /// the folder window behind the assistant's), then E6's offer to deploy
    /// in this window; the reply is the window's line.
    /// </summary>
    internal async Task<AssistEditUndoAnswer> UndoFromTheAssistantWindow(bool backward, string folder, string courseCode)
    {
        // Greyed while a dialog is open in this window, as the menu's own way
        // in is (E3's review, MEDIUM 1) and the mac's sheetOrAlertIsOpen:
        // nothing moves, and the window says the nothing line (E5's review, MEDIUM 1).
        if (DialogGate.IsOpen(Content?.XamlRoot))
            return AssistEditUndoReply.Answer(new EditMenuChoice(false, false, folder, null, null) { WasGreyed = true }, backward);
        EditMenuChoice choice = await _editUndo.ChooseFromTheAssistantWindow(backward, folder, courseCode);
        if (choice.MovedTheStep)
        {
            if (IsClosed)
                UndoResultShown.ShowTheResult(choice.WorkingFolder, choice.Course, (int?)choice.Section, null, WorkspaceViewModel.WindowModels, choice.RemovalBanners);
            else
                UndoResultShown.ShowTheResult(choice.WorkingFolder, choice.Course, (int?)choice.Section, Workspace, WorkspaceViewModel.WindowModels, choice.RemovalBanners);
            if (!IsClosed) ApplyTheEditMenu(UndoOf(TheBoxToActOn()));
            // Sweep 37, MUST FIX: the reply comes at once, as the mac's
            // offerToDeploy only sets its alert and returns; the offer is not waited for.
            if (!IsClosed && (choice.DeployOffer is not null || choice.NewWebsiteQuestion is not null))
                _ = OfferWithoutWaiting(choice.NewWebsiteQuestion, choice.DeployOffer, choice.WorkingFolder);
        }
        return AssistEditUndoReply.Answer(choice, backward);
    }

    /// <summary>After Delete Website put a custom domain back in the settings (#957): every window on the folder shows the file.</summary>
    private static void ReadTheCoursesAgain(string? folder) =>
        UndoResultShown.ShowTheResult(folder, null, null, null, WorkspaceViewModel.WindowModels);

    /// <summary>
    /// The question about the new website (#949 S7c1), then the offer to
    /// deploy, after "undo that", not waited for: their own failure is logged,
    /// never thrown.
    /// </summary>
    private async Task OfferWithoutWaiting(UndoNewWebsiteQuestion? newWebsite, UndoDeployDecision? offer, string? folder)
    {
        try
        {
            await UndoNewWebsiteAfterRollOver.AskThenOfferToDeploy(newWebsite, offer, folder,
                                                                   new AskAboutTheNewWebsiteHere(this), new OfferToDeployHere(this),
                                                                   () => ReadTheCoursesAgain(folder));
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"The offer to deploy after undo that could not be made: {ex.Message}");
        }
    }

    /// <summary>
    /// This window as the question about the new website sees it (#949 S7c1):
    /// the question as DialogButtons.AskWithNoDefault asks (no default, the
    /// focus on Keep Website, Escape is Keep Website), and the failure alert
    /// as E6's offer is shaped (Try Again the default, Keep Website on Escape).
    /// A window closed, or a dialog that cannot be shown, answers Keep Website.
    /// </summary>
    private sealed class AskAboutTheNewWebsiteHere(MainWindow window) : IWindowAskingAboutTheNewWebsite
    {
        public async Task<bool> AskToDelete(string title, string message, string deleteButton, string keepButton)
        {
            if (window.IsClosed || window.Content?.XamlRoot is not { } root) return false;
            window.ComeForwardIfHidden();
            var dialog = new ContentDialog
            {
                Title = title,
                Content = FormBuilders.DialogExplanation(message),
                PrimaryButtonText = deleteButton,
                CloseButtonText = keepButton,
                XamlRoot = root,
            };
            DialogButtons.AskWithNoDefault(dialog);
            AutomationProperties.SetAutomationId(dialog, "undoRollOverNewWebsite");
            DialogHelp.Give(dialog, DialogHelpPages.RollOver);
            try
            {
                return await DialogButtons.ShowAsync(dialog) == ContentDialogResult.Primary;
            }
            catch (Exception ex)
            {
                App.LogDiagnostic($"The question about the new website after an Undo could not be shown: {ex.Message}");
                return false;
            }
        }

        public async Task<bool> TellNotDeleted(string title, string message, string tryAgainButton, string keepButton)
        {
            if (window.IsClosed || window.Content?.XamlRoot is not { } root) return false;
            window.ComeForwardIfHidden();
            var dialog = new ContentDialog
            {
                Title = title,
                Content = FormBuilders.DialogExplanation(message),
                PrimaryButtonText = tryAgainButton,
                CloseButtonText = keepButton,
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = root,
            };
            AutomationProperties.SetAutomationId(dialog, "undoRollOverNewWebsiteNotDeleted");
            DialogHelp.Give(dialog, DialogHelpPages.RollOver);
            try
            {
                return await dialog.ShowAsync() == ContentDialogResult.Primary;
            }
            catch (Exception ex)
            {
                App.LogDiagnostic($"The alert that the new website was not deleted could not be shown: {ex.Message}");
                return false;
            }
        }
    }

    /// <summary>
    /// This window as the offer to deploy sees it (#949 E6): its folder, the
    /// section's Deploy greyed or not by the button's own rule, the one
    /// ContentDialog (Deploy the default, Cancel on Esc), and Deploy as a
    /// click on the section's row then its own Deploy button.
    /// </summary>
    private sealed class OfferToDeployHere(MainWindow window) : IWindowOfferingToDeploy
    {
        public string? Folder => window.IsClosed ? null : window.TheWindowsOwnFolder();

        public bool DeployIsGreyed(string courseCode, int section)
        {
            if (Folder is not { } folder) return true;
            Course? course = window.Workspace.Courses.FirstOrDefault(
                candidate => string.Equals(candidate.Code, courseCode, StringComparison.OrdinalIgnoreCase));
            if (course is null || !course.SectionNumbers.Contains(section)) return true;
            return SectionDetailView.DeployIsGreyedFor(folder, course, section);
        }

        public bool ADialogIsOpen => !window.IsClosed && DialogGate.IsOpen(window.Content?.XamlRoot);

        public async Task<DeployOfferAnswer> AskToDeploy(string title, string message, string deployButton, string cancelButton)
        {
            if (window.IsClosed || window.Content?.XamlRoot is not { } root) return DeployOfferAnswer.NotShown;
            // Sweep 37, MUST FIX: a hidden main window comes forward first, as
            // every other hand-over from the assistant window does.
            window.ComeForwardIfHidden();
            var dialog = new ContentDialog
            {
                Title = title,
                Content = FormBuilders.DialogExplanation(message),
                PrimaryButtonText = deployButton,
                CloseButtonText = cancelButton,
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = root,
            };
            AutomationProperties.SetAutomationId(dialog, "undoDeployOffer");
            try
            {
                return await dialog.ShowAsync() == ContentDialogResult.Primary ? DeployOfferAnswer.Deploy : DeployOfferAnswer.Cancel;
            }
            catch (Exception ex)
            {
                App.LogDiagnostic($"The offer to deploy after an Undo could not be shown: {ex.Message}");
                return DeployOfferAnswer.NotShown;
            }
        }

        public bool SelectAndPressDeploy(string courseCode, int section)
        {
            if (window.IsClosed) return false;
            if (window.SelectedSectionDetail() is not { } shown
                || !string.Equals(shown.CourseCode, courseCode, StringComparison.OrdinalIgnoreCase) || shown.SectionNumber != section)
            {
                window.Workspace.Selection = new SidebarSelection.SectionItem(courseCode, section);
            }
            return window.SelectedSectionDetail() is { } detail && detail.PressDeploy();
        }
    }

    /// <summary>
    /// #949 E1e (Win-35's question): asking about Obsidian before Edit ▸ Undo
    /// or Redo moves or takes away a course's folder open in it, with the
    /// rename's own calls: quit and wait, still running, register the new
    /// place, and #581's reopen.
    /// </summary>
    private EditMenuObsidian TheEditMenusObsidian() => new(
        () => ObsidianFigureAddOnsOffer.VaultsOpen(FolderActions.ObsidianIsRunning, FolderActions.ReadObsidianRegistry()),
        AskToCloseObsidian,
        () => FolderActions.QuitObsidianAndWait(),
        () => FolderActions.ObsidianIsRunning,
        (from, to) =>
        {
            // Not added: as the rename, the list is as it was and the next
            // Open in Obsidian adds the course or says why it cannot (#1008).
            if (FolderActions.ObsidianIsInstalled) _ = FolderActions.RegisterVault(to);
        },
        FolderActions.ReopenVaults);

    /// <summary>The question, as the rename asks it: the go-ahead names closing Obsidian, Cancel moves nothing.</summary>
    private async Task<UndoObsidianAnswer> AskToCloseObsidian(string title, string question, string goAhead)
    {
        if (IsClosed || Content?.XamlRoot is not { } root) return UndoObsidianAnswer.Cancel;
        // Sweep 37, MUST FIX: a hidden main window comes forward first ("undo that").
        ComeForwardIfHidden();
        var dialog = new ContentDialog
        {
            Title = title,
            Content = FormBuilders.DialogExplanation(question),
            PrimaryButtonText = goAhead,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = root,
        };
        AutomationProperties.SetAutomationId(dialog, "editUndoObsidianQuestion");
        DialogHelp.Give(dialog, DialogHelpPages.Undo);
        try
        {
            return await dialog.ShowAsync() == ContentDialogResult.Primary ? UndoObsidianAnswer.GoAhead : UndoObsidianAnswer.Cancel;
        }
        catch (Exception ex)
        {
            // One ContentDialog at a time: another message is open (Round 37 number 6).
            App.LogDiagnostic($"Edit menu Obsidian question could not be shown: {ex.Message}");
            return UndoObsidianAnswer.AnotherMessageIsOpen;
        }
    }

    /// <summary>
    /// Nothing moved, and the reason has ruled words (#949 E3; Round 21 numbers
    /// 1 to 3, Round 28 number 4): one dialog built from its title and its
    /// message, never joined, with the one OK the app's other alerts have.
    /// </summary>
    private async Task SayWhyNothingMoved(EditUndoSaid said)
    {
        if (IsClosed || Content?.XamlRoot is not { } root) return;
        var dialog = new ContentDialog
        {
            Title = said.Title,
            Content = FormBuilders.DialogExplanation(said.Message),
            CloseButtonText = "OK",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = root,
        };
        AutomationProperties.SetAutomationId(dialog, "editUndoRefused");
        DialogHelp.Give(dialog, DialogHelpPages.Undo);
        try { await dialog.ShowAsync(); }
        catch (Exception ex) { App.LogDiagnostic($"Edit menu refusal could not be shown: {ex.Message}"); }
    }

    /// <summary>
    /// After a move (#949 E4, Round 26): every open window on the step's
    /// folder reads its courses again and shows them, this one included;
    /// the step's course (its section, when the course still has it) is
    /// selected only here. By the step's folder, not this window's: a window
    /// pointed elsewhere while the Undo ran leaves the folder's other windows
    /// still shown the result (sweep 32, LOW 3).
    /// </summary>
    internal void ShowTheResult(EditMenuChoice choice) =>
        UndoResultShown.ShowTheResult(choice.WorkingFolder, choice.Course, (int?)choice.Section,
                                      Workspace, WorkspaceViewModel.WindowModels, choice.RemovalBanners);

    /// <summary>
    /// This window's model was told an Undo's result was shown (the mac's
    /// <c>undoResultsShown</c>): the page on screen reads again what it reads
    /// from disk. Course Settings shows its course as re-based, or the new
    /// copy when the course was read again whole; a section's page follows
    /// the course and keeps what runs in it. No window comes forward.
    /// </summary>
    private void ShowTheUndoResultHere()
    {
        if (IsClosed) return;
        RefreshTurnedOffDeployNotices();
        switch (DetailHost.Content)
        {
            case CourseSettingsView settings:
                Course? listed = Workspace.Courses.FirstOrDefault(c => string.Equals(c.Code, settings.CourseCode, StringComparison.OrdinalIgnoreCase));
                if (listed is not null && ReferenceEquals(listed, settings.Course)) settings.ShowTheSettingsReadAgain();
                else
                {
                    DetailHost.Content = null;
                    ShowDetailForSelection();
                    CourseSettingsOnScreen(settings.Course)?.TakeOverFrom(settings);
                }
                break;
            case ReferenceSummaryView:
                DetailHost.Content = null;
                ShowDetailForSelection();
                break;
            case SectionDetailView section
                when Workspace.Courses.FirstOrDefault(c => string.Equals(c.Code, section.CourseCode, StringComparison.OrdinalIgnoreCase)) is { } course:
                section.ShowTheUndoResult(course);
                break;
        }
        ApplyMenuEnablement();
    }

    /// <summary>Another window wrote a change to the course and this window's copy read it: its page, if on screen, shows it.</summary>
    private void ShowTheSettingsReadAgainHere(Course course) => CourseSettingsOnScreen(course)?.ShowTheSettingsReadAgain();

    /// <summary>A course's settings were saved, here or in another window: a page of one of its sections looks at its map again (#811).</summary>
    private void ShowTheSavedSettingsHere(Course course)
    {
        if (IsClosed || DetailHost.Content is not SectionDetailView section) return;
        if (string.Equals(section.CourseCode, course.Code, StringComparison.OrdinalIgnoreCase)) section.TheCoursesSettingsWereSaved();
    }

    /// <summary>The course this window shows (the selected course, or the selected section's), or null.</summary>
    private string? SelectedCourseCode() => Workspace.Selection switch
    {
        SidebarSelection.CourseItem(var c) => c,
        SidebarSelection.SectionItem(var c, _) => c,
        _ => null,
    };

    /// <summary>A text box's own undo, or null for none.</summary>
    private static EditUndoTextBox? UndoOf(Control? textBox)
    {
        return textBox switch
        {
            TextBox box => new EditUndoTextBox(box.CanUndo, box.CanRedo, box.Undo, box.Redo),
            RichEditBox rich => new EditUndoTextBox(rich.TextDocument.CanUndo(), rich.TextDocument.CanRedo(),
                                                    () => rich.TextDocument.Undo(), () => rich.TextDocument.Redo()),
            _ => null,
        };
    }

    /// <summary>Whether focus is in the menu bar or an open menu (an item clicked, a title reached by the keyboard).</summary>
    private bool FocusIsInTheMenus()
    {
        if (IsClosed || Content?.XamlRoot is not { } root) return false;
        return IsInTheMenus(FocusManager.GetFocusedElement(root) as DependencyObject);
    }

    /// <summary>
    /// Whether an element is the menu bar, a title on it, an open menu or one
    /// of its items, or inside one of them; or the popup an open menu sits in.
    /// Seen in the VM: the keyboard passes from the title through the menu's
    /// popup to the menu, so the popup must count or the box is forgotten
    /// on the way in.
    /// </summary>
    internal static bool IsInTheMenus(DependencyObject? element)
    {
        for (DependencyObject? at = element; at is not null; at = VisualTreeHelper.GetParent(at))
        {
            if (at is MenuFlyoutItemBase or MenuBarItem or MenuFlyoutPresenter or MenuBar) return true;
            if (at is Popup { Child: MenuFlyoutPresenter }) return true;
        }
        return false;
    }
}
