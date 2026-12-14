# #899 u7-6a: a one-section restore writes #909's record and is settled by RestoreSettle (Mac)

Brief: `vm-tools/briefs/2026-12-13-u7-6a-a-section-restore-is-recorded-and-settled.md` (ORDER section 13). Base: `origin/issue/899-u7-5c-arrival-from-backups` 5f85d4914 (a stack: u7-4, u7-5a, u7-5b, u7-5c). Branch `issue/899-u7-6a-section-restore-record`. Started 18:43, hard stop 20:53.

## Premise check (at 5f85d4914)

- `CourseRestorer.restoreSectionFromTheMenu` (975), `restoreSectionSayingWhatWasKept` (the assistant window's, 658), both through `swapSectionInPlace` (1111) and `swapTheSectionsFiles` (1208); `keepTheSetAsideFiles` (808); `UndoRestoreSetAside.swapHoldingTheList` around the swap. As the brief says, line numbers moved.
- `RestoreSwap.Record.kind` exists ("course"); `RestoreSettle.decide` does not read `kind`, so no rule changes: the section's rows are the same facts, the same actions.
- The per-section keys (`restorePerSectionKeys`) and the built site's discard (with the website marker kept, menu route) run after the moves. They are brought under the record as AFTER-COMMIT work: the record goes `done` after the last move and before them, and a settle that finds a section's `done` writes the keys again from the unpacked backup still in staging, and discards the built site again (both idempotent), before staging is removed. So a stop after the commit leaves them owed by the record, never half written for good.
- u7-5c made `RestoreSwap`, `RestoreSettle`, `WholeCourseRestore` `notAStep`, and `CourseRestorer.swift` keeps `waitsFor` for the one-section restores. This piece does not make Restore Section a step (u7-6b), so `CourseRestorer.swift` keeps `waitsFor`.

## Old path, kept or dropped

Today's one-section restores (the menu's `restoreSectionFromTheMenu`, the assistant window's `restoreSectionSayingWhatWasKept`), in order:

1. The course folder must be there (`courseMissing`): kept.
2. A course kept for reference refused (`ReferenceCourseIsFrozen`); the window's unlock/lock around it: kept.
3. Menu: the section must be the course's (`sectionNotInCourse`): kept.
4. A staging folder beside the courses, removed at the end unless something is kept in it: kept.
5. The unpack before anything moves: kept. The window's unpack now goes into `staging/backup/` as the menu's does (was `staging/` itself), and its aside into `staging/as-it-was/` (was a second staging folder), so the one record and the one settle read one layout.
6. A backup of a different course refused (#912 n1a): kept.
7. The section missing from the backup refused: kept.
8. Menu: backup settings unreadable, naming and folders changed: kept.
9. Menu: `websiteRecordDiffers` read before the swap: kept.
10. `hooks.reached(.staged)`: kept.
11. The live section folder and the aside folders made: kept.
12. `UndoRestoreSetAside.swapHoldingTheList` around the swap, the list-busy refusal (`sectionLeftAsItWas`, `listBusyReason`): kept.
13. The moves (section's children out, the outside files out, `.setAside`, the backup's children in, the backup's outside files in): kept, in the same order; now PLANNED first and written into the record (`swapping`, kind `section`, the section, every move) before the first.
14. A move that fails: every move made is made backwards, last first; `sectionLeftAsItWas` when every file went back (staging and its record removed): kept.
15. A move back that fails too: `WayBackDidNotFinish`, the set-aside copy kept in `courses/_backups/<CODE>/Section N before a restore <stamp>`, trail line `section restore stopped part way`, the stopped-part-way sentence (with `stoppedPartWayArchived` for the menu): kept; the record now goes `stopped` first, as a whole restore's does.
16. The per-section keys inside the list's lock, then `.perSectionKeysPutBack`: kept; the record goes `done` just before them.
17. The folders backups leave out kept under #909's name ("not in the archive"): kept.
18. `keepingWhatWasReplaced` (Undo's seam): kept.
19. Staging kept when a left-out folder could not move: kept (its record is now `done`, so the next reading finishes it instead of judging an unrecorded folder after a day).
20. The built site discarded (menu: website marker kept; window: plain): kept.
21. The outcome and its sentences: kept, unchanged.

Tally: kept 21, dropped 0. Added: the record (`swapping` before the first move, `done` after the last, `stopped` before a kept set-aside copy), and the settle of a section record.

## What was built

- `CourseRestorer.swapTheSectionsFiles`: every move planned first (the section's children out, in name order; the outside files out; the backup's children in; the backup's outside files in), the record written and flushed (`RestoreSwap.writeRecord`, `F_FULLFSYNC`) before the first move with `kind` "section", `section`, `route`, `from: backups`, every move relative to `courses/`; `done` after the last move (a failed `done` write is a failed move: everything goes back); `stopped` before a way back that could not finish throws. `SwapPoint.committed` between `done` and the keys.
- `SectionRecord` (staging, backup name, route) passed by both routes. The assistant window's route now unpacks into `staging/backup/` and sets aside into `staging/as-it-was/` (one staging folder, kept when something is kept, as the menu's).
- `CourseRestorer.finishASectionAfterItsCommit`: the keys (`restorePerSectionKeys`, the route's rule) and the built site's discard (menu: website marker kept), made `nonisolated` with the pure helpers they call (`namesASectionFolder`, `relativePath`, `hidingAPageMadeSinceTheBackup`, `settingPerSectionKeys`, `perSectionLineIndices`, `OneSectionRestore.isPublishable`/`foldersNeverPublished`, `SectionAdder.valueIsEmpty`/`perSectionKeyNumber`), so Undo's recovery (not on the main actor) can run it.
- `RestoreSwap`: `Record.section`, `Record.route`, `sectionKind`, the two routes, `stoppedRestoreName(for:)` ("Section N before a restore" for a section), `keepTheSetAside(keptName:)`.
- `RestoreSettle`: `Context.afterASectionCommit`; `.finish` of a section record runs `finishASection` (after-commit work from `backup/`, left-out folders kept as the restore keeps them, staging removed; staging and its `done` record left when a kept folder cannot move); `putBack` unchanged (the way back is kind-blind: no settings in a section's moves); a stop's kept folder named for the section; `Settled.section` set from the record. The decision rule is unchanged.
- `WholeCourseRestore`: the settle context passes `afterASectionCommit`; a section's `stoppedPartWay` says `OneSectionRestoreWording.stoppedPartWay(section:keptAt:)` (or `stoppedPartWayNothingToOpen(section:)`) and writes `section restore stopped part way` with the section. `didNotFinish` stays the whole restore's sentence letter for letter (true for a section: the course was left as it was, the backup is still in Backups).
- `UndoReplaceContents.settleContext(coursesDirectoryURL:)` passes the same finish, so a section record met by Undo's recovery (`onlyCourse`) is finished the same way. One settle path.
- Contract: `file-formats.json` -> `restoreRecord.fields.kind`, new `section`, `route`, `absentKeys`; `course-management.json` -> `backups.restoreOneSection.note`, `restoreWholeCourse.recoveryCases` four rows with `"kind": "section"` (the rule's facts carry no kind, so the rows pin that a section's record is decided exactly as a whole one's), and the first case's name.

## Differences from the brief (the code as it is wins)

- u7-5c made `RestoreSwap`, `RestoreSettle`, `WholeCourseRestore` `notAStep`; this piece adds writes there only through the record and the settle, which those entries already describe. `CourseRestorer.swift` keeps `waitsFor` (Restore Section is not a step until u7-6b).
- The brief's (5) "another computer's record left as a whole one's is": nothing to build, the rule is kind-blind; tested.
- "The record must say where a stop leaves" the keys and marker: they are AFTER the commit, owed by `done` and redone by the settle, not inside the swap's commit.

## Runs

- Tests first 24b4c49b1 (seams only): `SectionRestoreSettleTests` 5 of 5 RED, 66 failures (no record, kills left unsettled, no section name, no section sentence). Log in the scratchpad, not committed.
- After the code: `SectionRestoreSettleTests` 5 of 5, `OneSectionRestoreTests` 28 of 28.
- Wide run after the last code change, one `xlock.sh` hold (18:54 to 18:59): 71 classes, every restore, backup, archive, courses-list, shared-media, shelf and contract-reading class, the section-restore and section-adder classes, every Undo class that reads a restore (`UndoReplaceContents`, `UndoRestoreFrom*`, `UndoArrivalFromBackups`, `UndoRestoreSetAside*`, `UndoHeldByZip`, `UndoStoreHold`, `UndoRemoveCourse`, `UndoDelete*`, `UndoActionSteps*`, `UndoContractReplay`, `JournaledStep`) and the writer scan `UndoWriterScanTests`: 891 of 891. The scan needed no entry or count change. No Windows run (no Windows code). Fix round: held under `Reason899U5` (its u7-6a clause) by the ledger source `RestoreWholeCourseRecoveryCases`, the four `kind: section` rows by name, checked by `RestoreWholeCourseContractTests.EveryRecoveryCase` (a held row must still stop at the missing `section`/`route` keys of `RestoreRecord`). Windows ledger not run (director runs it in a VM).

## Must-fail lines

`windows-app/notes/899-u7-6a-mustfail.json`: 8 rows (record after the first move 1; no record at all 1; settle ignores kind section 1; done settled without the after-commit work 1; kept under the course's name 1; way back removes the copy 1; outside files not in the record 2). Every `find` checked once at the head; none run by the writer.

## Traces owed

None.

## Self-check

1. One invariant (a section restore writes #909's record and is settled by `RestoreSettle`); outside it only what it needs: the `nonisolated` helpers (Undo's recovery runs the finish off the main actor), the window's staging layout. Yes.
2. Tests-first commit 24b4c49b1 compiles and was seen red, 5 of 5. Yes.
3. Classes through `xlock.sh` only; no gate, no whole suite, no UI class. Yes.
4. Must-fail rows: 8, written, not run. Yes.
5. House style: no `DispatchQueue`, `map`, `filter`, `reduce` or `$0` in added lines (grep 0); MARK in the new type. Yes.
6. Nothing a teacher sees changes except a killed section restore settled whole (and the section's own stopped sentence from a settle); no new sentence; no interim state. Yes.
7. Contract changed (both gates owed); `scripts/make_undo_traces.py` not touched. Yes.
8. Parked 0, set aside 4. Yes.

## What Windows must do

Held under `Reason899U5` until done, by `NamedGapLedger.RestoreWholeCourseRecoveryCases` (fix round; the contract rows are new: `restoreRecord.fields.section`/`route`, the four `recoveryCases` rows marked `"kind": "section"`, which the rule passes unchanged).
- Both one-section restores (Restore from Backup…'s Restore Section N, the assistant window's): one staging folder `courses/.internal/restoring/<id>/` holding `backup/` (the unpack) and `as-it-was/` (`section<N>/` and `outside/<path inside the course>`).
- Plan every move first: the live section folder's children out (name order), the outside files the restore treats (not `leftAsItIs`) out, the backup's section children in (name order), the backup's `fromTheBackup` outside files in. Write `restore.json` (kind `section`, `section`, `route` `menu`/`assistant`, `from: backups`, every move, computer, owner, writtenAt) by temporary file, flush, rename, flush the folder, BEFORE the first move.
- After the last move write `done`, then the per-section keys and the built site's discard (menu: marker kept), then the left-out folders, then remove staging. A failed `done` write is a failed move. A way back that cannot finish writes `stopped`, then keeps `as-it-was` as `courses/_backups/<CODE>/Section N before a restore <stamp>`.
- `RestoreSettle`: decide as now (kind-blind). For a section record: `putBack` is the ordinary way back; a blocked way back or a `stopped` record keeps `as-it-was` under the section's name; `done` runs the route's keys and discard from `backup/<CODE>/`, keeps the left-out folders inside the section under "<CODE> not in the archive", removes staging (leaves it and its record when a kept folder cannot move). The outcome names its section: `stoppedPartWay` says the section's sentence (`backups.restoreOneSection.wording.stoppedPartWay` / `stoppedPartWayNothingToOpen`) and writes `section restore stopped part way`; `didNotFinish` stays the whole restore's sentence.
- Undo's recovery settles a section record with the same finish.

## Parked

- none

## Set aside

- A kill after `done` and before the swap's Undo set-aside (`UndoRestoreSetAside`, run when the swap returns inside the list's lock): the settle finishes the section but does not set aside steps in flight that named its files (a whole restore's settle does, for the whole course; for a section it would set aside too much). Reached only by a kill in that instant with an Undo step in flight in that section; the step is then judged by its own listing check, which greys it.
- A settle that finishes a section and keeps left-out folders (`.git`, `node_modules` inside the section) says nothing to the teacher; the trail line is written. No ruled sentence fits ("the copy that moved to Archived" is the whole restore's). Reached only by a kill after `done` on a section holding such folders.
- A section restore does not hold the course (`holdTheCourse`) nor ask whether another restore of it is unsettled; a whole restore started meanwhile now sees the section's record and refuses (`anotherRestoreUnderWay`), which it did not before. Reached by two restores of one course at the same moment.
- Another computer's section record (brief): left 14 days, then kept as one folder, as a whole one's.
- (Review LOW 1, not built, as directed.) A `done` record kept for a left-out folder that could not move to `_backups` is finished at the next launch, maybe hours later: the settle writes the section's keys again from the backup and hides shared pages not in the backup, so anything the teacher changed in between (a `publishForSectionN` set, a shared page made since) is reverted silently. Reached only after a failed move of a left-out folder (`.git`, `node_modules` inside the section).

## Fix round (review of u7-6a)

- MEDIUM: the hold Windows owes is now in `NamedGapLedger.cs` (source `RestoreWholeCourseRecoveryCases`, four `Owed` rows under `Reason899U5`, whose text gains a u7-6a clause) and a Windows test stops at it (`EveryRecoveryCase` for a `kind: section` row; `EveryHeldRecoveryCaseIsStillInTheContract`). Windows ledger not run.
- LOW 2: `restoreRecord.flush` now says a section record is first written at `swapping` (its unpack is not recorded).
- LOW 1: set aside (above), not built.
