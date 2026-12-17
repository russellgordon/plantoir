# #949 E1 (Windows): Edit > Undo and Edit > Redo act on the front window's folder

Writer started 02:27 on 2026-12-17; hard stop 04:37 (130 minutes). Budget 130k tokens.

## Split taken: E1a here, E1b the window

The brief's split point. This branch is E1a: the Core model and its tests.
E1b owes: the `EditMenu` MenuBarItem between File and Course (`MainWindow.xaml`,
`BuildMenuBar`, the title lists, the comment on Ctrl+Z), the refresh points
wired (`App` activation, window closing, a list change), the answer applied in
`MenuIsOpening`, the focused text box rule, the Obsidian question before a move
of a course (`UndoObsidianHold.AnswerForTheNamedStep`), `ShowTheResult` (course
selected, re-read keeping unsaved Course Settings edits), `contracts/` →
`subjectMenus.layout.menuBar.windows` gaining "Edit" (so a Mac gate), the look
at the open menu in VM A, documentation 12 and PROGRESS.md. Must-fail rows 1
(Edit left out), 7 (text box) and 8 (re-read drops an edit) of the brief are E1b's.

## What E1a holds

- `Plantoir.Core/Undo/UndoMenuAnswer.cs`: `UndoMenuJudged` (the answer, the
  course in brackets decided by `Shown(front)` when the menu opens),
  `UndoMenuTitles` (menuTitleCases letter for letter, the class word),
  `UndoMenuReading` (judged on the thread pool, a thread seam),
  `UndoDoor.JudgeForTheMenu` (the move's own checks, writing nothing, no lock),
  `UndoDoor.Undo(long namedSeq)` / `Redo(long namedSeq)`.
- `UndoDoor.Move`: a named step that is not the newest now is
  `AnotherChangeIsUnderWay`, before anything moves (u7-14c item 4).
- `Plantoir.Core/Undo/EditUndoMenu.cs`: the window's model: the front folder's
  list (the app passes `FrontmostWorkingFolder`), `Refresh`, `Shown`, `Choose`
  (one trail line "undid or redid a change" on a move, none on a refusal).
- `ActivityTrail.Event.UndidOrRedidAChange` ("undid or redid a change").

## Step 0

1. Ctrl+Z in a text box, the preview, the sidebar, a ContentDialog: not
   measured (no Edit menu in this piece); E1b's.
2. A UI-thread caller waits on a list's lock: yes. `AppSettings.ChangeAsAStep`
   (`Plantoir.Core/Models/AppSettings.cs` 380) performs the Settings step
   synchronously from the Settings window's handlers, on the UI thread, through
   `UndoDoor.Perform` and `UndoJournal.WithLock` (up to `LiveWait`). **u7-11 owed.**

## Quotes followed

From the ORDER section 2 (read live 2026-12-17 by the brief writer; not re-read
here): Microsoft, Keyboard accelerators: "Undo | Ctrl + Z", "Redo | Ctrl + Y";
"If a control is disabled, the associated accelerator is also disabled."
Apple HIG, Undo and redo: "Help people predict the results of undo and redo as
much as possible… you can modify the menu item labels to identify the result."
They bind E1b's menu; E1a's titles follow the first HIG line.

## Ledger rows let go

`UndoMenuTitleCases` (all 54), `UndoMenuAnswerCases` (14 of 15),
`ActivityTrailEvents` "undid or redid a change". `Reason899U7_13` and
`Reason899M2` removed. Kept: "a step whose section something else holds" under
the new `Reason949E2` (E2 takes the lease).

## Parked

- The answer replay maps each contract situation to the judged kind by
  `menuAnswerCasesHow`'s rules; the judging of nothing, ready, page changed
  since and Redo is driven through real lists in `EditUndoMenuTests`.
  unreachable, notReadable and redoDropped are not driven through a real list here.

## Set aside

None.
