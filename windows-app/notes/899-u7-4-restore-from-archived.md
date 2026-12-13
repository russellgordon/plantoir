# #899 u7-4: Restore from Archived is one step (Mac)

Brief: `vm-tools/briefs/2026-12-13-u7-4-restore-from-archived-as-a-step.md`. Base: `origin/issue/899-u7-3-remove-as-a-step` c45c1543c (a stack on unreviewed u7-3). Started 14:04, hard stop 15:44.

## For PROGRESS

Mac: Restore for an archived course or section unpacks the archive once beside the courses, then ONE step: the folder a `createTree` held by the archive (`heldBy`), the archive MOVED into u7-2's hidden held place instead of deleted, and the shelf's arrival record (course) or the settings' section list (section), all or none. Undo takes the folder out and puts the archive back in Archived, byte for byte and listed; Redo restores it again; the held archive is deleted for good only when the step leaves the list. Switch off; nothing a teacher sees changes.

## For documentation 12

What Windows must do (the Windows copy of u7-4):

- Restore from Archived (course or section): unzip once into a hidden staging folder beside the courses (same volume), check it as today, then one step, action key `restoreFromArchive` (the menu item's key), `madeBy: menu`, `holds: course`, section set for a section. Ops: `createTree` at `courses/<CODE>` (or `courses/<CODE>/section<N>`) with `heldBy {zip: courses/_backups/.plantoir-undo-held/<archive>.zip, identity: {size, fileNumber, modified} read from the archive before the move (a rename keeps it), inZip: <folder name inside the zip>}` and the listing as its only blob, taken in by one rename of the staged folder; a `move` op from `courses/_backups/<CODE>/<archive>.zip` to the held place; for a course, the shelf file `courses/.internal/reference-shelf.json` as `editJSON` (the arrival with no group: `placements/<CODE>` removed, planned inside the shelf's lock); for a section, `course_config.json`'s `section_numbers` and `num_sections` as `editJSON`. Remove the staging folder when the step ends, whatever happened.
- Changed reading of `heldBy` (u7-2): `heldBy.zip` names where the step LEAVES the zip. When the same step has a `move` op whose `to` equals `heldBy.zip`, going FORWARD (Redo) the zip is read at that move's `from` (identity check and unzip both); going back it is read at `heldBy.zip`. The backups prune keeps both paths while the step is on the list. No contract row added for it (see "For the director"); held as a written rule here.
- While Undo is not live (shadow), the held archive is deleted right after the step, as the restore deleted it before.
- A course arriving from Archived no longer goes through the whole-course swap engine (`RestoreSwap` with `Source.archived`); the list's recovery settles a killed step. Records of that source left by older versions are still settled as before.
- No contract key added or changed: no Windows test turns red, no ledger row held.
- Tests to copy: `mac-app/Tests/QuartzTeachersTests/UndoRestoreFromArchivedStepTests.swift` (7).

## Runs

- Tests first, 6205d7624: `UndoRestoreFromArchivedStepTests` 7 of 7 RED (17 failures), e.g.:
  - `:233 testRestoreIsOneStepHeldByItsArchive : XCTAssertEqual failed: ("[]") is not equal to ("["ICS3U_2026-12-13_140907.zip"]") - the archive is held, not deleted`
  - `:262 testUndoTakesTheCourseOutAndPutsTheArchiveBack : ("nothingToUndo") is not equal to ("undone(seq: 1, ...)")`
  - `:276 testRedoRestoresItAgain : ("nothingToUndo") ...`, `:301 testASectionIsOneStepAndUndoesAndRedoes : XCTUnwrap failed` (no createTree)
  - `:327 testKilledMidStepIsAllOrNone : XCTAssertThrowsError failed: did not throw an error`
  - `:356 testTheHeldArchiveGoesOnlyWhenTheStepLeavesTheList : ("[]") ... - kept while the step is on the list`
  - `:375 testAPageEditedSinceGreysUndo : ("[]") ... - the archive stays held`
- After the tests-first commit the test file changed in three ways, no assertion of the invariant weakened: the fixture moves the list to a fresh folder after archiving (deleting the folder in place left the fixture's removal step readable); the action key asserted is `restoreFromArchive` (the menu item's key, not the invented `restoreArchived`); test 7 asks the check the Edit menu greys by (`UndoMadeFolderCheck.answers`: `nothingMadeSince` before the edit, `contentMadeSince` after) instead of choosing Undo, because a chosen Undo that finds content made since is refused and clears the list by design, which releases the held archive (the step left the list).
- Head: `UndoRestoreFromArchivedStepTests`, `UndoWriterScanTests`, `CourseRestorerStagedTests`, `CourseRestorerTests`, `UndoHeldByZipTests`, `UndoRemoveCourseStepTests`, `ReferenceShelfTests`, `UndoTakeInTreeTests`, `UndoMadeFolderCheckTests`: 117 of 118 passed, the one failure the scan's count (24 writing calls, the list said 23); count corrected, `UndoWriterScanTests` 7 of 7 alone.
- `origin/dev` not merged in: this is a stack on u7-3; the director rebases.

## Must-fail lines

`windows-app/notes/899-u7-4-mustfail.json`, 8 rows (archive deleted at restore again; held archive listed in Archived; Undo leaves the folder; prune too early; edited course not greyed; Redo reads the zip where it is not; the shelf's record not in the step; `heldBy` dropped). Every `find` exactly once at the head (checked by script). Not run by the writer.

## Set aside

- A Plantoir killed while the archive is unpacked and before the step is made: the hidden staging folder `courses/.<CODE>.plantoir-restore-<id>` is left beside the courses. How reached: Plantoir quit by force or the Mac losing power in that second; what goes wrong: a hidden folder the size of the course stays until removed by hand (nothing lists it, nothing is lost).
- Undo chosen in the instant between the menu's check and the swap, after a page was edited: the door refuses and clears the list, so the held archive is deleted for good, the course and its edit stay (as a restore left it before u7-4). How reached: an edit landing within the same moment as the click.
- A shadow-mode restore leaves an empty hidden `.plantoir-undo-held` folder in `_backups`. Nothing lists it.

## Parked

None.

## For U7

- Menu titles are u7-13's: the step's action key is `restoreFromArchive` ("Undo Restore from Archive" by the standing rule, unless u7-13 rules the teacher's action is the Archived list's "Restore").
- The Edit menu greys Undo of this step by `UndoMadeFolderCheck.answers` (content made since) and `UndoHeldByZip.answer(in:direction:)` (archive gone or replaced).

## For the director

- `contracts/` NOT touched, for u7-3's two reasons: the archive's name and bytes carry the moment it was made, and `scripts/make_undo_traces.py` has no `heldBy`; so no trace for `restoreFromArchive`. Needs the same later piece as u7-3 (a fixed-clock seam for the archive, `heldBy` in the trace script). Mac gate only.
- `WholeCourseRestore`'s `Source.archived` has no caller left for a new restore; it stays for settling records older versions left.

## Self-check

1. One invariant; files changed: `CourseRestorer.swift`, `JournaledStep.swift` (held take-in), `UndoHeldByZip.swift` (`zipNow`), `ReferenceShelfStore.swift` (`planArrival`), the new test class, the scan entries, documentation 09, these notes, the must-fail JSON. Yes.
2. Tests-first commit 6205d7624 compiles and was seen red (lines above). Yes.
3. Own classes and the readers of changed files only, through `xlock.sh`; no gate, no whole suite, no UI class. Yes.
4. Eight must-fail rows, every `find` unique; none run. Yes.
5. House style grep empty for my lines; MARK sections present. Yes.
6. Switch off (shadow keeps today's deletion), nothing offered, no interim state, no link code, no teacher-visible change. Yes.
7. No contract row new or changed. Yes.
8. Set aside filled. Yes.

- Fix (16:26 to 16:32): `WholeCourseRestoreDoorTests.testAnArchivedCourseWhoseSettingsCannotBeReadKeepsTheArchivesWords` failed because u7-4 dropped `WholeCourseRestore`'s `checkPayload` (unreadable `course_config.json`) and `RestoreSwap`'s different-course check from Restore from Archived; both now run on the one staged copy before the step, so Archived says its own sentence again. Test unchanged. Sweep items: contract prose for `heldBy.zip` and Redo reading at the move's `from` (`file-formats.json` removeTree, `shared-rules.json` heldByCasesHow; the case row still waits for the trace seam, so no Windows ledger row), `ScheduledDeployCleanup.swift`'s three cancel-first comments reworded, and u7-3's left-out zip now deleted after the step while Undo is not live (`leaveNoLeftOutZipWithoutAList`, test 12b, scan count 9).
- 26 classes (restore, archive, courses list, Undo, contract readers) 408 of 408 after the scan count; must-fail rows 9 and 10 added, not run.

## Fix 2 (review u7-4-fix, 16:35 to 17:50 hard stop)

The fault: for an archived whole course u7-4 left `WholeCourseRestore`/`RestoreSwap` and dropped some of what they did. Restored, tests first:

- MEDIUM 1: every throw from the unpack on writes `course restore left as it was` in `WholeCourseRestore.noteLeftAsItWas`'s words (`noteArchivedCourseLeftAsItWas`: a full disk as `ranOutOfSpace`, the unpacker's own words as the detail of `unreadable`, everything else through `noteLeftAsItWas`). Tests 8 (settings unreadable) and 9 (another course) in `UndoRestoreFromArchivedStepTests`, and the line in `WholeCourseRestoreDoorTests.testAnArchivedCourseWhoseSettingsCannotBeReadKeepsTheArchivesWords`.
- LOW 1: `BuildOutputLocation.discardBuiltSites` back in the whole-course branch, just before `make()` (where the swap's `justBeforeTheSwap` ran it, the #909 plan review's M9). Test 10.
- LOW 2: tests 8 and 9 assert the archive still in Archived and listed, no course folder, no staging left, nothing in the held place, no step; test 9 is the different-course check on the Archived path.
- LOW 3: test 12c in `UndoRemoveCourseStepTests`, the section twin of 12b.
- From the comparison: the course hold (`RestoreSwap.holdTheCourse`, refusal `anotherRestoreUnderWay` and its line, asked `whenItBegan`), test 12; the rename records after the commit (`WholeCourseRestore.afterTheCommit`: `UnitWordRenamer.clearRenameRecord`, `RenameRecordClaim`, the reference lock), test 11.

## Old path, kept or dropped

`origin/dev` 4772789b3, an archived whole course: `CourseRestorer.restore` then `WholeCourseRestore.restore(fromZipAt:…, from: .archived)` (no `archiveURL`) then `RestoreSwap.restore`.

1. Unlock the course if kept for reference, lock again at the end (`defer`): kept.
2. A course already there refused, no line: kept.
3. `ReferenceShelfStore.recordArrival`: kept, as `planArrival` inside the step. Written before the restore and left even when the restore failed: dropped on purpose because the brief's invariant is all or none.
4. The archive deleted after the restore: dropped on purpose because the brief's invariant moves it to the held place (still deleted at once while Undo is not live).
5. The shared pictures' hold, `putMediaBack`, `refuseUnlessMediaWasPutBack`: dropped on purpose because every archive is a whole zip (`CourseArchiver.archiveCourse` calls `zipping`; only automatic copies keep pictures once), which the old path passed straight through.
6. `checkPayload` (settings unreadable): kept (first fix).
7. `RestoreSwap.holdTheCourse` and the `anotherRestoreHoldsTheCourse` refusal with its line: restored in this fix (test 12).
8. The restore record in `courses/.internal/restoring` (unpacking, swapping, done) and `RestoreSettle`: dropped on purpose because the brief has the list's recovery settle a killed step (test 5); the staging folder beside the courses is removed at the end.
9. The unpack, the single-folder fallback, a full disk, the unpacker failing, no folder: kept. The unpacker's own words on the trail line: restored in this fix.
10. The different-course check: kept (first fix), now tested on the Archived path (test 9).
11. `flush(archiveURL)` and `beforeTheSwap`: dropped on purpose because the archived door passed neither (nothing ran).
12. The arrival's one move: kept, as the step's one-rename take-in.
13. `justBeforeTheSwap`'s unlock and `clearLocksAtTheTop`: dropped on purpose because for an arrival there is no course folder to unlock (both did nothing there).
14. `justBeforeTheSwap`'s `discardBuiltSites`: restored in this fix (test 10).
15. `holdingTheListAcrossTheSwap` (`UndoRestoreSetAside`): dropped on purpose because the arrival is now itself one step made under the list's lock, and set-aside only acted when the swap replaced files of the course, which an arrival never does.
16. The swap's way back, newcomers kept, `stoppedPartWay` with its line and sentence: dropped on purpose because the step is one rename made all or none by `make()` and recovery.
17. A busy list: kept as a refusal with nothing moved; its line now reads `otherProblem` (the step's refusal) rather than `aMoveFailed`.
18. `afterTheCommit`: `UnitWordRenamer.clearRenameRecord` and `RenameRecordClaim.aWholeCourseRestoreReplacedTheCourse`: restored in this fix (test 11); `lockAfterARestore`: kept.
19. What was replaced kept, what the archive may not hold, `noteWhatWasKept`: dropped on purpose because an arrival replaces nothing.
20. The staging removed after the commit: kept (`defer`).
21. On a throw: the reference lock again (kept) and `noteLeftAsItWas` (restored in this fix, MEDIUM 1).
22. The success line `course restored from a backup` (`WorkspaceModel.restore(_:)`): kept.

Tally (by part): kept 12, restored in this fix 5, dropped on purpose 9.

Runs: tests first 5617fd90d, 6 tests red (13 failures; 12c green, its row proves it). At the fix: 31 classes (restore, archive, courses list, Undo held zip, contract readers, `UndoWriterScanTests`), 474 of 474 passed. `JournaledStep.swift` not changed. Must-fail rows 11 to 16 added, row 9 re-indented; 16 rows, every `find` once; not run.
