# #949 S3 (Windows): Restore from Archive is one step

Brief: `vm-tools/briefs/2026-12-17-win-S3-restore-from-archive-is-a-step.md`. Branch `issue/949-s3-restore-from-archive-is-a-step` from S2 fcd9ef524. Started 15:57; hard stop 17:47, moved to 18:07 for the S2b review; the network drop's time not counted.

## As built

- `CourseRestorer.Restore(item, courses, list, undo, door)`: course and section alike unpack once into `courses/.internal/restoring/<id>/backup/`, a record at `unpacking` (`from: archived`, this process as owner) written first (`WhileStaged` is a test seam after it). A course: the lease, `RefuseIfAnyApplies` twice, `RestoreSwap.HoldTheCourse` (`AnotherRestoreUnderWay` in the restore's words), the different-course and settings checks. Then ONE step `restoreFromArchive`, `menu`, `holds: course` (section set): the archive's `move` into `courses/_backups/.plantoir-undo-held/<archive>` and a `createTree` taken in by one rename, `heldBy {zip: the held place, identity read before the move, inZip: the folder's name in the zip}`, listing its only blob; a section adds the settings' section list (`PlanWrite`, as Remove Section). `DiscardBuilds` just before the make. Staging removed whatever happens. `LockAgainIfKeptForReference` after a course. The old `Extract`, `PutSectionBack` and the archived route through `RestoreSwap` are gone.
- `UndoActionStep.TakeInTree(staged, place, heldBy)`: a held take-in is a `createTree` with `heldBy`.
- `UndoHeldByZip.ZipReadAt`: the changed reading, going forward (the make and Redo) the zip is read at the `from` of a `move` whose `to` is `heldBy.zip`; going back at `heldBy.zip`. The door's make and the Edit menu ask by direction (`AnswerFor(step, root, backward)`), so Redo greys when the archive back in Archived is gone. The backups prune keeps both paths (`ZipsNamedOnTheList`).
- `UndoJournal.ReleaseUnneededHolds`: a held zip that a step still on the list names is never released by an older step. Found by test 6: restore, Undo, restore the same archive again: the first step leaves the list naming the very zip (same identity) the second now holds.
- Refused for another change: `restoreCourse` / `restoreSection` of Round 27 and their trail lines (Win-36's), nothing moved.
- Writer scan: `CourseRestorer.cs` 20 (W9 for S4b and S5, with S3's reason); `RestoreSwap.cs`'s reason says the archived route no longer comes through it.

## Not done

- The whole-course failure lines of the old archived route (`WholeCourseRestoreTrail.NoteTheEngineFailure` and `noteLeftAsItWas`, the Mac's fix 2 MEDIUM 1): a failure in the unpack or checks now throws its own `RestoreException` (archive's sentence) with no trail line. Owed.
- A test that a killed unpack's staging is swept by `RestoreSettle` (no new code: the record is the one it already settles).
- The VM look (window pictures).

## Tests

VM A at 69296960e: 15 classes (the brief's, the census five, RefusedForAnotherChangeTests, ScheduledDeployCancellationTests; CourseRestorerTests does not exist), 458 total, 4 failed (three tests not making the list's folder, one assertion above), fixed in b0bb97b22: UndoRemoveCourseStepTests and UndoRestoreFromArchivedStepTests 36 of 36.


`UndoRestoreFromArchivedStepTests` 12 (11 facts, one theory of 2). Tests first 8590e3454, red by build (`CourseRestorer.Restore` with the list, `WhileStaged`; also a missing `using`, fixed in d34367f1d).

## Must-fail

`windows-app/notes/949-s3-mustfail.json`, 9 rows (the Mac's eight less the shelf's, the staging record, the refusal's words). Not run.

## S2b review round (commits "#949 S2b review:")

- M1: `ArchiveAndRemoveCourse` and `ArchiveAndRemoveSection` say `RefusedForAnotherChange.RemoveCourse` / `RemoveSection` (`RemovalRefusedForAnotherChange`, the sidebar shows its message); the section's settings put back; tests `Remove…RefusedForAnotherChangeSaysRound27sSentence`; row 22. `Reason899U7_22` stays held (deployLaterSet and deployLaterCancelled still owed); its reason updated.
- `RemovalFailedAfterTurningItOff`: kept (director's call), its comment names the gap; no `contracts/` change.
- L2: the S2 notes' set-aside line about a carried copy is corrected below. L3: test 14's `afterBegin` now asserts the step is off the list (the held place is NOT empty after the door's next Undo, which answers nothing to undo before any prune: the left-out zip of a rolled-back removal stays until a later prune; not traced, owed); Remove Section stopped part way (theory). Not done: a test reaching `keepTheHeldZip` through `UndoStepLeftPartWayException` / `UndoStepCouldNotFinishException`. L4: a setting changed after Remove Section is left by Undo. L6: comment. L5 (VM look): the clerk's.
- Rows: row 5 corrected to the renamed code (`held.Zip`); row 16 now points at `RemoveSectionRefusedForAnotherChangeSaysRound27sSentence`, which asserts the deploy is still set when nothing was removed (the old row's test could not tell the two orders apart: a scheduler that refuses refuses in both).
- Correction to S2's set-aside: a carried copy missing or not matching its pins at Undo time: Undo is offered (the menu judges the zip's identity only), then not available at the unpack (`PutBack` false, `CannotTellNow`); nothing changes. Trail: "undo or redo refused".

## Set aside (very unlikely; nothing built)

- A section restoring from Archived while a whole-course Restore from Backup of the same course starts that second: refused as another restore under way. Trail: the restore's refusal line.
- Undo chosen between the menu's check and the swap after an edit: the door refuses and clears the list; the held archive is deleted for good. Trail: "undo or redo refused … changed since".
- A file in the held place already named as the archive (two archives of one name): the move refuses, nothing restored. Trail: the door's refusal line.
