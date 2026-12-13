# #899 u7-5: Restore from Backup (the whole course) is one step (Mac): STOPPED at the premise check

Brief: `vm-tools/briefs/2026-12-13-u7-5-restore-from-backup-as-a-step.md`. Base: u7-4 after the merge of u7-3's final head, e59a8c548 (`issue/899-u7-4-restore-from-archived`). Started 15:38, hard stop 17:58.

## Result

Nothing built. The brief's premise check says: "If the op kinds as u7-2 left them cannot say 'the contents of this folder, not the folder', STOP and report what is missing (no new op kind invented in this piece)." They cannot, so this piece stopped there. No tests-first commit, no code, no must-fail rows (a row needs code to break).

## What is missing (checked at e59a8c548)

1. **A tree op names a folder, and both directions move the folder itself.** `createTree` and `removeTree` (`contracts/file-formats.json` → `undoJournal.opKinds`) are undone and redone by ONE rename of the folder at `path` (`UndoCheck.wholeTarget`, `UndoCheck.swift` about 632: `.takeTree` renames it aside, `.takeInTree` / `.makeTree` rename a staged folder onto a free place). A `removeTree` (heldBy the safety archive) plus a `createTree` (heldBy the backup) at `courses/<CODE>` would therefore replace the course folder, a new inode: exactly what `RestoreSwap` exists to avoid (`RestoreSwap.swift` header, "The course folder itself is never moved: it is Obsidian's vault"; `CourseRestorer.swift` about 374, Obsidian's watcher). Test (2) of the brief (same inode after Undo) could not pass.
2. **Two tree ops cannot share one path in a step.** Splitting the course into its top-level items (what `RestoreSwap` moves) needs, for every item in both the course and the backup (`shared`, `section1`, `.obsidian`, ...), a `removeTree` and a `createTree` at the SAME path. The door judges each op alone against the disk: a `createTree` is redone only "when nothing is at the path" (contract text), so the pair is always greyed; `takingIn` is keyed by path, one folder each. Nothing in the door orders "out, then in" at one place.
3. **`heldBy` is on tree ops only.** The course's top-level FILES (`course_config.json` and any others) could only be `writeFile` ops with blobs, and `RestoreSwap`'s order (`course_config.json` out FIRST, in LAST, the #909 plan review H1) is not something a step's ops can say.
4. **Left-out items at any depth.** A whole restore keeps `.git`, `node_modules`, `build` and the rest where they are (`RestoreSwap.leftOutNamesKeptAtAnyDepth`); u7-3's `leftOut` holds them for a folder taken OUT, but a pair at one place would have to keep them in place across both directions, which neither op says.

What would say it (for the director to rule on; not chosen, not built): either a field on the tree ops meaning "this folder's contents, the folder stays" (the swap moves the top-level items aside and in, `course_config.json` first out and last in, as `RestoreSwap` does), or a new op kind for a contents-in-place replacement held by two zips (before: the safety archive; after: the backup), whose Undo and Redo call `RestoreSwap` itself and whose recovery is `RestoreSettle` (the brief's one authority). Both are a contract change to `undoJournal.opKinds` and need both gates. `RestoreSwap.Record.journalStep` is already reserved for linking the record to the step.

## Premise check (re-checked at e59a8c548)

- `WorkspaceModel.restoreBackup(_:)` is at 3026 (brief: 3013); `WholeCourseRestore.restore` at `WholeCourseRestore.swift` 321, unchanged; the chain to `CourseArchiver.archiveCourse` then `RestoreSwap` is as the brief says.
- `RestoreSwap.Record.journalStep` (`RestoreSwap.swift` 88) is nil everywhere: no caller fills it.

## For PROGRESS

Nothing landed.

## For documentation 12

Nothing for Windows: no behaviour changed.

## Runs

- Step 0 (the stack merge, u7-4): `git merge origin/issue/899-u7-3-remove-as-a-step` conflicted only in `UndoHeldByZip.zipsNamedOnTheList`; both sides kept (u7-4's `zipNow` from-path and u7-3's `leftOut.zip` are each inserted). The merge's scan counts (`CourseArchiver.swift` 8, `UndoHeldByZip.swift` 6) were right as merged. `UndoRemoveCourseStepTests`, `UndoRestoreFromArchivedStepTests`, `UndoHeldByZipTests`, `UndoWriterScanTests`: 42 of 42 passed through `xlock.sh`. Merge commit e59a8c548, pushed. Every `find` in `899-u7-3-mustfail.json` (16) and `899-u7-4-mustfail.json` (8) occurs exactly once at e59a8c548 (checked by script).
- u7-5: no run; nothing to run.

## Must-fail lines

None written: there is no code for a row to break.

## Traces owed

None from this piece (no step made). When it is built, `restoreBackup`'s trace is owed for the same reason as u7-3's and u7-4's (a zip's name and bytes carry the moment it was made; `scripts/make_undo_traces.py` has no `heldBy`).

## Set aside

None.

## Parked

- For the director (not a teacher question): which of the two shapes above says "the contents of this folder" for a whole-course restore. Until ruled, u7-5 cannot be built as one step.

## For U7

Nothing.

## For the director

- u7-5 needs a ruling and a contract change to `undoJournal.opKinds` before a writer can start; budget the writer for `RestoreSwap` and `RestoreSettle` called from the door, which is larger than u7-3 or u7-4.

## Self-check

1. One invariant: not built; only this notes file added. Yes.
2. Tests-first commit: none (stopped at the premise check as the brief directs).
3. Own classes only through `xlock.sh` (step 0's four); no gate, no whole suite, no UI class. Yes.
4. Must-fail rows: none written; none run. Yes.
5. House style: no Swift written by this piece; the merge resolution keeps the file's style. Yes.
6. Switch off, nothing offered, no interim state, no link code, no teacher-visible change. Yes.
7. No contract row new or changed. Yes.
8. Set aside: none.
