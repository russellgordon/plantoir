# 873-9a: a whole-course restore that worked and kept files says where, once, in the "is restored" alert (#873, the mac's #909), 2026-12-07

Branch `issue/873-9a-the-restored-alert-says-what-was-kept`, stacked on `issue/873-5g-a-restore-killed-while-unpacking-is-cleared-away` at 57f7d81ea (the prompt's base; the brief named 8b, and 5g sits on 8b). Tests first: 88cc41d5c (built and run red in VM A before it was pushed). Product: fb908e01d, then c3afef7e5 (a test's assertion read the trail line's own words). No `contracts/` change, no Mac change.

## For PROGRESS

- `RestoreWholeCourseWording.RestoredTitle(course)` (`restoredTitle`) and `WhatWasKept(Restored, course)`: `keptWhatWasInTheFolder` when `KeptWhatWasReplacedAt` is set, then `keptWhatTheArchiveMayNotHold` when `KeptWhatTheArchiveMayNotHoldAt` is set, joined by `"\n\n"`, null when neither. Pure.
- The door, `SidebarPane.RestoreWholeCourse`: keeps the engine's `Restored`; after `Reload`, the course selected and `ApplyState`, when `WhatWasKept` gives a message, `ShowError(RestoredTitle, message, waitForTheSlot: true)`: Windows' existing alert, one OK. Outside the try, so a dialog failure is never said as "Could not restore". Restore from Archived (`ConfirmRestore`) unchanged: it shows nothing on success, as the mac's `restore(_:)`.
- Ledger: `restoredTitle` out of the `RestoreWholeCourseWording` row; `Reason873Shown` rewritten to name only what is still held and its owner (`didNotFinishTitle` 873-9c, the three `confirm…` keys 873-9b, `keptFoldersTake` never shown, ruling 5, leaves with the mac's 785b-7).
- Riding: review 2b LOW 1, `RestoreSettle.Sentence`'s stopped branch no longer adds `StoppedPartWayArchived` at the next reading. Review 2a LOW 3, the `<see cref>` in `AssistSectionRestore.cs` names the overload taking `Func<UndoListForARestore>`. The misplaced `newcomersKept` summary moved onto `NewcomersKept`. Review 3b LOW 1, a restore refused for a busy Undo list is thrown with `beforeAnythingMoved: true`, so its trail line says "it could not finish", not "a file could not be moved". Review 3b LOW 2, documentation 12's heading at 7112 now says "on Windows since #873".

## Mac places copied

- `mac-app/QuartzTeachers/Models/WorkspaceModel.swift` 2967 to 2973 (`restoreBackup`: `sentenceForWhatWasKept`, then `backupProblemTitle = restoredTitle`, `backupProblem = kept`) → `SidebarPane.xaml.cs` `RestoreWholeCourse`, the `if (kept is not null)` after the try.
- `mac-app/QuartzTeachers/Models/WholeCourseRestore.swift` 534 `sentenceForWhatWasKept` → `RestoreWholeCourseWording.WhatWasKept` (without `picturesNotPutBack`: #912).
- `mac-app/QuartzTeachers/Models/RestoreWholeCourseWording.swift` 100 `restoredTitle` → `RestoreWholeCourseWording.RestoredTitle`; 108 `keptWhatWasInTheFolder` → `KeptWhatWasInTheFolder` (already there).
- `mac-app/QuartzTeachers/Views/SidebarView.swift` 520 to 525 (the backup alert, one "OK") → `SidebarPane.ShowError` (a ContentDialog with `CloseButtonText = "OK"` only), `waitForTheSlot: true` as `RestoreOneSection` uses it.

## For documentation 12

A whole-course restore that worked and kept files says where, once, in the alert titled `restoredTitle` with one OK, waiting for any dialog still on screen; a restore that kept nothing, and every restore from Archived, shows no alert.
A busy Undo list's refusal is noted on the trail as "it could not finish", since nothing moved.

## Red lines (tests first, 88cc41d5c, VM A)

- `RestoreWholeCourseContractTests` 5 of 117 failed: `RestoredTitleIsTheContracts`, `WhatWasInTheFolderAloneIsItsOneSentence`, `WhatTheArchiveMayNotHoldAloneIsItsOneSentence`, `BothAreSaidInTheContractsOrderWithOneBlankLineBetween`, `EveryOtherWordingKeyIsHeldByName` (`restoredTitle` both said and held). `ARestoreThatKeptNothingSaysNothing` passed against the stub (a guard).
- `RestoreSettleTests` 1 of 52: `AStoppedRestoreFromArchivedSaysNoInArchivedSentenceAtTheNextReading`.
- `UndoRestoreSetAsideSectionTests` 1 of 22: `AWholeCourseRestoreRefusedForABusyListWritesItCouldNotFinish` (the line said "a file could not be moved").
- `WholeCourseRestoreUiTests` 2 of 2: (a) "no alert titled WCR3U is restored; the dialog on screen: none" (the right reason); (b) failed on its selection marker (a sidebar row's SelectionItem), rewritten to `openFoldersHelpButton`, `DrivenApp.SelectCourse`'s own marker, before the product run.

## Runs (VM A, once each, at fb908e01d / c3afef7e5)

`RestoreWholeCourseContractTests` 117/117, `RestoreSettleTests` 52/52, `UndoRestoreSetAsideSectionTests` 22/22 (at c3afef7e5), `NamedGapLedgerTests` 8/8, `DialogTitleScanTests` 7/7, `QuestionDialogScanTests` 16/16, `UndoWriterScanTests` 5/5, `UndoOpKindsContractTests` 78/78, `RestoreTrailTests` 11/11, `WholeCourseRestoreUiTests` 2/2 (the UI suite form, which builds the x64 app first).

## Must-fail lines

`vm-tools/guest/873-9a-mustfail.json`, five rows, ASCII, each `old` once at the head. Not run by the writer.

1. `WhatWasKept` drops `keptWhatTheArchiveMayNotHold` when both are set: `BothAreSaidInTheContractsOrderWithOneBlankLineBetween`.
2. Joined by one newline: the same test.
3. The door's condition inverted (`suite: ui`): `WholeCourseRestoreUiTests.ARestoreThatKeptWhatWasInTheFolderSaysWhereInTheRestoredAlert`.
4. `StoppedPartWayArchived` put back at the next reading: `AStoppedRestoreFromArchivedSaysNoInArchivedSentenceAtTheNextReading`.
5. The busy list's `beforeAnythingMoved: true` removed: `AWholeCourseRestoreRefusedForABusyListWritesItCouldNotFinish`.

## For the clerk

`win-proof.sh vma 873-9a c3afef7e5 RestoreWholeCourseContractTests,RestoreSettleTests,UndoRestoreSetAsideSectionTests,NamedGapLedgerTests,DialogTitleScanTests,QuestionDialogScanTests,UndoWriterScanTests,UndoOpKindsContractTests,RestoreTrailTests --red 88cc41d5c --red-classes RestoreWholeCourseContractTests,RestoreSettleTests,UndoRestoreSetAsideSectionTests --mustfail guest/873-9a-mustfail.json` (row 3 is a UI row and is skipped there).

## For the director

- Mac follow-up (review 3b LOW 1): the mac's `WholeCourseRestore.swift` 486 to 497 sends a reason-only `leftAsItWas` for a busy Undo list to `.aMoveFailed`, so its trail says a file could not be moved when none did. Windows now notes it `OtherProblem` ("it could not finish"). Nothing under `mac-app/` was changed.
- None parked.

## Self-check

1. One invariant (the restored alert), plus the riding lows the brief names; nothing on screen the mac does not show at the same moment: same title and message by key, one OK, after the reload and selection.
2. The title and both sentences come from `RestoreWholeCourseWording` by key; the unit and UI tests read them from `course-management.json`.
3. `waitForTheSlot: true` (`ShowWhenTheSlotIsFree`, never dropped); `WhatWasKept` null shows nothing (UI test b).
4. Ledger true: `NamedGapLedgerTests` 8/8 and `EveryOtherWordingKeyIsHeldByName` green; `Reason873Shown` names only what is held and by whom.
5. Tests-first commit 88cc41d5c compiled in VM A (stubs for the two new members); red tests named above. Every must-fail `old` ASCII and once at the head (checked with grep).
6. No run left going; only VM A's lock, which names this piece, taken and given back; VM parked.
