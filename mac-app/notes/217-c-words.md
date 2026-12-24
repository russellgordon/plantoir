**The invariant.** When a section was not rolled over, the reply says that first and says the pages are safe; and the row for a page that does not exist yet promises only what will happen: students see it when it is published, not when it is written.

# What is said after a roll over that did not happen, and about a new page (#1160, #1151; rulings 217.6, 217.7, 217.8)

Started 2026-12-24, 11:40; hard stop 13:10. Branch `issue/1160-rollover-and-make-room-words`, from `int/74-fifteenth-window` bef0fedab.

HIG, read through the page the owner answered (page four, questions 6 to 8): Alerts, "be complete and specific, without being verbose"; Writing, "Create a list of common terms, and reference that list to keep your language consistent."

## What changed

- **217.6.** `undo.wording.rolloverNothingElseWasChanged` is now `rolloverDidNotHappen`, with {course}, {section} and {said}. Mac `RolloverStoppedAfterARecordMoved.didNotHappen`, Windows `RolloverStillMovedWording.DidNotHappen`; the course and section are passed in. Said only when a roll over was refused AND an older website record could not be put back. "Nothing was changed: …" stays for every other refusal, where it is true.
- The contract's note on `aRecordStillMoved` no longer says the reply never names one of Plantoir's files: {said} is the refused step's own reason and may name the file it stopped at.
- **217.8.** `menuMakeRoomNewPage`, and the eight rows of `insertion.table.cases` that hold it.
- **217.7.** No code. One sentence in `insertion.table.note`: Date now is blank for a new page.
- `help/MOVING.md`: the `make-room` line that waited for these words is gone. No Help page quoted them, and none became untrue.

## What the packet had otherwise

- Eight rows hold the words, on seven lines.
- `RollOverLastStepTests` never read the old reply; it holds the activity record's lines, which do not change.
- `SectionVerbSheetLastStep.swift` had the old words in a comment too.
- `UndoRolloverLegacyRecordTests.ARefusedStepPutsTheBroughtInRecordBackSoNothingWasChanged` asserted that the OLD words were absent, which would always pass now. It asks about the new words, and must-fail row 6 breaks it.

## Run

2026-12-24, through `xlock.sh`: red first (12 failures in 5 tests: `UndoRolloverStepTests`, `UndoSweepFindingsTests`, `MakeRoomTableTests`, `AssistContractTests`), then green, 88 tests in six classes: those four, `RollOverLastStepTests` and `ContractTextShapeTests`. The must-fail rows were not run.

## Windows: written, not built

A clerk builds the app and runs, in `Plantoir.Tests`: `UndoRolloverLegacyRecordTests`, `MakeRoomTableTests`, `ContractTests`, `InsertClassesTests`; in `Plantoir.UiTests`: `SectionVerbsUiTests.MakeRoomShowsItsPlanAsATable_ThenDoesIt`. Must-fail rows: `vm-tools/guest/217-c-mustfail.json`, 1 to 4 Mac, 5 to 8 Windows.

## For the owner

The assistant's own plan says "New, and unpublished until you write it:" (`ClassInsertionPlanner.describe`, `InsertPlan.Describe`), and on both platforms the answer once room is made says "The new pages are unpublished until you write them." Ruling 217.8 is about the table, so these stay as they were.

## Set aside

None.
