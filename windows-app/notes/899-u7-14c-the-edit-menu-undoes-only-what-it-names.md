# #899 u7-14c (Mac): Edit ▸ Undo moves only the step it names

Brief: `vm-tools/briefs/2026-12-16-u7-14c-the-edit-menu-undoes-only-what-it-names.md`.
Base: `issue/899-u7-19b-unit-word-rename-known-everywhere` (aa9a86772). Hard stop 05:25 (director's prompt).
HIG "Undo and redo" read live: "Help people predict the results of undo and redo", "Show the results of an undo or redo".

## Item 4 (MEDIUM 4): the judged step goes to the move — DONE

- `UndoMenuJudgedAnswer.seq`: the number of the step the item was titled for (nil for greyed plain).
- `EditUndoCommandsModel.move` takes `(UndoDirection, UndoJudgedStep)`; `choose` passes `.numbered(judged.seq)` (or `.noStep`).
- `UndoLeaseTaking.move(_:in:named:)`: when the newest step judged now is not the named one, it returns
  `.anotherChangeIsUnderWay` before any lease is taken; `choose` says nothing for it (as today) and
  `menuState.refresh()` reads the menu again, so the teacher chooses from a true title. Repaired silently,
  no new sentence.
- The course shown is the moved step's: `choose` shows it only when the outcome's `seq` is the judged one.
- Tests (red first, in a real build, for the right reason): `EditUndoCommandsTests.testTheMoveIsToldTheStepTheItemNamed`
  (move told `.notJudged`), `testAMoveOfAnotherStepShowsNoCourse` (TST1O shown), `UndoHoldsTheLeaseTests.testAMoveNamedForAnotherStepMovesNothing`
  (step 1 undone under a move named for step 7). Rows: `899-u7-14c-mustfail.json` 1 to 3.

## Item 3 (MEDIUM 3): a sheet or alert in any window — DONE

- `EditUndoFocus.sheetOrAlertIsOpen(keyWindow:modalWindow:everyWindow:)`, read by `now()` with `NSApp.windows`:
  an app-modal alert (`NSApp.modalWindow`), the key window being or carrying a sheet, or ANY window carrying
  a sheet (`attachedSheet`, which a SwiftUI `.sheet` and a sheet-modal `NSAlert` both are).
- Test: `EditUndoCommandsTests.testASheetOnAnotherWindowIsSeen` (a real window with a real sheet, no key window),
  red first with the key window alone looked at (`XCTAssertTrue failed`). Row 4.

## Item 2 (HIGH 2): the Obsidian question before a move that needs it — DONE

- `choose` asks `obsidianCheck` first, in either direction: the open vaults read as the rename reads them
  (`FolderActions.openVaultPathsNow`, nothing asked when none is open), the list judged off the main actor
  (`obsidianAnswer`, `@concurrent`, `UndoObsidianHold.answer(in:)`).
- `.closeObsidianFirst`: the question in the contract's words already built by U4d 6b (`obsidianHoldTitle`,
  `obsidianQuestion(for:openVaultCount:)`, `obsidianHoldButton(for:)`, and Cancel, on Escape), an `NSAlert`
  run modally. Cancel: nothing moves, the menu is read again. The button: `WorkspaceModel.closingObsidian`
  around the move (quit, move, repoint only if moved, reopen). No new sentence.
- Tests: `testObsidianIsAskedFirstAndCancelMovesNothing` (red: the move ran unasked),
  `testObsidianClosedAroundTheMoveOnYes` (red: no quit/reopen around the move). Rows 5, 6; row 2's `find`
  follows the move's new line. Both directions share one path; the Redo direction's question is not yet
  driven by a test (the fake move cannot make a Redo; for the u7-14b UI class).

## LOW 5: the comment made true to the code — DONE (comment only; the case waits for PARKED 18)

## Left for a later writer (not started)

- Item 1 (HIGH 1, web views): left whole; it needs a real `WKWebView` measurement of its own undo, which did not fit before the 05:25 stop.
- LOW 6 (select the course as it is now called after Undo New Course or Rename Course), LOW 7 (`undoMenuFolderPath`
  in `init`'s UI-test fixture branch: no unit test reaches `RealHome.isUnderUITest`, so it belongs with the u7-14b
  UI class), LOW 8 (measure in the u7-14b UI class).

## Classes run

EditUndoCommandsTests, UndoHoldsTheLeaseTests, UndoMenuAnswerTests, UndoMainActorNeverWaitsTests, UndoWriterScanTests,
UndoRealTrashProofSeamTests, UndoNothingStartsWhileUndoingTests, UndoJournalCoreTests, UndoJournalContractTests,
ObsidianNeverClosedUnaskedTests, ObsidianFolderTests, UserFacingLabelWordsTests, KeyEquivalentPlacementScanTests,
SheetConventionScanTests, SheetTitleScanTests, TextFieldStyleScanTests, UITestLaunchTripwireTests, RealHomeTripwireTests,
PreferencesSeamTripwireTests, AppRulesContractTests, SharedRulesContractTests, ActivityTrailWiringTests: all passed.
`contracts/` unchanged.
