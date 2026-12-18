# S5c (#949, Windows): Restore Section is one step

Start 04:38; hard stop 06:38.

Brief: `vm-tools/briefs/2026-12-17-win-S5c-restore-section-is-one-step.md`. Base 94de0ed46 (S5b's head, `dev` 3d51e59c2 in it). Branch `issue/949-s5c-restore-section-is-one-step`. No `contracts/` change. INTERIM-OK: no interim compatibility; the menu always passes its archive, so the step is always made in the app (a call with no archive, tests only, makes none).

## Scope as done: the menu half only

Token budget passed 60k before the assistant half started, so per the brief the assistant half (the button "Restore Section 2" with no question, key `restoreSectionInTheAssistant`, its held zips, the done line, `restoreSectionPutsItBack`, ledger rows `Reason899M6`, the `AssistSectionRestore` and `CourseRestorer.cs` scan entries leaving W9, `UndoMenuAssistantWindows`, the hand-over trail line check) becomes S5d. No interface touched here, so no HIG or Microsoft guidance read.

## As built (menu)

- `Undo/UndoRestoreSectionStep.cs` (new; the mac's `UndoRestoreSectionStep`): action `restoreFromBackup`, madeBy `menu`, holds `section`, section N. Ops: one `replaceContents` at `courses/<CODE>/section<N>`, `outside` from `UndoReplaceContents.OutsidePaths` (called, not copied; S5b's fix to it applies), before = the safety archive (`inZip` the course folder's name, listing `SectionListing` of the live course), after = the backup (listing of the staged payload), `leftOut` = `HoldWhatTheArchiveLeavesOut` (the whole course's, NOT filtered to `section<N>/` as the Mac does; only the section is swapped from it), no add-ons; then each planned page by `UndoLineOps.ForAFile`. Begin through `BeginOnly`; close `applied`; `interrupted` with the set-aside reason on `SectionRestoreStoppedPartWay`; else `failed`/`actionStopped` (left-out zip deleted).
- `CourseRestorer.RestoreSectionFromTheMenu(…, safetyArchive, undo)`: after every refusal, the unpack and `.staged`: plan the pages (`PlanPerSectionKeysFromTheMenu`), begin the step (another change under way -> Restore Section's existing `RefusedForAnotherChange` sentence and trail line; a list that cannot take it (`UndoStepRefusedException`) -> the restore goes ahead with no step, the Mac's u7-6b-2 shadow; no new sentence; whether the door writes "undo could not record a step" for a `BeginOnly` refusal was not checked), record `journalStep`, swap with `ownStep`, `WritePlannedKeys` inside the lock (written only where the bytes still read as planned, else counted not saved). Files outside the section's folder that the restore replaces are left out of the plan.
- `SwapSectionHoldingTheList` takes `ownStep` and hands it to `UndoRestoreSetAside.SwapHoldingTheList`.
- `MenuSectionRestore.Run` passes the archive it made.
- The settle (`isTheMenus`) still calls the old `RestorePerSectionKeysFromTheMenu`; the Mac made it one walk. Not changed.
- Scan: `UndoRestoreSectionStep.cs` entry (1, door).

## Old path, kept or changed (the Mac's 14 points)

1-5, 7, 9-13: kept (no line of them changed). 6: CHANGED, plan then write. 8: kept, all but the restore's own step. 14: added, the begin and close.

## Tests

`UndoRestoreSectionStepTests` (new, 6, of the Mac's 11 in kind): one step of the section and its op (outside expected as the contract's: no links checklist, the published-pages folder in); the shared page in the step; Undo and Redo byte for byte (whole course); not set aside by its own swap; a failed swap closes failed; a refused restore makes no step. Tests first bab1b72c7 (red by build: `safetyArchive:`/`undo:` absent; not run red by the writer).

## Must-fail rows

`windows-app/notes/949-s5c-mustfail.json`: 9 rows, each `old` found once at 8210bb074. Not run. Not written: "the menu passes no archive" (no test drives `MenuSectionRestore.Run` with a list; that wiring is unproven by test). Short of the brief's 12: the assistant's rows go with S5d.

## Not done (unproven)

- The assistant half (S5d).
- No kill test of the step across the swap; no test of a page changed between plan and write (set aside); no `MenuSectionRestore.Run` test with a step.
- `leftOut` not filtered to the section.

## Questions for Russell

- none

## Set aside

- A shared page edited between the plan and the write in the lock: not written, counted as not saved, Undo greyed for it. Trail: the restore's "pages not saved" line.
- A section folder missing when the assistant restore begins: the before zip holds only outside files (S5d's). Trail: "undo could not record a step" if the zip fails.
- A CR LF page under `.publish_state/section<N>.published-pages/`: the assistant route rewrites it, the menu route does not.

## Runs (VM A)

- `s5c-1` at 8210bb074 (14 classes): 187 of 193, 5 failed: the scan count (CourseRestorer.cs 20 -> 21, fixed), three menu tests whose list could not take the step and the restore refused (fixed: the restore goes ahead with no step, as the Mac), and `SectionSwapTests.AWayBackThatDoesNotFinish...` (below).
- `s5c-2` at 3f1b96dd1 (S5b's 4e193af50 merged in; 15 classes, the 14 plus UndoReplaceContentsSectionShapeTests): 195 of 197, 1 failed, 1 skipped. The one failure is `SectionSwapTests.AWayBackThatDoesNotFinishKeepsTheSetAsideFilesBesideTheBackupsAndSaysWhere` ("the file the way back could not move is kept"), the assistant route, which this piece does not change.
- `s5c-3` at 94de0ed46 (S5b's old head, without this piece), SectionSwapTests: the same test fails the same way (13 of 14). Explained and unrelated: it predates S5c.
- Not run: ContractTests, AssistTests, AssistSectionRestoreTests (the assistant half), OneSectionRestoreTests (does not exist on Windows).

## S5d: the assistant half and the menu's leftovers

Start 04:53; hard stop 06:53. Branch as above, from f4f894577. S5b head held: 4e193af50 (`origin/issue/949-s5b-the-door-swaps-a-section` has not moved past it).

### Interface guidance (read 2026-12-18)

- Microsoft, "Command Buttons" (learn.microsoft.com/windows/win32/uxguide/ctrl-command-buttons, updated 2025-03-11), read live: "End the label with an ellipsis if the command requires additional information to execute." and "Use an ellipsis only when additional information is required to perform the action."
- Apple HIG "Buttons": the live page did not render to the reader (script-built); as the Mac's M6 quoted it read live on 2026-12-16: "Append a trailing ellipsis to the title when a push button opens another window, view, or app." The button now opens nothing, so no ellipsis on either platform.

### As built

- Job 1, `SectionSwapTests.AWayBackThatDoesNotFinish…`: a test fault, as S5a's: the moves go in ordinal name order, so `All Classes` (holding a file) moves before `a.md`, and the test asserted `a.md` was the file kept. `FirstMoveHeld` now holds the first moved entry that has a file and says which (`HeldFileInTheSection`); the test asserts that file is kept.
- `UndoRestoreSectionStep.ForTheAssistantWindow` (key `restoreSectionInTheAssistant`, "Undo Restore Section"; madeBy menu, holds section): no safety archive; both sides are zips the step makes in the held place (`<CODE>-section<N>-before|after-<id>.zip`), inZip the course's code, each holding the section's folder and every outside path that is there, every item (no leftOut, no add-ons); the after side laid out in the restore's own staging folder (`RestoreStaging.Folder\undo-after`) and removed again. The list's prune already releases a replaceContents' main zips in the held place (S1); a step not made or failed deletes them at once.
- `CourseRestorer.RestoreSectionSayingWhatWasKept(…, asOneStep, undo)`: pages planned before the swap (`PlanPerSectionKeysForTheAssistant`, the old walk and text), the step begun after every refusal, the unpack and `.staged`, refusals as the menu's (another change -> Restore Section's sentence and trail line; a list that cannot take it -> the restore goes ahead with none), record `journalStep`, swap with `ownStep`, `WritePlannedKeys` in the lock, close by outcome. INTERIM-OK: the window always passes `asOneStep: true` (the public `AssistSectionRestore.RestoreSayingWhatWasKept`); the internal test overloads without it make no step, as the menu's call with no archive.
- The window: the dialog, `ConfirmationTitle`, `ConfirmationMessage`, `GoAheadTitle` gone; the button reads `ButtonTitle` "Restore Section 2" and acts at once; `AssistSectionRestore.CheckBeforeRestoring` runs the refusals on the window's thread, the restore runs off it (`Task.Run`), the button greyed (`_isRestoring`) while it runs. Done line ends "To take this back, choose Edit > Undo." after the pages sentence when there is one (`EditUndoTakesItBack`).
- `restoreSectionPutsItBack` said as the contract says (no ellipsis); ledger row and `Reason899M6` let go.
- `UndoMenuAssistantWindows`: E5 built it (`MainWindow.EditMenu.cs` `UndoFromTheAssistantWindow`); nothing here. Hand-over line: written already (949-w5); nothing here.
- Job 3: `leftOut` filtered to `section<N>/` (`HoldWhatTheArchiveLeavesOut(…, insideOnly:)`); "undo could not record a step" (nothing changed) written by the step for any begin refused but another change under way, both routes; `MenuSectionRestore.Run` tested with its step.
- Scan: `UndoRestoreSectionStep.cs` 1 -> 9 (door); `CourseRestorer.cs`, `RestoreRecord.cs`, `RestoreSettle.cs`, `RestoreSwap.cs` from `waitsFor: W9` to `notAStep` (the Mac's kind for each; the brief said `door` for CourseRestorer, but it is not the door, and the Mac lists it `notAStep`); `W9` constant removed. `AssistSectionRestore.cs` writes nothing: no entry.

### Tests (S5d)

`AssistRestoreSectionStepTests` (new, 8, the Mac's 8 in kind but the two window ones: off the main thread and the assistant in front, which no unit test reaches on Windows; plus could-not-record and the contract's sentence). `UndoRestoreSectionStepTests` +3: leftOut inside the section only, could-not-record, `MenuSectionRestore.Run` makes the step; outside expected as the contract's five literally. Tests first 8e8714e97 (red by build).

### Must-fail rows

17 in `949-s5c-mustfail.json` (S5c's 9, rows 5 and 9 re-anchored to be unique, plus 8 for S5d), each `old` found once at the S5d head. Not run.

### Not done (S5d)

- No kill test of the step (killed at each point, all or none after recovery), either route.
- The settle (`isTheMenus`) still the old walk, as S5c left it.
- No look in the VM at the window (the brief's one look): owed to the clerk.

### Questions (S5d)

- none

### Set aside (S5d)

- The three above stand. (The fix round took out the line about a list that cannot take the step: it was not the Mac's behaviour, which refuses, and is now fixed; see "Fix round".)

### Runs (S5d, VM A)

- `s5d-1` at fb7664382: did not build (`SectionRestoreTests` named the question's words). Fixed.
- `s5d-2` at d66835388 (10 classes): 104 of 111, 6 failed: five test faults (a backup named so `BackupItem.From` does not read it; the done-line pages test; the menu's Run test), fixed.
- `s5d-3` at 40a54c52a (22 classes): 290 of 292, 1 failed (the menu's Run test used a teacher's backup: "not made for Section 2"), fixed.
- `s5d-4` at 7394e86e9 (S5b's 0e1e22cc4 merged in; the same 22 classes): 291 of 292, 0 failed, 1 skipped. Classes: UndoRestoreSectionStepTests, UndoSectionContentsTests, MenuSectionRestoreTests, MenuSectionRestoreClickTests, SectionSwapTests, SectionRestoreTests, UndoRestoreSetAsideSectionTests, UndoWriterScanTests, NamedGapLedgerTests, OneSectionRestoreContractTests, RestoreRefusesADifferentCourseTests, UndoReplaceContentsSectionShapeTests, ARefusedCopyTests, UnitWordRenameRefusesAtTheClickTests, AssistantRefusesDuringARenameTests, PictureNamesWindowsAllowsTests, ContractTests, AssistTests, AssistRestoreSectionStepTests, FolderRenameShownTests, UndoHeldByZipTests, UndoRemoveCourseStepTests. (`AssistSectionRestoreTests` does not exist.)

## Fix round (review 2026-12-18-review-949-s5c-s5d)

Start 05:23; hard stop 06:53. Base 0a90e0c37.

- MEDIUM 1: the two `catch (UndoStepRefusedException) { step = null; }` blocks are gone; the refusal reaches `MenuSectionRestore.Run`'s alert and the window's Problem line, as the whole-course restore's does. `Begin`'s `return null` (a backup or archive outside the working folder) is now "undo could not record a step" with "the list could not be written" (the door's `WordFor` word, the Mac's `couldNotRecordTheStep`), then the refusal; `Begin` returns `string`. Both `AListThatCannotTakeTheStepWritesCouldNotRecord` tests assert the restore is refused, the course is as it was, one could-not-record line and an empty held place.
- The three menu tests that had their restore refused (`APageThatCouldNotTakeAKeyIsCountedOnTheTrail`, `ASectionRestoreThatKeptNothingWritesNoKeptFilesLine`, `...KeptAGitFolder...`): not a set-up fault but a PRODUCT FAULT. A backup whose section listing is the same as the live one named the listing blob twice, `UndoFormat` (`sides.SetEquals(listedBlobs) && listedBlobs.Count == sides.Count`) reads that as not readable, and `BeginOnly` refused (DIAG run `s5c-f1`: `NotReadable`). Fixed on both routes (`TheSidesBlobs`: each named once). The tests are unchanged.
- MEDIUM 2: `SectionRestoreStepKills.AKillAtEveryMomentIsAllOrNone` (new file), run by `AKillAtEveryMomentIsAllOrNone` in both `UndoRestoreSectionStepTests` and `AssistRestoreSectionStepTests`. Hook points added (nothing when unused): `SwapPoint.StepBegun` after the begin, `SwapPoint.ASharedPageWritten` after each planned page (`WritePlannedKeys(…, afterEachPage)`). The restore runs once; at every moment but `Staged` the working folder and the list are copied (zips hard linked, so each keeps its file number); then each copy is put in place, owners made gone, `UndoRecovery.Run`, and judged as the review sets out (more than 8 moments, page moments equal the planned pages, every move's record names the step, all or none, Undo of the one step gives the course as it was, no held zip in the none case).
- `ASharedPageEditedSinceGreysUndo` (menu). Not done: `testRestoreSectionWithTheListHeldSaysTheSentenceThatNamesNoCourse` (budget); owed.
- Must-fail row 14 re-aimed at `AssistRestoreSectionStepTests.AListThatCannotTakeTheStepWritesCouldNotRecord` (a refusal where no prune runs). New rows 18-21: the refusal turned to a go-ahead; the menu's and the window's record not naming the step (kill tests); the shared pages left out of the step. 21 rows. Not run.
- LOW 3 done: a `CannotTellNow` from `Listings` keeps its own refusal (its zips let go), not "the step's zips could not be written". LOW 1 (the settle's old walks) left as listed.
- The coordinator's addition: `QuestionDialogScanTests` (AssistWindow's entry removed: no `AskWithNoDefault` there now) and `DialogTitleScanTests` (AssistWindow 2 -> 1: the download offer stays).
- Runs (VM B): `s5c-f1` at bec0c7b18 (4 classes, DIAG): 47 of 49, 2 failed, the refusal `NotReadable` (the listing blob named twice, above). `s5c-f2` at 765186f14 (the 22 classes of `s5d-4` plus QuestionDialogScanTests and DialogTitleScanTests): 315 of 318, 2 failed: the window's kill test (zips held after a kill at StepBegun, because the test ran recovery without the prune the door runs in the same hold; harness fixed, not the product) and the shared-page test (it appended a line, which the step's line ops do not see; it now edits the restored line). `s5c-f3` at 125d3f3ba (the same 24): 317 of 318, 0 failed, 1 skipped.

## Fix round 2 (review MEDIUM 3 and LOW 4)

Started 05:47; hard stop 06:37.

- Contract (`file-formats.json` -> `undoJournal.opKinds.replaceContents`): "blobs holds the two listings and nothing else"; no vector holds a listing named twice. The Mac writes `[before.listingSha, after.listingSha]` and its reader accepts `[a, a]`.
- Reader (`UndoFormat.cs`): the `listedBlobs.Count == sides.Count` condition is gone; every listed blob must be one of the two listings, as the Mac reads it. Nothing else used the count.
- Writer (`UndoRestoreSectionStep.cs`): `TheSidesBlobs` taken out; both routes write `[before, after]` again, the Mac's bytes.
- Tests: `UndoFormatTests.AReplaceContentsWhoseTwoSidesListTheSameReadsAsReadable` (course and section), `UndoRestoreFromBackupStepTests.ARestoreOfAnUnchangedCourseMakesItsStep` (wrong since S4b), `UndoRestoreSectionStepTests.ARestoreOfAnUnchangedSectionMakesItsStep`. Must-fail rows 22 and 23.
- LOW 4: `SectionRestoreStepKills` tells one step or none by counting the steps on the list; with one, its Undo must be offered.
- Runs: s5c-g1 (build error, a name clash in the kill test), s5c-g2 (226 of 228, the format test's section outside paths not the contract's shape), s5c-g3 at f26a5ee51: 227 of 228, 0 failed, 1 skipped (13 classes).
