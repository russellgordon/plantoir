# #912 n1a (Mac): a restore from a backup of a different course is refused

Branch `issue/912-n1a-restore-refuses-a-different-course`, base `origin/dev` 731944ff4. Ruling: Russell, round 8 Q11 of 2026-12-12 (`vm-tools/briefs/2026-12-12-RULINGS-pm.md`), with round 2's 2a words.

## For PROGRESS

Restore from Backup... of ICS3U, and Restore Section N of ICS3U, from a backup whose one course folder is a different course (HIST2O) is now refused before anything changes, with the approved 2a alert (`backupCouldNotBeOpenedTitle`, `backupHoldsNoCopy`). Before, the single-folder fallback in the unpack took HIST2O's folder and ICS3U's folder got HIST2O's content. A backup of ICS3U made before a Rename Course still restores as it always has.

## What the code said (premise check, with evidence)

- (a) Where a backup is looked for and which code it restores as: a backup is filed in `courses/_backups/<CODE>/`, and `BackupItem.courseCode` is that folder's code. Every restore targets `item.courseCode`: `CourseRestorer.restoreBackup` (`coursesDirectoryURL.appendingPathComponent(item.courseCode)`), `restoreSection` and `restoreSectionFromTheMenu` (`unpack(item.fileURL, named: item.courseCode, ...)`), and `RestoreSwap.restore`'s `courseCode`.
- (b) What the zip says about its course: its one top folder's name, and that folder's `course_config.json` → `course_code`. `Course.displayCode`'s note: `course_code` equals the folder name for every course a teacher teaches (`CourseRenamer` is its only writer and moves the folder in the same breath); a reference course's folder carries a year suffix (`ICS3U-2025`) while its `course_code` stays the code a teacher reads (`ICS3U`).
- (c) Nothing records the codes a course was renamed from: no key in `course_config.json`, and `CourseRenamer.swift` 18 to 22 says backups stay in `_backups/<OLD CODE>/` under their old names and restore under the item's code. So a backup made before a Rename Course is filed under the old code and restored AS the old code: its folder and its settings are that code, and it is never refused.

## The rule (`RestoreSwap.holdsADifferentCourse`)

A folder named the code being restored is the course, as it always was. Otherwise (the single-folder fallback), the folder's `course_code` decides: the backup holds a different course when that code is not empty, is not the code being restored, and the code being restored is not that code followed by a dash (a reference course's folder). Accepted: a folder named the code; a folder of another name whose settings say the code; a reference course's backup; a backup made before a Rename Course. Refused: a folder whose settings name another course (HIST2O, or a reference HIST2O-2025). Checked right after the unpack, before anything moves, at the three places a backup is restored: `RestoreSwap.restore` (whole course, `Failure.unreadable`, mapped to `backupHoldsNoCopy` as before), `CourseRestorer.restoreSection` and `restoreSectionFromTheMenu` (`Problem.backupHoldsNoCopy`). No new words: the 2a alert's strings come from `RestoreWholeCourseWording` through `WorkspaceModel.backupCouldNotBeOpenedMessage`.

Archives: a whole-course Restore from Archived goes through `RestoreSwap.restore` and is checked (an archive's folder is always its code, so it passes on the folder name); only an archived SECTION is not checked (it uses `extract`, and only where the section is absent). (Corrected on the Windows twin's branch, n1a review LOW 1.)

## HIG

Alerts (https://developer.apple.com/design/human-interface-guidelines/alerts), read live 23:10: "Use alerts sparingly. Alerts give people important information, but they interrupt the current task to do so. Encourage people to pay attention to your alerts by making certain that each one offers only essential information and useful actions." The refusal is an existing alert with the approved words and OK alone; nothing new is shown, and it appears only when the restore would otherwise replace ICS3U with another course. No control added, so nothing invisible.

## For documentation 12

Windows must do the same (twin `night2-1aw`): after unpacking a backup for a whole-course restore or a Restore Section N of CODE, and before anything moves, take the one course folder found (named CODE, or the single folder the zip holds) and read its `course_config.json`'s `course_code`. Refuse with the 2a alert (title `backupCouldNotBeOpenedTitle`, message `backupHoldsNoCopy` with CODE) when the folder is not named CODE and that code is not empty, is not CODE, and CODE does not start with that code and a dash. Everything else restores as before. Contract: `course-management.json` → `backups.restoreWholeCourse.differentCourseCases` (7 rows, by `name`: `expectedCode`, `folderName`, `settingsCode` (null for none), `refused`) and `differentCourseWhy`. The Mac replays every row (`RestoreRefusesADifferentCourseTests.testEveryDifferentCourseCase`). No Windows test reads these keys today, so none goes red and no ledger row is needed; the twin adds the reader and replays the rows by name.

## Runs

- Tests first, commit c93519bb5, compiled and RED (`run-red.log`): `testRestoringICS3UFromABackupOfHIST2OIsRefused` ("Could not do that" is not equal to "This backup could not be opened."; backupProblem nil; ICS3U's bytes changed: "ICS3U is byte for byte as it was"; "nothing staged is left"), `testRestoringSectionOneOfICS3UFromABackupOfHIST2OIsRefused` ("XCTUnwrap failed: expected non-nil value of type "Error" - Restore Section 1 is refused"). The two guards passed.
- At the head: 19 classes (own, WholeCourseRestoreDoorTests, RestoreWholeCourseContractTests, the restore and section-restore classes, and every class that reads RestoreSwap.swift, CourseRestorer.swift or course-management.json as source text): 307 of 308 passed; the one failure was this piece's own test helper counting `.internal` as staging (it holds other things), narrowed to `.internal/restoring` and `.plantoir-*`; own class then 5 of 5 (`run-own.log`). `origin/dev` is still 731944ff4, so nothing to merge.

## Must-fail lines

`windows-app/notes/912-n1a-mustfail.json`, 3 rows, each `find` occurring exactly once at the head (checked by script): 1 the comparison removed (`testRestoringICS3UFromABackupOfHIST2OIsRefused`); 2 Restore Section N not checked (`testRestoringSectionOneOfICS3UFromABackupOfHIST2OIsRefused`); 3 the old-code backup refused, by the wrong rule "only onto a course that is there" (guard `testABackupMadeBeforeARenameCourseStillRestores`). Not run by the writer.

## Set aside

- A zip whose one folder is named ICS3U but whose settings name another course (reached only by renaming a folder by hand before zipping it): not told apart, restores as before, and ICS3U takes that content.
- A zip whose course settings carry no `course_code` (a much older version's backup, or settings edited by hand): not told apart, restores as before.

## Parked

None.

## Self-check

1. One invariant; only RestoreSwap.swift, CourseRestorer.swift, the contract, the new test class and notes changed. 2. Tests-first c93519bb5 compiled and was red (lines above). 3. Own and source-reader classes only, no gate, no UI class. 4. Three must-fail rows, each `find` once (script). 5. House-style grep on the Swift diff empty; MARK sections in the new class. 6. No new words, control or interim state; no link code. 7. New contract rows replayed on the Mac by name; no Windows reader yet, so no ledger row. 8. Set aside: two lines above.

## For the director

Gates owed: `contracts/` touched, both gates. Windows twin `night2-1aw` replays `differentCourseCases`.
