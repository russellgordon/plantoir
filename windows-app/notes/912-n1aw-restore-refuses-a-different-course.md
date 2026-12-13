# #912 n1aw (Windows): a restore from a backup of a different course is refused, as on the Mac

Branch `issue/912-n1aw-restore-refuses-a-different-course`, from `origin/day13/integration-14` aaf3f727b (dev with the Mac's n1a ff38750f4); `origin/dev` merged (nothing new). Ruling: Russell, round 8 Q11 of 2026-12-12, with round 2's 2a words.

## Invariant

On Windows, Restore from Backup… of ICS3U and Restore Section N of ICS3U from a backup whose one course folder is a different course are refused before anything changes, with the 2a alert ("This backup could not be opened." / `backupHoldsNoCopy`); a backup of ICS3U filed under its older code before a Rename Course still restores; the rule is the Mac's, word for word.

## Premise check (at aaf3f727b)

- The same gap as the Mac: `CourseRestorer.PayloadIn` takes the folder named the code, or else the single folder the zip holds, and nothing compared that folder's course with the code. A zip holding only HIST2O restored as ICS3U put HIST2O's content in ICS3U's folder.
- Three doors unpack a backup: the whole course (`RestoreSwap` straight after `UnpackBesideTheCourses`, before `ReadTheSettings`), Restore Section N from the menu (`RestoreSectionFromTheMenu`) and the assistant's section restore (`RestoreSection`), each through `RestoreStaging.Unpack`. The check sits straight after the unpack at each, before anything moves; a throw there removes the staging folder as every earlier refusal does.
- An archived SECTION (`Extract`) is not checked, as on the Mac; a whole-course Restore from Archived goes through the whole-course engine and is checked (an archive's folder is always its code).
- Words: the refusal throws `CourseRestorer.BackupHoldsNoCopy(code)`, which `RestoreWholeCourseWording.AlertForARefusedRestore` already turns into the 2a title and `backupHoldsNoCopy`. No new words.

## The rule (`CourseRestorer.HoldsADifferentCourse`, the Mac's `holdsADifferentCourse`)

A folder named the code is the course. Otherwise the folder's `course_config.json` `course_code` decides: refused when it is not empty, not the code, and the code is not that code and a dash. Settings that do not read count as no code here (the whole course's own settings check still refuses them).

## Contract (the n1a review's two LOWs, fixed here)

- `differentCourseWhy` now says only an archived SECTION is not checked; a whole-course Restore from Archived is.
- Row 5 now holds what its name says (`folderName` `ICS3U-2025`); the space shape it used to hold is a row of its own, named for what it is. 8 rows; Windows replays every row by name (`RestoreWholeCourseContractTests.EveryDifferentCourseCase`), the Mac's `testEveryDifferentCourseCase` replays them too (its count floor is 7).
- The Mac's n1a notes line on archives corrected to match.

## HIG

Nothing new is shown: an existing alert with approved words, OK alone. Alerts (https://developer.apple.com/design/human-interface-guidelines/alerts, quoted in the Mac's n1a notes, read 23:10): "Use alerts sparingly. … making certain that each one offers only essential information and useful actions." No control added.

## Tests

`RestoreRefusesADifferentCourseTests`: whole course refused (2a words, course byte for byte, nothing staged); Restore Section 1 from the menu refused; the assistant's section restore refused; guards: a backup made before a Rename Course (ICS3U filed and zipped, the course now ICS4U) restores as ICS3U and leaves ICS4U alone; the course's own backup restores, section and whole. `RestoreWholeCourseContractTests`: the 8 rows by name.

## Must-fail lines

`vm-tools/guest/912-n1aw-mustfail.json`, 3 rows (comparison removed; the menu's Restore Section N unchecked; the old-code backup refused); every `find` occurs once. None run by the writer.

## Set aside (the Mac's, unchanged; nothing Windows-own)

- A zip whose one folder is named ICS3U but whose settings name another course: restores as before.
- Settings with no `course_code`: restores as before.

## Parked

None.
