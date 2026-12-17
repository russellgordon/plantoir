# #949 E1f (Windows): the last of the Edit menu

Writer started 03:53 on 2026-12-17; hard stop 05:33 (100 minutes). Base
`day16/win-next` 04adb8dc1 (E1e, W10). Branch `issue/949-e1f-the-last-of-the-edit-menu`. Budget 100k.

## The looks (VM A, own Debug build; window-only pictures in vm-tools/runs/949-e1f-look, not committed)

Driven by a throwaway UI test (local branch look/949-e1f, never pushed).

- **An unsaved Course Settings edit survives an Undo: right.** Course name
  typed to "Look CourseY" and left unsaved, Ctrl+Z out of the box: the Hide
  Pages step was undone (page published) and the window went to the step's
  section; the course selected again still shows "Look CourseY" with Save
  enabled, and the file still says "Look Course". Nothing to fix.
- **Two windows on two folders, each its own Undo: right.** After Hide Pages
  in window 1, Ctrl+N, then window 2 opened a second folder: window 2's Edit
  showed plain greyed Undo and Redo, window 1's "Undo Hide Pages". Ctrl+Z in
  window 2 moved nothing (page still hidden); Ctrl+Z in window 1 undid it
  (window 1 then "Redo Hide Pages"; window 2 still plain greyed). Nothing to fix.
- Seen on the way (parked): window 2 on the SAME folder with no course
  selected showed "Undo Hide Pages (UILOOK)".

## Done

- **E1e's review, MEDIUM 1.** After the yes to the Obsidian question, the
  check that the named step is still next runs on the thread pool
  (`ClosingObsidianAsync` takes `Func<Task<bool>>`; `EditUndoMenu.Choose`
  passes `Task.Run`). Test: `EditUndoMenuObsidianTests.AfterTheYesTheNamedStepIsJudgedOffTheWindowsThread`
  (run on one thread with its own context, as the window is).
- **W10's review, MEDIUM 1** (test only): `PreviewHeldActivityLinesTests.AnOutsideAssistantsRebuildMakesNoStepAndStillWritesTheHeldLinesInOrder`.
- **Held rows, two of three**, through real lists: a step this version
  cannot read at the head (`AStepThisVersionCannotReadAtTheHeadGreysUndoPlain`)
  and a redo refused and dropped (`ARedoRefusedAndDroppedGreysRedoPlain`);
  let go from `Reason949E1Judge`; the replay count follows (`cases.Count - 2`).
- Must-fail rows: `949-e1f-mustfail.json` (4).

## Not done

- The Settings change row: the menu's door reads the app's own settings
  file (`UndoAppSettingsPlaces` → `AppSettings.DefaultPath`), so a real list
  needs `PathOverride` in a `SharedActivityState` class; not started (budget).
- L2 of `2026-12-17-review-1083-win.md`; E1a's LOW 1 (the Mac's log line); E1d: not started (budget).

## Runs (VM A)

- e13af11f3, 17 classes: 196 passed, 1 skipped, 0 failed of 197.

## Parked

- A second window on the same working folder, with no course selected, shows
  "Undo Hide Pages (UILOOK)": the course in brackets as for another course.
  menuAnswerCases has no row for a window with no course selected; which
  does the Mac show, the bracket or none?

## Set aside

None.
