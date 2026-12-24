# A change that could not be saved is said by the system's alert, over its sheet (rulings 219.1, 220.1 to 220.3, 221.1; packet 221-B)

**When a change could not be saved and nothing was changed, the sheet stays as it was and the system's own alert over it says so.**

- One modifier, `stoppedChangeAlert` (`Views/Helpers/StoppedChangeAlert.swift`, in place of `SaveThatStoppedView.swift`), on four sheets: the Section menu's (`SectionVerbSheet`), Roll Over (the same sheet), the links checklist and Get Ready for the Start of the Year.
- The words are the model's: `SaveThatStopped.paragraphsUnderTheTitle` (the row as a line, how to put it right, a full disk, another change) and `RollOverLastStep.Stop.paragraphs`. Another change never says "Nothing was changed.". No sheet reads `asSentences` now, so none can say "ask again". No word is new.
- Buttons as before: Try Again is Return; Cancel, or Done for Roll Over, is Escape and closes the sheet too.
- Behind the alert: the plan or the choice last read (`SectionVerbSheetModel.stageLastRead`), the ticks, Get Ready's plan (`planShown`).
- SwiftUI lets the alert go on any button. The button pressed is kept and acted on once the alert has gone; the going itself means nothing.
- Each stop is a `StoppedChange` with an id of its own, so the same words twice are two alerts.
- Leaving after a stop writes no "cancelled" line in the activity record, as before: "changed nothing" is there already (`cancelVerbSheet`).
- `problemMessages` has three new rows: `changeNotSaved`, `anotherChangeIsStillBeingMade`, `sectionNotRolledOver`, none critical.
- HIG read live 2026-12-24: Alerts ("provide alternative ways to cancel an alert"; the default button trailing) and Sheets.

## Not here
- Add Class, Re-date and Make Room refused for ANOTHER change still say it in the sheet with Done (review 220-C, L3): they never arrive as a stopped save, and giving them Try Again is a button no ruling names. When a page stops them, they do have the alert.
- Help, `roll-over.md` 165: "The sheet says…", "The sheet then ends:" (for the Help writer; words true of both computers).

## Windows
Nothing to build: the dialog itself says it, with no icon (221-D). `QuestionDialogScanTests` walks `problemMessages`, so its `NoDialogHere` has the three new rows: **written, not built**; a clerk runs that class.

## Tests
`StoppedChangeAlertTests` presses Return and Escape on the real alert over the real sheets, off the displays. Must-fail rows: `vm-tools/guest/221-b-mustfail.json`. Pictures: `vm-tools/runs/221-b-stopped-saves/`, by a scratch test kept beside them.
