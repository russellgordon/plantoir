# #899 u7-6b: Restore Section N from a backup is one step (Mac): NOT BUILT, stopped at the budget

Brief: `vm-tools/briefs/2026-12-13-u7-6b-restore-section-is-one-step.md` (ORDER section 13). Base: `origin/issue/899-u7-6a-section-restore-record` a17bd23c6 (a stack: u7-4, u7-5a, u7-5b, u7-5c, u7-6a). Branch `issue/899-u7-6b-restore-section`. Started 19:05, hard stop 21:15 (prompt: 130 minutes; the brief's 115 is shorter and was not the binding one).

## What this branch holds

1. a145f02e2, the fix round for u7-6a (its review, `briefs/2026-12-13-pm-review-u7-6a.md`): MEDIUM, the ledger hold for the `kind: section` recovery rows (`NamedGapLedger.RestoreWholeCourseRecoveryCases`, four `Owed` rows under `Reason899U5` with a u7-6a clause; `RestoreWholeCourseContractTests.EveryRecoveryCase` stops a held section row at the missing `section`/`route` keys of `RestoreRecord`, and `EveryHeldRecoveryCaseIsStillInTheContract`); LOW 2, `restoreRecord.flush` true for a section (first written at `swapping`); LOW 1 set aside in u7-6a's notes, not built. Checked by reading only: the hold compiles by the file's pattern (`Holding`, `HeldCaseStillStopsAtItsGap`, `StillNamed`; `ImplicitUsings` on, so `Select` is there), and the gap words match the assertion text. Windows ledger not run (the director runs it in a VM). No Mac code changed in the fix; no Mac class reads the `flush` sentence (grep).
2. This notes file. No tests-first commit, no code for the invariant.

## Why it stopped

The brief's budget is 75k, stop 90k. Reading the run file, the order, the brief, the review, the stack's notes and the fix round used most of it before the first test. The invariant is larger than one budget at this base (below: a new op field, a new door path through the section swap, a record route, the step's editLines and kept files, recovery, seven tests). Recommendation to the director: re-cut into two pieces, both contract changes:
- **6b-1, the door:** `replaceContents` at `courses/<CODE>/section<N>` with the outside files named; the door calls a section swap from a zip (a new entry beside `swapSectionInPlace`, staging `backup/` from the zip's `inZip`), with a record route that runs NO after-commit keys and NO site discard (`route: undo`, say), so the step's `editLine`s alone move the shared lines; `RestoreSettle.finishASection` skips the keys for that route; shape check, listing of a section with its outside files, `UndoCheck`'s availability.
- **6b-2, the restore makes the step:** in `restoreSectionFromTheMenu`, after the archive and the refusals, before the record goes `swapping`: the section `replaceContents` (before the safety archive with `leftOut`; after the backup), the shared-page `editLine`s (keys and hidden pages, from `settingPerSectionKeys`/`hidingAPageMadeSinceTheBackup` computed before the swap), the kept set-aside files as made; `journalStepAtTheSwap`; `UndoRestoreSetAside` keeps its own step; the close; `CourseRestorer.swift` leaves `waitsFor`.

## Premise check (at a17bd23c6; differences from the brief, the code wins)

- `WorkspaceModel.restoreOneSection` (3359) -> `CourseArchiver.archiveCourse` -> `CourseRestorer.restoreSectionFromTheMenu` (975) -> `swapSectionInPlace` (1111) -> `swapTheSectionsFiles` (1208), `keepTheSetAsideFiles` (808), and u7-6a's `finishASectionAfterItsCommit` (the keys and the site discard, after `done`). Line numbers moved from the brief's.
- `replaceContentsShapeIsKnown` (`UndoReplaceContents.swift` 513) accepts only `courses/<CODE>` (exactly two parts): the widening is a shape change and a contract change, as the brief says.
- The door (`UndoCheck.swift` about 2516) performs every `replaceContents` BEFORE `UndoSwap.swap` moves the other targets (the `editLine`s), inside the same apply. So the order inside the list's lock can be kept: section first, then the shared lines; a failure of the lines puts the section back by `UndoReplaceContents.putBack`. Not a STOP. But the section swap as it is writes the per-section keys after `done` (u7-6a); called by the door it would rewrite the shared lines before the `editLine`s are judged, and they would be found changed since. Hence the route that skips the after-commit work (6b-1). A settle of a door's `done` record must skip them too, or it rewrites the lines a second time.
- `wholeOpsStandAlone` treats a `replaceContents` as naming its folder and everything inside it; `editLine`s on shared pages outside `section<N>` do not share a place with it, so the step is readable as one.
- The menu route only (`restoreSectionFromTheMenu`); the assistant window's `restoreSectionSayingWhatWasKept` is not named by the brief and stays as it is.

## Old path, kept or dropped (Restore Section N from the menu, today)

`WorkspaceModel.restoreOneSection`: 1. no courses folder, nothing; 2. `isBeingCopied`; 3. `structuralRefusal` (busy previewing or deploying); 4. `sectionIsBeingChanged` (`OneSectionRestoreWording.busy`); 5. `oneSectionRestoreRefusal` before the archive, an unreadable backup told by `backupCouldNotBeOpenedMessage`; 6. the safety archive (`archiveCourse`); 7. the structural refusal and the section-busy refusal asked again after the zip, with `reloadCourses`; 8. `restoreSectionFromTheMenu`; 9. trail `sectionRestored` with the backup and archive names, pages made since hidden, pages not saved; 10. `noteSectionRestoreKeptFiles`; 11. `pageSettingsLeftAsTheyWere` when pages were not put back; 12. the done title and sentence; 13. a throw told as above, `reloadCourses`; 14. the selection moved to the section. Then inside `restoreSectionFromTheMenu`, u7-6a's notes list 21 items (course missing, reference course frozen, section not in course, staging, unpack, different course refused (Round 8), section missing from the backup, settings unreadable, website record read, `hooks.reached(.staged)`, aside folders, `swapHoldingTheList`, the planned and recorded moves, the way back, `WayBackDidNotFinish` with the kept copy, the keys in the list's lock after `done`, the not-in-the-archive folders, `keepingWhatWasReplaced`, staging kept, the site discard, the outcome). Every item is to be KEPT by 6b-2: tally kept 35, dropped 0. Nothing built yet.

## Tests owed (not written)

`UndoRestoreSectionStepTests` (1) to (7) as the brief lists. Must-fail rows (`899-u7-6b-mustfail.json`): not written.

## What Windows must do

For this branch: only the fix round's hold (above): copy u7-6a's section record (`Reason899U5`'s u7-6a clause), then drop the four `RestoreWholeCourseRecoveryCases` rows. Nothing for u7-6b yet (not built).

## Traces owed

`restoreOneSection`'s, when 6b-2 lands. `scripts/make_undo_traces.py` not touched.

## Parked

- none

## Set aside

- none new (u7-6a's review LOW 1 is in u7-6a's notes).
