# #899 u7-2: a folder held by a zip Plantoir made is one op (Mac)

Brief: `vm-tools/briefs/2026-12-13-u7-2-a-folder-held-by-a-zip.md` (director decision D1, `heldBy`). Base: `origin/issue/899-u5c-delete-archive-to-the-trash` (holds U5b; neither was on `origin/dev` at 06:53), with `origin/dev` aaf3f727b merged in.

## For PROGRESS

A `removeTree` or a `createTree` may carry `heldBy {zip, identity, inZip}`: the folder's files are held by a zip Plantoir made inside the working folder, and the list keeps only the folder's listing. Undo of a removeTree (Redo of a createTree) unzips the zip beside the place, checks the folder against `listingSha`, then takes it in by one rename; Redo of a removeTree (Undo of a createTree) takes it out as any folder. A zip gone, changed (identity), unreadable, or holding another folder: greyed (`.notAvailable`, nothing written, list kept). The prunes never delete a zip a step on the list names; a zip in the held place `courses/_backups/.plantoir-undo-held/` is deleted by the list's prune once its step leaves the list. No action is wired; the switch stays off; nothing a teacher sees changes.

## For documentation 12

- Contract: `file-formats.json -> undoJournal.opKinds.removeTree` (rewritten: `heldBy` defined and readable; it was "unreadable in this version"). New `shared-rules.json -> undo.heldByCasesHow` and `undo.heldByCases` (13 rows). Held on Windows by exact name in `NamedGapLedger.cs` (`UndoHeldByCases`, reason `Reason899U5`).
- Windows must: read `heldBy` on `removeTree` and `createTree` only (on any other kind, or with `zip`/`inZip` not a plain relative path, the op is unreadable); identity is `{size, fileNumber, modified}` as for `trash`, the file number from the NTFS file ID; never open the zip to decide availability (identity only), open it only at Undo/Redo time.
- The swap: unzip into `.<name>.plantoir-undo-<seq>-unzip` beside the place (never in place), list the folder at `inZip` inside it by the place's rule, compare with `listingSha` (differs: greyed, unzip folder removed), then the same exclusive rename `takeInTree` uses; whatever the outcome, remove the unzip folder afterwards.
- Recovery: at every recovery run (live), for every step on the list carrying `heldBy`, remove its unzip folder(s); never touch the place.
- Prunes: the backups prune (`CourseArchiver.pruneBackups`) leaves out any zip a step on the list names in this working folder (folder told by its identifier); the list's prune (`releaseUnneededHolds`) deletes a zip under `courses/_backups/.plantoir-undo-held/` named by a step no longer needed, only if still that very zip.
- Where zips are written: `CourseArchiver.archiveCourse` and `backUpCourse` always write into `courses/_backups/<CODE>/`, inside the working folder, so the brief's set-aside "a zip on another volume" does not arise.

## Runs

- Tests first, 98eefb0a5: `UndoHeldByZipTests` 10 run, all 10 red (58 failures), e.g. `testUndoMakesTheFolderFromTheZip: failed - the remove step was not made: refused(QuartzTeachers.UndoRefusal.notReadable)`, `testAnIdenticalCopyIsGreyed: XCTAssertEqual failed: ("available") is not equal to ("zipChanged")`, `testRecoveryRemovesAKilledUnzip: ... the unzip was left beside the place`.
- At the head: `UndoHeldByZipTests`, `UndoJournalContractTests`, `UndoOpKindsTests`, `BackupTests`, `CourseArchiverTests`, `UndoWriterScanTests` (reads the changed sources; the new file is named there as a door), `FileFormatsContractTests`: 113 of 113 passed. `python3 scripts/test_make_undo_traces.py`: 39 OK, traces not stale.

## Must-fail lines

`windows-app/notes/899-u7-2-mustfail.json`, 6 rows (identity check, prune keep, unzip beside the place, greyed not refused, `heldBy` readable, held-place release). Not run by the writer.

## Set aside

- Another process's recovery removing an unzip folder while this process's Undo is between its unzip and its rename (the unzip runs outside the lock): a teacher would need two Plantoir processes (the app and its MCP server) acting on the same step within a second; the Undo would then answer "file in use" and the list would keep the step.
- A step killed after its rename of the unzipped folder but before "undone" is written: recovery judges the tree by its listing as for any `createTree`/`removeTree`; with no blobs for the files it cannot make the folder again itself, only settle a step whose folder already stands. A teacher reaches it only by Plantoir dying in that instant.

## Parked

None.

## For U7

- The Edit menu reads `UndoHeldByZip.answer(in:direction:)` beside `UndoMadeFolderCheck.answers(in:)` to grey Undo or Redo (identity only, no zip opened).
- u7-4: Restore from Archived moves its archive into `UndoHeldByZip.heldPlace` instead of deleting it, and records that path in `heldBy`.

## For the director

Based on the U5c branch because U5b/U5c were not on `origin/dev` yet; merge U5c first.

## Self-check

1. One invariant; files changed: the op (`UndoFormat.swift`), `UndoHeldByZip.swift` (new), `UndoCheck.swift` (wholeTarget branch, Undo/Redo unpack), `UndoRecovery.swift` (recovery tidy, held-place release), `JournaledWrite.swift` (kill point, listing-only blobs), `CourseArchiver.swift` (keep), contracts, ledger, notes, tests.
2. Tests-first commit compiles and was seen red (see hand-back).
3. Own classes only; no gate, no whole suite, no UI class.
4. Six must-fail rows, every `find` unique (checked by script); none run.
5. House style: no GCD, map, filter, reduce or `$0` in the diff; MARK sections present.
6. Switch off; nothing offered; no link code; no teacher-visible change.
7. Every new contract row is replayed on the Mac (`testEveryHeldByCaseReplays`) and held on Windows by exact name (checked by script).
8. Set aside filled.

## Fix round, 2026-12-13 morning 8 (review am6)

- **B MEDIUM 1, fixed.** Taking a held folder out (Redo of a `removeTree`, Undo of a restore's `createTree`) now checks the zip's identity too, in `UndoHeldByZip.answer(for step:)` (the menu's answer, greyed beforehand) and again in `unpack` before the swap; nothing is unzipped for it. Rows: "redo with the zip gone is greyed, the folder kept" and "a folder made from a zip: undo with the zip gone is greyed, the folder kept"; the createTree redo row's zip is now `goneBeforeTheLast` (its undo would otherwise be greyed). Windows holds both new rows by exact name. Contract text: "and the zip is still that very zip", greyed "in either direction". Must-fail rows 7 and 8. For documentation 12: Windows checks the NTFS file ID in both directions too.
- **B LOW 1, removed.** `answer(for:root:readingTheListing:)`'s listing branch had no caller and was never meant to: the menu reads identity only (the brief: "Reopening the zip is needed only at Undo time"), and `unpack` reads the listing at Undo and Redo. One way to read a zip's listing remains.
- **A LOW 1 (U5b), fixed here** after merging `origin/issue/899-u5c-delete-archive-to-the-trash` (37705a3c8) into this branch, since the round-11 wording was not in it: the not-moved sentence names the command for how many were LEFT (`WorkspaceModel.deleteBackupsCommand(count:)`). `UndoDeleteBackupStepTests` (15), u5b must-fail row 19.
- **A LOW 2, fixed.** `documentation/09-mac-app.md` says Round 11's sentences for Delete Backup and Delete Archive.
