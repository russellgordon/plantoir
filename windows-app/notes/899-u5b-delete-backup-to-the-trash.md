# #899 U5b: Delete Backup moves the backup to the Trash as one Undo step

## Step 0: the real Trash, proved in a fresh guest (PROVED)

Why not a unit test: this Mac's shell holds Full Disk Access (`ls ~/.Trash` exits 0), and a test host started by `xcodebuild` from it may borrow that. The guest's own sshd also has it (`ls ~/.Trash` over SSH exit 0 in the guest), so the app was started with `open`, making it its own responsible process.

Seam: `mac-app/QuartzTeachers/Models/Undo/UndoRealTrashProof.swift` (whole file `#if DEBUG`), called from `PlantoirMain.main` inside `#if DEBUG`. `UndoRealTrashProofSeamTests` pins both as source text (no Release symbol can exist: the file compiles to nothing outside Debug). `UndoWriterScanTests` gains its entry (1 call, notAStep: its report file).

Commands (2026-12-12):

```text wrap
vm-tools/tartvm.sh fresh 26                      -> mac26-work ready at 192.168.64.54: macOS 26.6.2, Gatekeeper: assessments enabled
xcodebuild ... -configuration Debug -derivedDataPath ../.dd build   (through xlock.sh, BUILD SUCCEEDED)
ditto -c -k --keepParent .dd/Build/Products/Debug/Plantoir.app Plantoir-step0.zip
vm-tools/tartvm.sh copy 26 Plantoir-step0.zip /Users/admin/Plantoir-step0.zip
tartvm.sh ssh 26: ditto -x -k Plantoir-step0.zip ~/ ; U=$(uuidgen); echo "proof file $U" > ~/proof-$U.txt
tartvm.sh ssh 26: open -W -n -a /Users/admin/Plantoir.app --args --prove-the-real-trash ~/proof-<uuid>.txt /Users/admin/proof-report.txt
tartvm.sh stop 26; tart delete mac26-work
```

Report, word for word (guest macOS 26.6.2):

```text wrap
control listing: REFUSED (NSCocoaErrorDomain 257: The file “Trash” couldn’t be opened because you don’t have permission to view it.)
identity before: file(QuartzTeachers.UndoFileIdentity(size: 48, fileNumber: 103139, modified: 1797136111920681327))
trash: OK at /Users/admin/.Trash/proof-7D08028C-1ECA-4592-8316-599A0954B397.txt
identity in the Trash: file(QuartzTeachers.UndoFileIdentity(size: 48, fileNumber: 103139, modified: 1797136111920681327))
identity read: OK (matches before)
pair state after the trash: after
rename back: OK
identity back at the path: file(QuartzTeachers.UndoFileIdentity(size: 48, fileNumber: 103139, modified: 1797136111920681327))
result: PROVED
```

Reading: the control says the listing WAS refused, so the app ran without Full Disk Access; the trash call, the `lstat` identity read at the returned place, the pair judgement (`after`) and the `renamex_np(RENAME_EXCL)` back all succeeded, and the file came back with the same identity. Without Full Disk Access a process may not LIST `~/.Trash`, but it may `lstat` and rename a named item in it. Proof holds for macOS 26.6.2; macOS 15 and 27 were not run.

## Steps 1 to 8 (second writer, 2026-12-12, from 23:30)

### For PROGRESS

U5b on the Mac: Delete Backup (one, or several from All Backups) asks nothing and moves each backup to the Trash as ONE Undo step; only a drive with no Trash asks, in the Finder's words, and then deletes for good with no step.

- Door: `JournaledWrite.perform(trashingEach:draft:in:mode:trashing:)` (`UndoTrashOp.swift`) takes several paths in one step; the single `perform(trashing:)` is now that call with one path (same answers, `UndoTrashOpTests` and `UndoStoreHoldTests` unchanged and green). Each file is judged as late-2 judges one; a failed call leaves that file out and never stops the rest; a step that cannot be recorded puts back every file it moved; the store hold is written once, before the first call, for the union of every small backup's pictures.
- `UndoTrashLocation.forThisProcess` (`UndoAppSeams.swift`): the system Trash in the app; `UndoFolderTrash` (a `.Trash` folder in the redirected home) under the unit suite and `--state-dir`, so no test, unit or UI, can reach the real Trash.
- `WorkspaceModel.deleteBackups` -> `moveToTheTrash` -> the door; `finishBackupDeletion` (sweep once, trail, problem, selection, reload, `followBackupDeletion`) shared with `deleteBackupForGood`.
- Removed: `backupDeleteRequest`, `backupsDeleteRequest`, `singleBackupDeleteMessage`, `deleteConfirmation`, both confirmation alerts. Added: `backupDeleteForGoodRequest` and its alert in `SidebarView` (title, message, Delete destructive, Cancel with Esc, words from `BackupDeleteWording`, pinned by the contract).
- Titles: "Delete Backup", "Delete 1 Backup", "Delete 3 Backups", "Delete Backups" (menu, sidebar, pane, All Backups button and context menu, `menu-bar.txt` golden). The several-button stays greyed when nothing could go.
- Trail (rule 5): "moved 1 backup of ICS3U to the Trash: ..." ("moved 3 backups of ..."); the no-Trash delete keeps "deleted 1 backup of ICS3U: ...". `activityTrail.mustRecord` "backups deleted" says which.

How the no-Trash error was chosen: Apple documents `trashItem(at:resultingItemURL:)` failing on a volume with no Trash with Cocoa's `NSFeatureUnsupportedError`; a test cannot make such a drive safely, so `WorkspaceModel.isNoTrashOnThatDrive` is pinned on that domain and code alone, and test 7 proves a permission error is not taken for it.

`.inTheTrashWithoutAStep`: late-2's notes give no caller-facing sentence for it, so a backup left in the Trash without a step is treated as deleted (it is gone from the list and from its place); no new words. Parked below.

### HIG read live (2026-12-12, 23:44)

- Menus: "Append an ellipsis to a menu item's label when the action requires more information before it can complete." Delete Backup needs none: the ellipsis goes.
- Alerts: "Avoid displaying alerts for common, undoable actions, even when they're destructive." and "For example, you don't need to alert people about data loss every time they delete an email or file because they do so with the intention of discarding data, and they can undo the action." Both confirmations go. "If there's a destructive action, include a Cancel button to give people a clear, safe way to avoid the action." The no-Trash question has Cancel (Esc).
- Undo and redo: "Place undo and redo commands in the Edit menu and support the standard keyboard shortcuts." and "Briefly and precisely describe the operation to be undone or redone." The step's action key `deleteBackup` is what U7g titles.

### For documentation 12

Windows must: make Delete Backup (one, or several) send each backup to the Recycle Bin as one step of `trash` ops (one per backup) with the store hold for small backups, asking nothing; a backup whose call fails is named in the failure sentence and the rest still go; only on a drive with no Recycle Bin ask once in `course-management.json` -> `deleteBackup.noTrashQuestion`'s words, then delete for good with no step; titles without the ellipsis (`deleteBackup.titles`); the trail line "moved N backup(s) of X to the Trash" (Windows may say Recycle Bin in its own row; ask before changing the shared words). A fact to check, not a design: `FileSystem.DeleteFile(..., RecycleOption.SendToRecycleBin)` gives back no place, so W9 must find the item in the Recycle Bin by its `$I` record to fill the op's `resultingPath`.

Contract keys added: `course-management.json` -> `deleteBackup` (`rule`, `why`, `titles`, `noTrashQuestion`, `severalOnADriveWithNoTrash`); changed: `shared-rules.json` -> `activityTrail.mustRecord` "backups deleted" `carries`, and `laterPieces.U5`. No Windows test reads `course-management.json` top-level keys by enumeration or the `carries` text of that row, so none turns red and no ledger row was needed; W9 owes the behaviour.

### For U7

- After Undo or Redo of a `deleteBackup` step the Backups list must re-read (and other windows follow): U4 leaves the windows' re-read after an Undo to U7's menu (no app code calls `undoNewest` today), so nothing is built here.
- The Undo menu title for `deleteBackup` is U7g's.

### Runs

- Tests-first commit c1206f200: `UndoDeleteBackupStepTests` 8 of 9 red (guard 5 green), e.g. `UndoDeleteBackupStepTests.swift:111 ... XCTAssertTrue failed - the backup is in the Trash, not deleted for good`, `:116 XCTAssertEqual failed: ("0") is not equal to ("1")`, `:127 ("nothingToUndo") is not equal to ("undone(seq: 1 ...")`, `:146 ("0") is not equal to ("1") - one step for the whole delete`, `:205 ("nil") is not equal to ("Optional(...BackupItem...")`; `UndoTrashOpTests` 14 and `UndoStoreHoldTests` 11 green on the refactored door.
- Head: UndoDeleteBackupStepTests, UndoTrashOpTests, UndoStoreHoldTests, UndoWriterScanTests, BackupSpaceTests, DoorCourseHoldTests, SharedMediaSweepDoorTests, NoBackupShowsASizeTests, CourseManagementContractTests, WorkingFolderSelectionTests, SubjectMenusHIGTests, UndoRealTrashProofSeamTests, MenuBarTreeTests, ActivityTrailTests: 127 tests, 125 green and 2 pins fixed (scan count, contract row phrase), then UndoWriterScanTests and NoBackupShowsASizeTests rerun green (14 of 14). `help/tests` 9 of 9 green. `scripts/test_make_undo_traces.py` OK.
- Tests changed because the behaviour changed: `BackupSpaceTests` and `NoBackupShowsASizeTests` (the confirmation-message tests removed; trail line), `DoorCourseHoldTests` (the confirmation's before-sentence removed; the after-alert pins stay), `SharedMediaSweepDoorTests` (q is held by the delete step while it can be undone), `WorkingFolderSelectionTests` (the request that is let go), `menu-bar.txt`.
- UI case: not written (budget). For the director: one case in the backups UI class, under `runs/SCREEN.lock`; the UI target runs with `--state-dir`, so its Trash is the folder trash, never the real one.

### Must-fail lines

`windows-app/notes/899-u5b-mustfail.json`, 6 rows, each `find` exactly once at head (checked by script): confirmation back (1), removeItem instead of the door (2), one step per backup (3), a failed call stops the rest (4), question for a permission error (7), hold left out (8).

### Set aside

- A file whose trash call succeeded but whose op cannot be judged `after`, and cannot be renamed back, while others in the same delete went: it is left in the Trash outside the step; reached only by a Trash that moves a file and then hides it at once; the teacher would not get it back by Undo.
- Several backups on a drive with no Trash: reached only with a working folder outside the home folder (rule 7 refuses those for building); each is named in the failure sentence and nothing is deleted.

### Parked

- The no-Trash question's Delete is destructive, as the brief says; the HIG (Alerts) says "Use the destructive style to identify a button that performs a destructive action people didn't deliberately choose", and the teacher did choose Delete Backup. Keep it red, or plain as the HIG reads?
- `.inTheTrashWithoutAStep` for a backup: treated as deleted, no words; should the teacher be told it is in the Trash but Undo cannot bring it back?

### For the director

- `AssistWording.backupsKeptForASession` now has no product caller (only `AssistContract`'s two keys and `DoorCourseHoldTests`); removing it and its keys `backupKeptForAClaudeSession` / `backupsKeptForAClaudeSession` needs `--write-contracts` and Windows holds: left for a follow-up, not done.
- Left: the UI case; Windows copy (W9).

### Self-check

1. One invariant; files outside the brief: the five tests that pinned removed confirmations or the old trail line, `UndoAppSeams.swift`, `BackupDeleteWording.swift` (new), notes, documentation 09. 2. Tests-first c1206f200 compiles, seen red (above). 3. Own and source-reading classes only, no gate, no UI class. 4. Six rows, every `find` unique, none run. 5. House style: no GCD, map, filter, reduce or `$0` in my lines; MARK sections in new types. 6. Switch untouched; no link code; the teacher-visible changes are the ruled ones. 7. New contract words pinned by `UndoDeleteBackupStepTests` test 6; no Windows test reads them. 8. Set aside filled.

## Fix round (2026-12-13, after the review's four lows)

Merged `origin/issue/899-late-1-no-waits-for-u4` (88c7d23a1) first, merge commit 166a1f39a: `UndoWriterScanTests`' `WorkspaceModel.swift` entry keeps count 25 with one reason true after both (`waitsFor: U5`: `deleteArchive`'s `removeItem` waits for U5c; Delete Backup goes through the door; the `removeItem` in `deleteBackupForGood` is not a step by round 6 Q2); documentation 09's U4d-11 paragraph says the same.

- LOW 1: a backup not moved is named with a reason from `contracts/course-management.json` -> `deleteBackup.notMoved` (`BackupDeleteWording.notMoved...`, `WorkspaceModel.whyNotMoved(refusal:action:)` and `(outcome:action:)`, carried by `WorkspaceModel.NotMovedToTheTrash`): could not be written down for Undo, another change still being saved, could not be read just now, could not be moved in a way Undo can bring back; each ends "Try Delete Backup again" ("... in a moment" for the second). `{action}` lets U5c say "Try Delete Archive again". One no longer at its place keeps Cocoa's no-such-file sentence (true).
- LOW 2: shadow mode: `JournaledWrite.trashWithoutARecord` (`UndoTrashOp.swift`) moves each file still to go with no record when the list cannot take the step (lock busy, list unwritable, folder identity unreadable), with one `couldNotRecordLine` trail line (`wentAhead` or `nothingWasChanged`); outcome `.appliedWithoutARecord`. Live mode unchanged (refuses, as it must).
- LOW 3: `deleteBackup`, `deleteBackupForGood` and `deleteBackups` doc comments now say what the code does (`deleteBackupForGood` checks nothing again); the scan reason as above.
- LOW 4: test 13, three backups in one step with one emptied from the Trash: Undo refused whole, nothing put back (green at the tests-first commit as the review expected: the generic judge already gives it; a pin, with must-fail row 10).
- Parked point (a): the no-Trash Delete is now a plain button; contract `deleteIsDestructive` false, with the HIG line in its `why`.

HIG read live 2026-12-13 00:20 (Alerts): "Use the destructive style to identify a button that performs a destructive action people didn’t deliberately choose." and "For example, when people deliberately choose a destructive action — such as Empty Trash — the resulting alert doesn’t apply the destructive style to the Empty Trash button because the button performs the person’s original intent." Also "Avoid displaying alerts for common, undoable actions, even when they’re destructive." (unchanged: nothing asked). Menus: "Append an ellipsis to a menu item’s label when the action requires more information before it can complete." Undo and redo: "People expect undo and redo to let them reverse their recent actions, so they’re likely to try undoing — often multiple times — until something changes."

Runs: tests-first 8a82177d0 compiles and is red in `UndoDeleteBackupStepTests` (4 of 14 tests, 16 failures), e.g. `:304 XCTAssertEqual failed: ("Optional("1 backup could not be deleted: The file couldn’t be saved.")") is not equal to ("Optional("1 backup could not be deleted: Plantoir could not write it down for Undo, ...")")`, `:351 XCTAssertFalse failed` (shadow: the zip stayed), `:355 XCTAssertNil failed: "1 backup could not be deleted: The file couldn’t be saved."`, `:401 XCTAssertFalse failed` (destructive Delete); test 13 green there (the pin). Head: UndoDeleteBackupStepTests, UndoWriterScanTests, UndoTrashOpTests, UndoStoreHoldTests and every class that reads WorkspaceModel.swift or SidebarView.swift as source text, plus CourseManagementContractTests: 267 of 267 green. Must-fail rows now 10, each `find` exactly once (checked by script).

### Parked (fix round)

- The four `notMoved` sentences were DRAFTS; RULED in round 11 (2026-12-13, `2026-12-12-RULINGS-pm.md`), see "Round 11 wording" below.

### Set aside (fix round)

- An open assistant conversation that starts holding a backup while the no-Trash question is open: Delete removes it for good anyway (`deleteBackupForGood` checks nothing again); reached only on a drive with no Trash, with the question open while the assistant restores; the assistant's Restore button would then fail.

### For documentation 12 (fix round)

Contract keys added: `deleteBackup.notMoved` (four sentences with `{action}`, and `why`); changed: `deleteBackup.noTrashQuestion.deleteIsDestructive` true to false. No Windows test reads them; W9 owes the behaviour: the same reasons in the failure sentence, a plain (not accent-styled destructive) Delete, and in shadow a delete that never fails for the list.

### Round 11 wording (2026-12-13, morning 4)

- Russell: "Users don't need to know about Plantoir internals." couldNotRecord, anotherChangeIsUnderWay and couldNotReadIt all say "Another change was still being saved, so the backup was left where it was. Try Delete Backup again in a moment."; notAFileUndoCanBringBack says "The Trash on this drive could not take the backup in a way Undo can bring back, so it was left where it was. To remove it, delete it in the Finder." Several: "the backups were left where they were. Try Delete 3 Backups again in a moment." / "they were left where they were. To remove them, delete them in the Finder." U5c: "the archive", "Delete Archive".
- Contract `course-management.json` -> `deleteBackup.notMoved`: each of the four keys is now an object `{one, several}` with `{thing}` (backup or archive) and `{action}`; one or several follows how many were not moved; `{action}` is the title as chosen ("Delete Backup" for one, "Delete N Backups" for several, "Delete Archive"). No Windows test reads the keys (W9 owes the behaviour).
- Mac: `BackupDeleteWording.notMovedForAMoment(thing:count:action:)` and `notMovedTrashCannotTakeIt(thing:count:)`; `WorkspaceModel.whyNotMoved(refusal:thing:count:action:)` and `(outcome:thing:count:action:)`; `moveToTheTrash(_:action:)`. Count is every item not moved (refused but still there, plus those a failed step put back); a mix of reasons in one delete is set aside (the failure sentence shows the first reason only, as before).
- Tripwire: `UndoRealTrashProof.swift` asked `NSHomeDirectory`; it now asks `RealHome.forFiles` (the proof runs only from its launch flag, outside the suite, so that is the real home there). The seam stays, Debug only, as step 0 says.
- Must-fail rows 11 to 15 in `899-u5b-mustfail.json`.
