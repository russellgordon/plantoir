# The share's files step fits, and its keys (#992, rulings 154 and 257.5)

Written 2026-12-27 without a machine: not built, no test run. Branch `issue/992-win-files-step-and-keys`, from `dev` 97d8f1d08. Nothing under `contracts/` changed: `oneSheet.moving` leaves the keys to Windows.

**Invariant:** at every size the window can take, every step of the share's dialog shows all of its words and controls uncut, and what the pointer can do in the files step the keyboard can do too, by a key that a visible control or menu item shows.

## What was wrong

- **The words under the tables were cut.** The tables were given the window's height less 472, up to 380. In a window 933 tall it was not the window that ran out: a ContentDialog is never taller than its own `ContentDialogMaxHeight`, 756, which the 472 knew nothing of (WinUI 1.8, `ContentDialog_themeresources.xaml`). It cuts what does not fit, with no scroll bar.
- **The right edge was cut** by 2: the content was made 1120 less 48 of padding wide, and the dialog's border takes 1 at each side.
- **Square corners:** ContentDialog's style gives each button `DefaultButtonStyle`. `DialogButtons.EnablePrimary` set `PrimaryButtonStyle = null`, which takes that away and leaves WinUI's bare button.

## What was done

- `Views/RoomOffered.cs` asks for all the room it is offered. The files step is a Grid whose words are Auto rows and whose tables are the star row, inside one of those: the tables get what the words leave. No height is reckoned from the window's. The open details of the other steps are the same, 200 at most as before.
- The search box, Unit and Answer Keys Only are a `WrapRow`, so a long unit name puts what follows on the next line and does not push it out. No column is narrower than its heading with the sorting arrow.
- `EnablePrimary` takes the style back with `ClearValue`; six lines that set it to null are gone, and `NoDialogButtonIsLeftWithoutAStyle` refuses another.
- Ctrl+Shift+Right and Ctrl+Shift+Left are accelerators of the two arrow buttons, so WinUI presses the visible button, and does nothing while it is grey. The right-click menu shows the key, and so does each button's tooltip, which its frame holds because a greyed button opens none (#1017).
- After a move the keyboard goes to the row now in the same place, or to what was moved once the table is empty. The rows are made again by every move, so it would have been left nowhere.

## The one thing not known: does the list view take the keys?

Read in WinUI's source (1.8, `ListViewBase_Partial_Interaction.cpp`, `KeyboardAcceleratorUtility.cpp`), not tried: `ListViewBase::OnKeyDown` does look at Left and Right whatever is held with them, so it can take them. But the accelerators an element owns (`ScopeOwner`) are asked before that element's `OnKeyDown`. So each list owns one for each button, and the area round them a third. An accelerator scoped to the area alone may come too late. `PlanShareFilesStepUiTests.CtrlShiftRightAndLeftMoveTheSelectedDocuments` presses the real keys and decides.

## Read live, 2026-12-27

- Apple HIG, Sheets: "Avoid displaying a sheet that covers most or all of its window". The dialog keeps an edge of the window at each side. In the smallest window it is as tall as the window, since the words come first.
- Apple HIG, Lists and tables: "Consider ways to preserve readability of text that might otherwise get clipped or truncated."
- Apple HIG, Keyboards: "Respect standard keyboard shortcuts." In the search box Ctrl+Shift+arrow still selects a word: the keys work in the tables only.
- Microsoft, Keyboard accelerators: "document them using the menu item label or tooltip"; "Specifying a tooltip ... overrides this behavior", so the tooltip says the key itself.
- Microsoft, List view, Extended selection: "By using the arrow keys, users can select contiguous items" with Shift. In these lists that is Up and Down.
