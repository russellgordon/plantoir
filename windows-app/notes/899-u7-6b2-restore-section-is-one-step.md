# #899 u7-6b-2: Restore Section N from a backup is one Undo step (Mac)

Brief: `vm-tools/briefs/2026-12-15-u7-6b2-restore-section-is-one-step.md`. Base: `origin/issue/899-u7-22-a-change-refused-for-another-says-so` f589876dd (dev, u7-6b-1, u7-22). Branch `issue/899-u7-6b2-restore-section-is-one-step`. Started 23:02, hard stop 01:12.

## Premise check

The review's premise (`2026-12-15-review-u7-6b1.md`, "Premise for u7-6b-2") holds against the code, point for point. One addition the code needed: the shared pages are planned BEFORE the swap, so the plan leaves out the section's files outside its folder (`.publish_state/section<N>.published-pages/*.md` is walked by the page walk and replaced whole by the swap); planned before the swap, its pages would have been recorded as ops on files the swap moves, and then not written ("not saved").

## What was built

- `Models/Undo/UndoRestoreSectionStep.swift` (new): plans the section's `replaceContents` (before: the safety archive, `inZip` the course folder's name, listing by `sectionListing` of the live course; after: the backup, listing of the staged payload; `outside` = `outsidePaths`; `leftOut` the zip of `leftOutToHold` filtered to `section<N>/`; no add-ons), then each planned page by `JournaledWrite.ops(for:)` (`editLine`s, else one `writeFile` whose two blobs ride in the draft), `JournaledWrite.beginOps` (action `restoreFromBackup`, madeBy `menu`, holds `section`, section N), and the close (`applied`; `failed`/`actionStopped`; `interrupted`/`setAsideByARestore` on a stop part way). Shadow: a list that cannot take it leaves `couldNotRecordLine` and the restore goes ahead, as u7-5b.
- `CourseRestorer.restoreSectionFromTheMenu(…, safetyArchive:)`: after every refusal, the unpack and `.staged`: plan the pages (`planPerSectionKeys`), begin the step (live refusals mapped as Restore from Archived maps them: another change under way and list busy -> `refusedForAnotherChange` (u7-22), the list that cannot take the step -> `couldNotRecordTheStep`), then the swap with `record.journalStep` = the step and `keepingStep:` its seq, and inside the lock `writePlannedKeys` (each page written only where it still reads as planned).
- `restorePerSectionKeys` is now `planPerSectionKeys` + `writePlannedKeys` (one walk for the menu, the assistant window and the settle). The assistant route's bytes are as before: same walk, same text, written whatever (`fromTheMenu: false`), no outside-file exclusion.
- `WorkspaceModel.restoreOneSection` passes the archive it made.
- `SwapPoint.stepBegun`, `.aSharedPageWritten` (observed only, for the kill test).
- LOW 1 of the 6b-1 review: `UndoReplaceContents.listing(of:root:)` answers nil (cannot tell, greyed) when a section's `outside` is not `outsidePaths` for its course and section. One source: `filesOutsideTheSection`.
- LOW 2: `UndoRestoreSectionStepTests.testUndoAndRedoAreByteForByte` writes the links checklist before Undo and before Redo and shows each discards it.

## Old path, kept or changed (the menu's Restore Section N)

1. Course missing, reference course frozen, section not in the course: kept, before anything.
2. Staging folder beside the courses, removed on the way out: kept.
3. Unpack, different-course refusal, section missing from the backup, settings unreadable, naming and folders refusals: kept, all before the step.
4. Website record compared: kept.
5. `.staged` hook: kept, before the step.
6. Per-section keys: CHANGED: computed before the swap on the bytes read, written inside the lock exactly as planned, a page changed between plan and write counted as not saved. Same sentences and counts (`pagesNotPutBack`, `pagesNotSaved`, `pagesMadeSinceHidden`).
7. The swap, its record (route menu), the way back, `WayBackDidNotFinish` and the stopped-part-way sentence: kept; the record now names the step.
8. Set-aside of steps in flight in the section: kept, all but the restore's own.
9. List busy at the swap -> `refusedForAnotherChange` (u7-22): kept; the step is then closed failed.
10. Left-out folders kept beside the backups, their line: kept, outside the step.
11. `keepingWhatWasReplaced`: kept.
12. Built site discarded, website marker kept: kept, outside the step.
13. WorkspaceModel: busy, structural and section-being-changed refusals (before and after the archive), the archive, the trail lines (`sectionRestored`, kept files, page settings left), the alerts: kept.
14. Added: the step's begin and close; two live refusals at the begin with existing sentences (no new sentence).

## Contract

- `file-formats.json` -> `restoreRecord.fields.journalStep` rewritten (sweep MEDIUM, rule 3).
- `opKinds.replaceContents`: a u7-6b-2 clause (the step, the outside-list judgement, recovery settles before judging an arrival: sweep rule 2).
- `opKinds.removeTree` heldBy: a heldBy zip's small-backup pictures put back before the listing check (sweep rule 1). The `heldByCases` row the sweep asked for is NOT added (it needs the Mac reader to make a small zip in that test; left for the trace piece).
- `shared-rules.json` -> `undo.replaceContentsCases`: two `cannotTell` rows; the Mac reader maps `cannotTell`.

## What Windows must do

Held in `NamedGapLedger.cs` under `Reason899U5` (u7-6b-2 clause), the two new `replaceContentsCases` rows by name (kept in step by the existing `StillNamed` reader of that list). At W9: make Restore Section N from the menu one step as the clause says (begin after the refusals and unpack, before the swap's lock; pages planned before, written in the lock where they still read as planned, outside files left out of the plan; record names the step; own step not set aside; close by outcome); grey a section's op whose `outside` is not the restore's list; settle before judging an arrival; put a heldBy zip's pictures back before its listing check; then drop the rows.

## Runs

- Tests first 90fbbe379: did not compile (`safetyArchive:`, `.stepBegun`, `.aSharedPageWritten` missing): RED by inspection, not by a separate build.
- After the code: `UndoRestoreSectionStepTests` 8 of 8 at the first run.
- Area run (24 classes, 342 tests): one failure, the scan (counts); entries fixed (`CourseRestorer.swift` 25 -> 23, narrowed; new `UndoRestoreSectionStep.swift` 1, door). Then 18 classes again (the changed and contract-reading ones, the restore and settle classes): 296 of 296. 30 classes green after the last product change, none run before it left unrerun since (only tests and contracts changed after the area run). Gates owed: both (contracts changed): the Mac gate and the Windows pre-check (`NamedGapLedger.cs` not built here).

## Must-fail rows

`windows-app/notes/899-u7-6b2-mustfail.json`, 10 rows, each `find` once (script), not run by the writer.

## Traces

`scripts/make_undo_traces.py` has no `replaceContents` and no fixed-clock seam for the safety archive (as u7-5b found): not cheap; owed with the trace piece.

## Parked

- Whether the Undo menu should name the section ("Undo Restore Section 2 from Backup") rather than "Undo Restore from Backup": built with the approved words; Russell's.
- The assistant window's Restore Section N… (no safety archive, no step): unchanged, Russell's.

## Set aside

- A shared page edited in the moment between the plan and the write inside the lock: not written, counted as not saved, and the step's op for it greys Undo. Reached only by an edit landing during the swap.
- A shared page whose write fails: counted as not saved as before; the step records it and its Undo greys.
- A page under `.publish_state/section<N>.published-pages/` with CR LF line ends: the assistant route still rewrites it after its swap (CR dropped from the backup's lines), the menu route no longer does. Reached only by a hand-edited CR LF copy in that folder.
