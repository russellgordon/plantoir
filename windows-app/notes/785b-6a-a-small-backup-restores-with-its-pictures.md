# 785b-6a (#785): a whole-course restore of a small backup puts its pictures back before anything moves

Branch `issue/785b-6a-a-small-backup-restores-with-its-pictures`, base 253787dc5 (5a-2). Tests first 32b8e067e, implementation fdf873f30. `contracts/` touched: both gates, batch B.

## For PROGRESS

- `WholeCourseRestore.restore(fromZipAt:…)` fills `RestoreSwap.Context.putMediaBack`, now `(unpacked, payload, liveCourse)`: reads the unpacked backup's list (none: a whole zip, store untouched), `beginRestore` (store's shared lock), `fill` into the payload when `canBeRestored`; `end()` in one `defer` in `restore`, so the lock is held through the swap and commit whether it returns or throws.
- None found: nothing filled, the marker stays, the existing guard refuses with `mediaNotPutBack`, nothing moved. Some missing: goes ahead; `RestoreSwap.Restored.picturesNotPutBack` carries the paths (`Media/...`); shown to nobody yet (6b); trail keeps the count only.
- Settle's and the two test contexts' empty closures take the new signature.
- Contract: `restoreRule`'s clause now says the restore goes ahead and the teacher is told afterwards by path (#1002, ANSWERS 2); `sweepRuleWhy`'s matching sentence too. Fault case renamed "a small backup none of whose pictures can be found is refused before anything moves", fault key `smallBackupMarker` -> `smallBackupNoPicturesFound` (no Windows code reads either: grep of `windows-app` finds neither the key nor `restoreWholeCourse.faultCases`); one sentence added to `faultFixture`.
- Comments: `SharedMediaStore`'s type comment and `beginRestore`'s; doc 09 "Small backups": new bullet, the "nothing calls it yet" sentence and the sync-race sentence corrected.

## For documentation 12

#912's owed item 5: Windows' whole-course restore puts a small backup's Media back in staging before the swap, under the store's lock to the end; none found refuses with nothing changed (`mediaNotPutBack`, by the marker guard, no second refusal path); some missing goes ahead and the paths (inside Media) reach the caller for the sentence 6b adds; `restoreRule`'s clause changed from "asked before the swap" to "goes ahead, told afterwards". Grep: no Windows test reads the clause's words or the old fault key.

## Recovery after a kill

Checked on the branch: `putMediaBack` runs at `RestoreSwap.swift` 1097, before the record's `swapping` write (about 1141), so every move the record lists already carries the pictures, and a settle (which never unpacks) finishes or puts back a small restore exactly as a whole one. No code, no kill test (ANSWERS).

## Must-fail lines

Full lines in `785b-6a-mustfail.log`; each built, run (`CourseRestorerStagedTests`), restored by `git checkout` (0 changed files after each). 4 of 4 RED.
- M1 (closure returns before fill): `testASmallBackupRestoresWithItsPictures` 572, `testSomePicturesMissingGoAheadAndAreHandedBack` 617, `testTheStoreIsHeldUntilTheRestoreEnds` 637 (each: caught `mediaNotPutBack`).
- M2 (fill even when `canBeRestored` false): `testASmallBackupWithNoPicturesFoundIsRefusedWithNothingChanged` 597 (did not throw), `testASmallBackupIsRefusedUntilItsMediaIsPutBack` 97 and 103 (did not throw; the course changed).
- M3 (`end()` straight after fill): `testTheStoreIsHeldUntilTheRestoreEnds` 647 ("a sweep could have run during the restore").
- M4 (`putMediaBack` after the `swapping` write): 572, 617, 637 fail: the guard, still before the swap, refuses because nothing was filled yet. So the order is pinned by the guard; no further assertion added.

## Runs

- Base, tests-first commit (`.dd/run-red-base-2.log`): `CourseRestorerStagedTests` 27, 3 failures: 572 `testASmallBackupRestoresWithItsPictures`, 617 `testSomePicturesMissingGoAheadAndAreHandedBack`, 637 `testTheStoreIsHeldUntilTheRestoreEnds`, each "caught error: mediaNotPutBack(...)". Guards green on the base: `testASmallBackupWithNoPicturesFoundIsRefusedWithNothingChanged`, `testAWholeZipNeverTouchesTheStore`, the moved `testASmallBackupIsRefusedUntilItsMediaIsPutBack` and the moved fault case (`RestoreWholeCourseContractTests` 8 of 8).
- Final (`.dd/run-final.log`), after merging `origin/dev` (already up to date): CourseRestorerStagedTests, RestoreRecoveryTests, WholeCourseRestoreDoorTests, RestoreWholeCourseContractTests, SharedMediaStoreTests, SharedMediaContractTests, UndoRestoreSetAsideRestoreTests, StartOfYearRestoreOfferTests, UndoWriterScanTests: 136 tests, 0 failures. Classes that build a `RestoreSwap.Context` (`grep -ln putMediaBack`): CourseRestorerStagedTests only.

## Left for the next piece

- 6b: the sentence that names `picturesNotPutBack` to the teacher.

## Parked

None.

## For the director

Self-check: 1 yes (tests-first compiles; 3 red, guards named, lines above); 2 yes (`grep -rn "mediaNotPutBack(" mac-app/QuartzTeachers`: only the guard at `SharedMediaStore.swift` 779 throws it); 3 yes (one `end()`, in the `defer`); 4 yes (no `ActivityTrail` in the added lines; `fill` writes the count only, and the test asserts no picture name on the trail); 5 yes (the grep finds only an unrelated `toolchain.json` line about pixi.js); 6 yes (house-style grep over added lines empty; `SmallBackupFixture` has MARK sections); 7 yes (nothing on screen, no Windows code, no edge case built). The `restoreRule` and fault-case contract edits rode in the tests-first commit because the fixture key had to change there.
