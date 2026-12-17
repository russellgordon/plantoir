# #949 E1b (Windows): the Edit menu is in the window

Writer started 02:42 on 2026-12-17; hard stop 04:32 (110 minutes). Base
`day16/win-line` 99c72bc0a (E1a). Budget 100k.

## What landed

- `MainWindow.xaml`: `<MenuBarItem x:Name="EditMenu" Title="Edit">` between
  File and Course; `contracts/shared-rules.json` →
  `subjectMenus.layout.menuBar.windows` gains "Edit" (so the Mac gate).
- `MainWindow.EditMenu.cs` (new): Undo (`editUndo`, Ctrl+Z) and Redo
  (`editRedo`, Ctrl+Y) on visible items through the file's own `Add`/`Key`;
  greyed until judged. Titles and greying only from `EditMenuUndo` (Core's
  public door over E1a's `EditUndoMenu`), the front folder by
  `App.FrontmostWorkingFolder` (now internal). Drawn in `MenuIsOpening` and
  after every refresh; the item drawn is handed back to `Choose`, so the step
  moved is the one the title named.
- Refresh points, events only: this window `Activated` (activated or
  deactivated: another window in front, a window closed), and
  `EditMenuUndo.ListGivenBack`, which relays the new
  `UndoJournal.LockGivenBack`: raised in `WithLock`'s `finally`, after the
  lock is disposed, on every hold that was granted (step, Undo, Redo,
  recovery, made or refused). No timer, no delay.
- A focused `TextBox`/`RichEditBox` (at the key, or remembered as a menu
  begins to open): plain "Undo"/"Redo", enabled by its CanUndo/CanRedo, and
  the box's own undo runs; the list is not touched
  (`EditUndoMenu.Shown/Choose(..., EditUndoTextBox?)`).
- After a move: `ShowTheResult` re-reads this window's courses with
  `Workspace.Reload(keepingUnsavedEditsOf:)` → `CourseRereading.KeepingUnsavedEdits`
  (a course with unsaved Course Settings edits is kept as the same object),
  then selects the step's section (or its course when the section is gone).
  One trail line "undid or redid a change" (E1a's, through `UndoTrail.ToTheActivityTrail`).
- The comment on Undo Last Change's missing key corrected (Ctrl+Z is Edit's).

## Not done (out of budget; for the director)

- Step 0 item 1, measured in the running app: NOT measured. Owed: Ctrl+Z
  and Ctrl+Y in a Course Settings text box with a step on the list (does the
  box take the key first, or does the accelerator also fire? the code acts on
  the box either way, so a double undo would show only if BOTH run), in the
  preview, in the sidebar, under a ContentDialog (DialogGate holds the key).
  A redirected run's `accelerators-arrived.txt` shows whether the key arrived.
- The look (menu open, Undo of a hidden page, a Redo): not taken.
- Item 5, u7-11's copy for `AppSettings.ChangeAsAStep` (UI-thread step):
  not started. Seven public setters return bool synchronously to the
  Settings window and to many test classes; making the step off the thread
  in order means an async chain through all of them. A piece of its own.
- Item 6, L2 of `2026-12-17-review-1083-win.md`: not started.
- Win-35's Obsidian question before a move of a course
  (`UndoObsidianHold.AnswerForTheNamedStep`), named in E1a's notes as E1b's
  but not in E1b's brief: not wired. A move of a course from Edit with
  Obsidian open on it runs without the question.
- Documentation 12's menu section and `windows-app/PROGRESS.md`: not written.

## E1a's review, taken here (own commit)

- MEDIUM 1: the list is opened (folder identity file read) inside the thread
  pool in both `Refresh` and `Choose`.
- MEDIUM 2: the four answers (unreachable, notReadable, redoDropped, setting)
  held again by name under `Reason949E1Judge`; driving them through real
  lists is left.
- LOW 2: an overtaken or greyed choice judges the menu again.
- LOW 1 (a trail line for the caught errors): left.

## Quotes followed

E1a's (ORDER section 2, not re-read): "Undo | Ctrl + Z", "Redo | Ctrl + Y";
"If a control is disabled, the associated accelerator is also disabled."
Greyed, never hidden; no hidden key catcher.

## Parked

- Lists changed by another process (the assistant's `plantoir-mcp`) are
  heard only at the next activation: no in-process event exists for them,
  and a watcher was not built.

## Set aside

None.
