# #899 U5c: Delete Archive moves the archive to the Trash as one Undo step

Branch `issue/899-u5c-delete-archive-to-the-trash`, from U5b's fix-round head 9147bc1a1 (which holds U5b step 0's proof of the real Trash). Ruling: round 6 Q2, letter for letter ("Delete Archive" with no "…", nothing asked, to the Trash at once, Undo brings it back; on a drive with no Trash only, the Finder's question with Delete / Cancel).

## For PROGRESS

- `WorkspaceModel.deleteArchive` goes through the door: one `trash` op, action `deleteArchive`, nothing asked. A no-Trash failure sets `archiveDeleteForGoodRequest` (the question in `BackupDeleteWording`'s words, the archive's file name in the title, Delete plain, Cancel with Esc); Delete calls `deleteArchiveForGood` (removeItem, no step). Any other failure: today's alert, title "Could not delete the archive", the call's own words, or U5b's `notMoved` reason with `{action}` = "Delete Archive".
- Removed: the confirmation alert and its three `ArchiveStanding` messages; `archiveDeleteRequest` (replaced by `archiveDeleteForGoodRequest`, which `forgetWhatBelongedToTheOldFolder` clears, `WorkingFolderSelectionTests` keeps its line); `ArchiveStanding` and `archiveStanding` (no other reader: `git grep archiveStanding` found only the view and `ArchivedItemTests`' one test, removed with it).
- Titles: "Delete Archive" in the Course menu, the sidebar context menu and the pane's button; `menu-bar.txt`.
- Trail (rule 5): new event `archive deleted` (`ActivityTrail.Event.archiveDeleted`, `activityTrail.mustRecord`): "moved the archive of ICS3U Section 2 to the Trash: ICS3U-section2_2026-12-01_090000.zip"; after the no-Trash question "deleted the archive of ICS3U Section 2: ...". Today's delete left no line at all.
- Pictures: an archive's name ends in its stamp (`<CODE>_<stamp>.zip`, `<CODE>-section<N>_<stamp>.zip`, `ArchivedItem.from`); `isSmallBackupName` needs `_shared-media.zip`, and a small-ending name does not parse as an archive. No archive is ever written small, so no hold.
- Help: `menu-paths.json` (Course ▸ Delete Archive), `outline.json` ("moves it to the Trash; Edit > Undo brings it back"), `pages/archive.md` "Delete an archive", and `pages/backups.md` "Delete a backup" (it still described U5b's removed question and "gone for good"); `controls.json` loses `sidebarDeleteQuestionDeleteButton` (no page uses it, and its "Delete" literal is gone from SidebarView). `shared-rules.json` row text "Course ▸ Delete Archive"; `laterPieces.U5` says U5c landed.
- Scan: `UndoWriterScanTests`' `WorkspaceModel.swift` entry stays at 25 (deleteArchive's `removeItem` left; `deleteArchiveForGood`'s came), now `notAStep` with the reason (both for-good removals are not steps by round 6 Q2). The brief expected one fewer; the for-good removal is why not.

## HIG read live (2026-12-13, 00:20)

- Menus: "Append an ellipsis to a menu item’s label when the action requires more information before it can complete." Delete Archive needs none.
- Alerts: "Avoid displaying alerts for common, undoable actions, even when they’re destructive." The confirmation goes. "Use the destructive style to identify a button that performs a destructive action people didn’t deliberately choose." and "when people deliberately choose a destructive action — such as Empty Trash — the resulting alert doesn’t apply the destructive style to the Empty Trash button because the button performs the person’s original intent." The no-Trash Delete is plain.
- Undo and redo: "People expect undo and redo to let them reverse their recent actions, so they’re likely to try undoing — often multiple times — until something changes." One step per Delete Archive, so one Undo brings it back.

## For documentation 12

Windows must: Delete Archive sends the archive to the Recycle Bin as one step (one `trash` op, action `deleteArchive`), asking nothing; on a drive with no Recycle Bin ask once in `course-management.json` -> `deleteBackup.noTrashQuestion`'s words with the archive's file name, then delete for good with no step; any other failure is the "Could not delete the archive" alert with `deleteBackup.notMoved`'s reasons (`{action}` = Delete Archive) when not moved; title without the ellipsis; the trail line `archive deleted`.

Contract keys added: `course-management.json` -> `deleteArchive` (`rule`, `why`, `title`, `titleWhy`); `shared-rules.json` -> `activityTrail.mustRecord` "archive deleted" (held on Windows by exact name in `NamedGapLedger.cs`, `Reason899U5c`, "the Windows copy of U5c"). Changed: the archived row's `why` text, `laterPieces.U5`.

## Runs

- Tests first 61a9a0c38 (needed `xcodegen generate` for the new class): `UndoDeleteArchiveStepTests` 8 of 8 red, e.g. `:111 XCTAssertTrue failed - the archive is in the Trash, not deleted for good`, `:116 XCTAssertEqual failed: ("0") is not equal to ("1")`, `:130 ("nothingToUndo") is not equal to ("undone(seq: 1 ...")`, `:145 ("nil") is not equal to ("Optional(...ArchivedItem...")`, `:181 ("[]") is not equal to ("["moved the archive of ICS3U Section 2 to th..."]")`, `:218 XCTAssertFalse failed` (confirmation in the view); `MenuBarTreeTests.testTheMenuBarMatchesTheGolden` and `WorkingFolderSelectionTests.testPendingRequestsAndAlertsGoWithTheOldFolder` red.
- Head: UndoDeleteArchiveStepTests, UndoDeleteBackupStepTests, UndoWriterScanTests, UndoTrashOpTests, WorkingFolderSelectionTests, MenuBarTreeTests, ArchivedItemTests, ActivityTrailWiringTests, SharedRulesContractTests, CourseManagementContractTests, the subject-menu classes, and every class that reads WorkspaceModel.swift, SidebarView.swift, MainWindowView.swift or SubjectMenus.swift as source text: 411 of 411 green. `help/tests` 9 of 9 green. `scripts/test_make_undo_traces.py` OK.

## Must-fail lines

`windows-app/notes/899-u5c-mustfail.json`, 6 rows, each `find` exactly once at head (checked by script): confirmation back (1), `removeItem` instead of the door (2), question for a permission error (3), trail line dropped (4), the no-Trash Delete leaves it somewhere instead of deleting (5), ellipsis back (6). U5b's row 9 was made unique again (the archive question uses the same plain Delete button).

## For U7

- After Undo or Redo of a `deleteArchive` step the Archived list must re-read (U5b's same line).

## Set aside

- Two windows open on one working folder: Delete Archive in one leaves the row in the other window's Archived list until that window next reloads (as before U5c; Delete Backup has `followBackupDeletion`, Delete Archive has no twin). Reached by opening the same folder in two windows; the other window could still offer Restore for it.

## Parked

- none (the words are the ruled ones and U5b's parked `notMoved` drafts).

## Self-check

1. One invariant; files outside the brief: the help pages that described the removed questions (archive.md, backups.md, controls.json), `ArchivedItemTests` (its `archiveStanding` test went with the function), the ledger hold, notes, documentation 09. 2. Tests-first 61a9a0c38 compiles, seen red (above). 3. Own and source-reading classes only, no gate, no whole suite, no UI class. 4. Six rows, every `find` unique, none run. 5. House style: no GCD, map, filter, reduce or `$0` in my lines; MARK sections unchanged in touched types (no new type). 6. Switch untouched; no interim state; no link code; the teacher-visible changes are the ruled ones. 7. New contract row `archive deleted` held on Windows by exact name. 8. Set aside filled.

### Round 11 wording (2026-12-13, morning 4)

- Merged U5b's head (d5edde413) in. The alert "Could not delete the archive" now carries Russell's ruled not-moved sentences with {thing} archive, one form: "Another change was still being saved, so the archive was left where it was. Try Delete Archive again in a moment." (couldNotRecord, anotherChangeIsUnderWay, couldNotReadIt) and "The Trash on this drive could not take the archive in a way Undo can bring back, so it was left where it was. To remove it, delete it in the Finder." (notAFileUndoCanBringBack). Contract: `course-management.json` -> `deleteArchive.rule` names `{thing}`; the words are `deleteBackup.notMoved`'s `one` forms.
- `deleteArchive` calls `WorkspaceModel.whyNotMoved(refusal:thing:count:action:)` and `(outcome:thing:count:action:)` with "archive", 1, "Delete Archive". Test (7) pins the outcome path; a source check in it pins the refusal path's "archive".
- Must-fail rows 7 and 8 in `899-u5c-mustfail.json`.
