# #899 u7-19b: every window knows a Rename Unit Word is under way, record or no record

Writer started 04:34, hard stop 05:25 (by the clock). Branch `issue/899-u7-19b-unit-word-rename-known-everywhere` from u7-14's head 86a328654 (holds u7-19).

## For PROGRESS

While the unit word is being renamed, live or shadow, every window, the built-in assistant and another program know it from one `CourseActivity` claim (`UnitWordRenameClaim`), as they do for Rename folder; the rename record now says only that a rename stopped part way, in shadow.

## The claim

Taken before the rename's plan (the sheet's `performRename`, after `busyProblem`; `UnitWordRenamer.rename` before `readEveryPage`; `carryOut` takes its own when no caller's claim is passed), let go by `defer` on every way out. A second claim for the same course is refused with Round 15's `unitWord` sentence. Another program (the outside assistant's server) knows from this process's course-wide `build` lease, written by `WorkLeaseRegistry.reconcile` while the claim is held (as for a whole-course restore), so its build of the course declines.

## The readers (git grep), and what each does now

- Add Class… in a new unit and as a copy, the menu's runner (`AssistToolRunner` duplicate path and `menuNewUnitWaitsForARename`): both ask `UnitWordRenamer.addClassWaits(in:)`: the claim first, refused with the Round 15 pattern (new contract key `addClass`: "The {noun} could not be added because another change to {CODE} is still being made." + waitAMoment), then the record as before.
- Add Class…'s sheet greying (`SectionVerbs.addClassFacts`): unchanged, PARKED (no ruled reason line for a running rename; the click is refused as above).
- Restore Section N: offer withdrawn while the claim is held (`OneSectionRestore.renameHoldsTheSections(of:)`, read at `WorkspaceModel` offer); the refusal says Round 15's `restoreSection` sentence while the claim is held, the record's words otherwise.
- The Rename sheet in another window: `UnitWordRenameSheet.busyProblem` refuses with Round 15's `unitWord` sentence.
- `isRenamingAFolder` / `longChangeIsUnderWay` readers (Save, Preview, Deploy, Rename folder, structural holds): NOT changed, PARKED: their reason lines all name a folder or the course rename; none is ruled for a unit word.
- Doc at `UnitWordRenamer.interruptedRenameTarget` says what the signal is now.

## LOWs

- Contracts: `file-formats.json` folderRenameRecord.note, `shared-rules.json` recordNotWrittenWhy and interruptedRename.why say shadow only (u7-19), claim is the running signal (u7-19b), go with shadow mode in u7-21.
- Live kill just after the begin line: `UndoUnitWordRenameStepTests.testLiveARenameKilledAfterItsBeginIsWholeBeforeAndLetsGo`, `UndoRenameFolderStepTests.testLiveARenameKilledAfterItsBeginIsWholeAfterRecovery`.
- Stale comments: `CourseSettingsView.swift` (record shadow only), `SpecialFolderRenamer.swift` (RenameRecordClaim doc).

## For documentation 12 (Windows)

Windows copies: a unit-word rename claim in its course activity, taken before the plan and let go on every exit, read by Add Class in a new unit or as a copy (refused with `refusedForAnotherChange.addClass`), Restore Section N (withdrawn; refused with `restoreSection`), the rename sheet (refused with `unitWord`), and a course-wide build lease while held. Contract: new key `undo.wording.refusedForAnotherChange.addClass`, held on Windows by the existing whole-member hold `refusedForAnotherChange` (Reason899U7_22) in NamedGapLedger.cs; no new ledger row.

## Runs

- Tests first 1aab85312 (readers stubbed so the tests compile), seen RED (`.dd/u7-19b-red.log`): 3 new unit-word tests, 10 failures, each "no claim" / "does not know" / "no lease" / second rename not refused; the folder afterBegin test passed (a characterization, LOW 2).
- Green: 575 tests in 36 of 36 classes (`.dd/run-green.log`): UndoUnitWordRenameStepTests, UndoRenameFolderStepTests, UnitWordRenamerTests, FolderRenameRefusesCopyAndUnitWordTests, RefusedForAnotherChangeTests, DoorCourseHoldTests, DuplicateAsNextClassTests, OneSectionRestoreOrderTests, WorkLeaseDecliningTests, RestoreDuringAFolderRenameTests and every source-scanning class that reads a changed file (UndoWriterScanTests, BackupTests, SpecialFolderRenamerTests, SharedRulesContractTests, UndoMainActorNeverWaitsTests, SheetTitleScanTests, AccessibilityNamesTests and 19 more).

## Must-fail lines

`windows-app/notes/899-u7-19b-mustfail.json`, 7 rows, each `find` exactly once (checked by script), aimed at code. Not run by the writer.

## Parked

1. While the unit word is being renamed in another window, Add Class…'s "in a new unit" and "as a copy" ways are not yet greyed: what is the line under them? (Today the click is refused with the Round 15 sentence.)
2. Should a Rename Unit Word grey what a Rename folder greys (Save, Preview, Deploy, Rename folder, Add Section and the rest), and with what reason line ("Available once the unit word is renamed"?) — none is ruled.

## Set aside

none

## Gates owed

Both (contracts changed).
