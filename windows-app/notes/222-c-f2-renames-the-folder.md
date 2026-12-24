# 222-C: F2 renames the selected folder (ruling 222.10)

Written, not built. Branch `fix/win-f2-renames-the-folder`, from `int/74-fifteenth-window` at 879e1af7b.

## Premise check

- `FormBuilders.StringListEditor` is at 194, as the work file says; the four lists are `CourseSettingsView.xaml.cs` 1514 to 1536, folders with a rename and files without. Holds.
- F2 is the Course menu's (`MainWindow.Menus.cs` 119, 121), and `Invoke` gives way only to a text box. Holds: with a folder's row chosen it renamed the course.
- Not already so. No sentence was needed: the menu shows "F2" beside "Rename…", as ruled.

## The trap: does a handled key stop an accelerator?

Microsoft, "Keyboard accelerators", read live on 2026-12-24: "The preview input events are fired before any other events. If you don't handle these events, the accelerator for the element that has the focus is fired, followed by the KeyDown event." For `KeyDown` the page gives an order and no such plain sentence. So the key is taken in `PreviewKeyDown`. An accelerator on the list was not used: unscoped, it would answer F2 from the whole window.

## What changed

- `Views/FormBuilders.cs` only: F2 on the panel (list, + and −), F2 on the + flyout, "F2" in the row's menu. `MainWindow.Menus.cs`, `SidebarPane.xaml.cs` and the contract are not touched.
- The New Course wizard uses the same builder with no rename: F2 does nothing there, as before.

## After the review

- **C1, an open menu or note.** In a folder's menu F2 closes it and renames the folder the menu is for; in a file's menu and in a note it does nothing. The review's place for it, the presenter alone, would have missed the note: Microsoft's `FlyoutPresenter` is no tab stop, so `FlyoutBase::OnPresenterLoaded` gives the keyboard to the POPUP. `HearKeysIn` listens on both.
- **C2, the tick lists.** `MembershipToggleList` and `SidebarVisibilityTable` spend F2.
- `KeyboardAcceleratorTextOverride` has a line of its own now: inside the braces it turned `SameWordsAsTheMacTests` red.

## The keyboard after Remove (`MarksPoolRemovalUiTests`, red twice in VM C)

`AFoldersRowHasAMenuAndADoubleClickRenames`: "after Remove the keyboard is on no row of the table". By reading: a removal in Course Settings asks for the whole form to be drawn again (`ChangedAndRedraw`, `RebuildProtectedRows`), and that comes before the menu has finished closing. `menu.Closed` then gave the keyboard to a table no longer on the page. Delete had the same end: it gave the table the keyboard, and the redraw then took the table away. Two changes: the removal is carried out when the menu has closed, and `BuildFormKeepingTheField` gives the keyboard to the list that takes the old one's place. The window test looks at the keyboard after the file is written, since before that it could see the table about to go.

## For the clerk

- Build the app, Plantoir.Tests and Plantoir.UiTests.
- `ListTablesSourceTests`, `SidebarRowInTheListTests`, `AcceleratorDialogGateTests`, `HarnessSourceRuleTests`.
- In the window, once `issue/1139-real-presses` is in: `FolderListF2UiTests`, `MarksPoolRemovalUiTests`, `ListTablesUiTests`. It uses only helpers both trees have, so it builds on either.
- Also `SameWordsAsTheMacTests` (it reads the menu's "Rename…" line).
- Must-fail rows: `vm-tools/guest/222-c-mustfail.json`.

## Set aside

- The success criteria headings: their rows can be renamed too, and F2 there still renames the course. A question with the owner (the review's first).
- Help's `course-folders.md` ("Rename a folder") does not mention F2: a line for the Help writer, its words for the owner.
