# #899 U4c-1: a staged folder is taken in whole (Mac)

Branch `issue/899-u4c-1-a-staged-folder-is-taken-in-whole`, base `origin/dev` 6b50bb2fd. Tests-first commit f7f078dd6.

## For PROGRESS

Mac: the Undo door can take in a folder already made on disk under a staged name as ONE `createTree`, by one exclusive rename, its files' bytes copied into the content store one file at a time (never held in memory). No caller yet (rows 6 to 11 wire New Course and the reference doors). Switch off; nothing a teacher sees changes.

## For documentation 12

What Windows must build (the Windows copy of U4c-1, held by nothing: no contract key changed):

- **Planning.** `TakeInTree(stagedFolder, place)`: walk the staged folder with the existing listing rule (the same walk as a `createTree` check: `.DS_Store` left out, nothing else), hashing each file as it is read, keeping no bytes. Record the listing and the staged place. If the staged folder cannot be listed, refuse planning (`cannotTellNow`).
- **Recording.** The op is an ordinary `createTree` at the place, listing as planned. Its listing blob is given in memory (it is small); each file's blob is written at the begin, inside the list's lock, from the staged file: copy into a temporary file in the store a megabyte at a time while hashing, compare with the planned hash, then rename onto the blob's name (exclusive; an existing blob that hashes right is kept). A file whose hash differs refuses the step `changedSince` naming the place, BEFORE the begin line, so nothing is written and nothing changes. The vet treats these hashes as given.
- **Forward.** The plan is told which `createTree` paths are taken in; for those it checks each file's blob exists (without reading it) and returns a take-in change instead of building from blobs. The swap: read the place; cannot read: `cannotTellNow`; anything there: `changedSince`; else make the parent, ONE exclusive rename of the staged folder onto the place, then list the placed folder and compare with the planned listing hash; differs: rename it back to the staged name and refuse `changedSince` (`cannotTellNow` if it cannot go back). Reversal (a later target refused): rename the place back onto the staged name, exclusively.
- **Shadow, list cannot be written.** The change is still made, by the same swap change alone, with the usual one trail line (`wentAhead`).
- **Undo and Redo** are `createTree`'s own and unchanged: Undo renames aside and removes; Redo builds from the blobs and renames in. The staged folder is never recreated by Undo.
- **Refused or not recorded,** the staged folder is left where it was, untouched, under the caller's name.

Windows tests to write: the nine in `mac-app/Tests/QuartzTeachersTests/UndoTakeInTreeTests.swift` (one per bullet of that class's header). No contract key added or changed, so no Windows test turns red and no ledger row is held.

## Runs

- Tests first (f7f078dd6), `UndoTakeInTreeTests`: 9 of 9 RED, for example:
  - `UndoTakeInTreeTests.swift:140: testAStagedFolderIsTakenInAsOneCreateTree : XCTAssertEqual failed: ("[:]") is not equal to (...)`
  - `UndoTakeInTreeTests.swift:170: testForwardIsARenameOfTheStagedFolder : ... no such file` (place)
  - `UndoTakeInTreeTests.swift:182: testAPlannedTakeInHoldsNoFilesBytes : XCTAssertEqual failed: ("0") is not equal to ("1")`
  - `UndoTakeInTreeTests.swift:202: testSomethingAtThePlaceRefusesAndLeavesTheStagedFolder : XCTAssertThrowsError failed: did not throw an error`
  - `UndoTakeInTreeTests.swift:230: testTheSwapRechecksThatThePlaceIsFree : ("refused(...couldNotWrite...)") is not equal to ("refused(...changedSince...)")`
  - `UndoTakeInTreeTests.swift:245: testAStagedFileChangedAfterPlanningRefusesTheStep : XCTAssertThrowsError failed: did not throw an error`
  - `UndoTakeInTreeTests.swift:271: testTheSwapRefusesAStagedFolderWhoseListingChanged : couldNotWrite is not changedSince`
  - `UndoTakeInTreeTests.swift:287: testUndoTakesItOutAndRedoMakesItAgainFromTheList : ("nothingToUndo") is not equal to ("undone(seq: 1 ...)")`
  - `UndoTakeInTreeTests.swift:322: testInShadowAListThatCannotBeWrittenStillTakesTheFolderIn : ("[]") is not equal to ("[...wentAhead]")`
- Head: `UndoTakeInTreeTests`, `UndoCourseSettingsStepTests`, `UndoDoorGuardTests`, `UndoJournalContractTests`, `UndoWriterScanTests`: 70 of 70 passed, once (first run: 69 of 70, the scan count, fixed).

## Must-fail lines

`windows-app/notes/899-u4c-1-mustfail.json`, 4 rows, every `find` exactly once at the head (checked by script). Row 2 names `testTheSwapRechecksThatThePlaceIsFree` (4b), not test 4: through the whole door the plan's own check of a `createTree` place refuses first, so the swap's re-check is proven at the swap.

## Set aside

- The staged folder on another volume than its place, so no rename is possible: setup and the reference doors always stage beside the place inside `courses/`; a teacher reaches it only by hand-moving folders mid-run. Never handled: the rename fails, the step is refused `fileIsInUse`, nothing changes.
- The disk filling while blobs are written: the begin is not written, nothing changes; the half-written blobs are the content store's to prune.
- A file changed inside the folder in the instant between the swap's listing check at the place and a failed rename back to the staged name: reached only by another program writing into the brand-new course during that millisecond; the folder would stay at the place, unrecorded as applied, refused `cannotTellNow`.
- A staged folder holding a symbolic link: taken in by the rename with the link inside, but Redo cannot rebuild a listing with a link (`UndoTreeReading.make` refuses). Links get no code (#1055); setup.sh makes none.

## Parked

None.

## For the director

- Measured nothing on Redo memory: Redo of a taken-in course still reads every blob into memory (`UndoCheck.wholeTarget`), as the brief left it.
- `UndoWriterScanTests`: `UndoJournal.swift`'s allowed count moved 19 to 27 (the streaming blob copy), reason extended. No writer flipped from `waitsFor: U4` (this piece puts no action through the door).

## Self-check

1. One invariant; files changed: `JournaledStep.swift`, `JournaledWrite.swift`, `UndoCheck.swift` (forward take-in only), `UndoJournal.swift`, the new test class, the scan count, documentation 09, these notes. Yes.
2. Tests-first commit f7f078dd6 compiles and was seen red (lines above). Yes.
3. Own classes only (`UndoTakeInTreeTests`, `UndoCourseSettingsStepTests`, `UndoDoorGuardTests`, `UndoJournalContractTests`, plus `UndoWriterScanTests`, which reads the changed files as source text); no gate, no whole suite, no UI class. Yes.
4. Must-fail rows in the JSON, every `find` unique; none run by me. Yes.
5. House style grep empty for my lines; MARK sections on the two new structs. Yes.
6. Switch off, nothing offered, no interim state, no link code, no teacher-visible change. Yes.
7. No contract row new or changed. Yes.
8. Set aside filled. Yes.
9. `UndoCheck.swift` diff touches only the forward take-in (new change kind, its swap and reversal, the plan's `takingIn`). Undo and Redo of `createTree` unchanged. Yes.
10. Add folder's tests (`UndoCourseSettingsStepTests`) green, unchanged. Yes.
