# #899 u7-5a: replaceContents, a course's contents replaced in place (Mac)

Brief: `vm-tools/briefs/2026-12-13-u7-5a-a-courses-contents-replaced-in-place.md` (ORDER section 13). Base e59a8c548 (u7-4 with u7-3's final head). Branch `issue/899-u7-5a-replace-contents-op`. Started 15:48, hard stop 17:48.

## For PROGRESS

New op kind `replaceContents` (Mac): read, written, judged, moved by `RestoreSwap.restore` alone, settled by `RestoreSettle` before recovery judges it, its zips held from the prunes. No door records it yet (u7-5b). Nothing a teacher sees changes; the switch stays off.

## Premise check (at e59a8c548)

- `opKinds.createTree`/`removeTree`: one rename of the folder at `path` (`UndoCheck.wholeTarget`); `wholeOps` forbids a second op inside a tree's folder; `heldBy` on the two tree kinds only; `reserved`: no shape reserved. As the brief says.
- `RestoreSwap.restore` (1071): `Context.checkPayload(payload)` runs after the unpack and before the record goes `swapping`, so the leftOut unzip, the add-ons and the listing check all happen before the first move. It runs outside the list's lock in the door, as the door's own `UndoSwap.swap` does (the door writes `undoing` in the lock, then swaps outside it): no second swap needed.
- `Record.journalStep` (88) was nil everywhere and `Context` had no way to set it: added `Context.journalStep` (default nil), copied into the record at its first write. The only change to `RestoreSwap.swift`.
- `RestoreSettle.settle(coursesDirectoryURL:onlyCourse:context:)` (231) takes one course; `unsettledRecordExists` (284) is the greying check.
- `UndoHeldByZip.zipsNamedOnTheList` (293) and `releaseZipsInTheHeldPlace`: extended for the new op's zips.
- `UndoRecovery.run` (71): had no `RestoreSettle` call; added one in its first live pass, for every step on the list or in flight holding the op, before any step is judged.

## What was built

- `contracts/file-formats.json` -> `undoJournal.opKinds.replaceContents` (new key; the shape, the listing rule, judged, moved, recovery, pruning, wholeOps).
- `contracts/shared-rules.json` -> `undo.replaceContentsCasesHow`, `undo.replaceContentsCases` (15 judge rows).
- `UndoReplaceContents.swift` (new): `UndoContentsSide`, the listing (`listing(ofCourseAt:)`), `leftOutToHold` (u7-3's `CourseArchiver.leftOutOfTheArchive`, minus the names kept in place at the top: never a second copy of the rule), the judgement (`isAvailable`, pure and from the disk), `perform` (Undo/Redo through `RestoreSwap.restore`), `prepare` (leftOut, add-ons, listing check, all in `checkPayload`), `settleTheCourses`, `zipsNamed`, the shape check.
- `UndoFormat.swift`: the kind, `contentsBefore`/`contentsAfter` (written under `before`/`after`), `leftOut`, `addOns` (read on this kind alone; elsewhere they make the op unreadable); a side with any key but its four is unreadable; `wholeOpsStandAlone` treats the op as whole.
- `UndoCheck.swift` (the door): 1c greys the step unless `UndoReplaceContents.isAvailable`; the plan passes the op over; the op is moved before the other targets. `RestoreSwap.Failure.stoppedPartWay` leaves the step in flight (recovery settles it); anything else thrown leaves the course as it was, so the attempt closes `failed` and answers greyed.
- `UndoRecovery.swift`: the settle first; `fileStates` judges the op by the course's listing.
- `WholeCourseRestore.swift`: `keptInPlace`, `leavesWhatBackupsLeaveOut`, `clearLocksAtTheTop`, `leftOutOnPurpose`, `aLockedItemAtTheTopChangesNothing` made `nonisolated` (file-system only), so the Undo files read them off the main actor.

## For documentation 12

Windows owes (W9, the Windows copy of u7-5a), with nothing of the Swift needed:
- Read `undoJournal.opKinds.replaceContents` as a kind of its own: `path` exactly `courses/<CODE>`; `before` and `after` objects of exactly {zip, identity, inZip, listingSha} (any other key, or a missing one, makes the op unreadable); `blobs` exactly the two listing hashes; `leftOut` {zip, identity} in the held place only; `addOns` one name each. `leftOut`/`addOns` on any other kind make the op unreadable. Write it back byte for byte.
- The listing: the course folder's by `undo.listingCases`' course-folder rule, also leaving out every item whose first part is a name the restore keeps in place at the top (`CourseArchiver.excludedFromArchives` minus `.merged_output`) and every item with a part in {`.merged_output`, `.quartz-cache`, `.cache`, `__pycache__`, `.DS_Store`}.
- Judge by `undo.replaceContentsCases` (the rule is in the How text). Undo checks before's zip and leftOut's; Redo checks after's; an unsettled restore record of the course greys both.
- Move by the Windows whole-course restore (`RestoreSwap.cs`) from the side's zip, the other zip (when still that very zip) as the restore's archive, the record's `journalStep` = `<computer id>-<seq>`; leftOut unzipped over the staged contents, add-ons made from the carried copy, the listing checked, all before the first move. No new safety archive.
- Recovery: `RestoreSettle.cs` for the course before the step is judged; the op's state is the course's listing (after / before / neither).
- Pruning: before's, after's and leftOut's zips are never pruned while the step is on the list; leftOut's (held place) is deleted when its step leaves.
- Held now: `NamedGapLedger.cs` -> `UndoReplaceContentsCases` (`shared-rules.json → undo.replaceContentsCases`), every row by name, under `Reason899U5`. No Windows code changed. The Windows suite was not run here (writer: Mac only); the clerk or the director's Windows pre-check confirms the ledger rows match the contract byte for byte.

## Runs

- Tests-first commit 4e9037da6: `UndoReplaceContentsTests` 10 of 10 red (`unreadable("not yet")` from the stub `perform` at the step's making in 8; the contract test "greyed is not equal to undo/redo" for the 5 available rows; the read test: `isReadable` false, `knownKind` nil, sides nil). Log `.dd/red.log` (not committed).
- After the code, through `xlock.sh`: `UndoReplaceContentsTests` 11 of 11 (the eleventh, `testContentsThatListDifferentlyMoveNothing`, was added after the red commit to give the payload-check must-fail row a test); with it, once: `UndoWriterScanTests` 12 of 12 (after folding the leftOut release into `releaseZipsInTheHeldPlace`'s one existing removal, so the scan's count for `UndoHeldByZip.swift` stays 6: no scan entry changed), `UndoHeldByZipTests` 7 of 7, `RestoreRecoveryTests`, `RestoreWholeCourseContractTests`, `UndoRemoveCourseStepTests`, `UndoRestoreFromArchivedStepTests`, `UndoJournalContractTests`, `UndoOpKindsTests` all green; `WholeCourseRestoreDoorTests` 30 of 31: `testAnArchivedCourseWhoseSettingsCannotBeReadKeepsTheArchivesWords` fails (restoreProblem nil, expected "The archive could not be opened: its course settings could not be read"), a Restore from Archived path this piece does not touch; it fails the same way at the base e59a8c548 (run alone in a scratch worktree at that commit, since removed): it came with the stack (u7-4's Restore from Archived), not with this piece. For the director: the u7-4 review should look at it.
- `python3 scripts/test_make_undo_traces.py`: 39 OK. `scripts/make_undo_traces.py` not touched (another writer's tonight).
- `origin/dev` is already an ancestor of the head (the stack's base holds it): no merge needed.
- The Windows suite was not run (no Windows code; the ledger rows were written from the contract by script, byte for byte).

## Must-fail lines

`windows-app/notes/899-u7-5a-mustfail.json`: 8 rows (folder replaced instead of contents swapped; payload not checked before the first move; recovery judges before settling; safety archive identity not checked; leftOut not put back; zip pruned while named; backup identity not checked on Redo; a section path read as a course). Every `find` occurs exactly once at the head (checked by script). Not run by the writer.

## Traces owed

None (no door records the op). `scripts/make_undo_traces.py` not touched.

## Set aside

- A safety archive, a backup and the course on different volumes (u7-2's line; already set aside).
- Undo's own restore leaves the reference-course lock and the after-commit tidies (`WholeCourseRestore.afterTheCommit`: the unit-word rename record, `RenameRecordClaim`, `CourseRestorer.lockAfterARestore`) uncalled: they are main-actor code whose isolation cascades (`CourseConfiguration`, `ReferenceLock`), and the door is not on the main actor. A teacher reaches it by undoing a restore of a course kept for reference: the course would be left unlocked after the Undo (a locked item at the top makes the swap leave it as it was, so nothing is lost). For u7-5b to decide with the door.

## Parked

- For the director (not a teacher question): a Redo of a restore from a SMALL backup (pictures in the shared store) is refused with nothing moved: `perform` passes no `putMediaBack` (the store's put-back needs the main actor and holds a lock across the swap), so `refuseUnlessMediaWasPutBack` refuses, and the step is greyed. u7-5b should say whether Undo's restore puts the pictures back, as the door's does.
- For the director: when Undo's recovery settles a stopped Undo's restore, no "did not finish" sentence or trail line is written (`RestoreSettle.settle` is called directly; `WholeCourseRestore.settleUnfinishedRestoresTelling`, which says and notes, is main-actor). Is silence right for Undo's own restore, or does U7 owe a line?

## For U7

- The Edit menu's greying for this op is the door's `notAvailable` (1c); no separate menu check was added (none exists for `heldBy` either).

## For the director

- `WholeCourseRestoreDoorTests.testAnArchivedCourseWhoseSettingsCannotBeReadKeepsTheArchivesWords` is red at e59a8c548 already (u7-4's base, before this piece): an archived course whose settings cannot be read is restored with no problem said.
- `Models/Undo/` is said to compile on its own for the U1 harness (`UndoAppSeams.swift`'s header); `UndoReplaceContents.swift` uses `RestoreSwap`, `RestoreSettle`, `WholeCourseRestore`, `CourseArchiver`, `BuildOutputLocation`, `SharedMediaStore`, as `UndoHeldByZip.swift` already uses app types. If the harness is still built, it needs these files.

## Self-check

1. One invariant (the op kind, its judgement, its move through `RestoreSwap`, its recovery and its zips' holds); outside the brief's files only: `RestoreSwap.Context.journalStep` (the record could not carry the step otherwise), five `nonisolated` marks in `WholeCourseRestore.swift`, notes, documentation 09, the ledger rows. Yes.
2. Tests-first commit 4e9037da6 compiles and was seen red, 10 of 10 (lines above). Yes.
3. Own classes and the source-text readers (`UndoWriterScanTests`) plus the restore and Undo contract classes, through `xlock.sh`; no gate, no whole suite, no UI class. Yes.
4. Must-fail rows: 8, in the JSON, every `find` once at the head (script); none run by me. Yes.
5. House style: no `DispatchQueue`, `map`, `filter`, `reduce` or `$0` in added lines (grep empty); MARK sections in the new types. Yes.
6. Switch off, nothing offered, no door records the op, no link code, nothing a teacher sees. Yes.
7. `undo.replaceContentsCases` replayed by the Mac (`testEveryReplaceContentsCaseJudgesAsTheContractSays`) and held by exact name under `Reason899U5` on Windows. Yes.
8. Set aside: filled (two lines).
