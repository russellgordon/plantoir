# #899 u7-22 (Mac): a change refused because another change to the course is still being made says so

Writer started 22:47 on 2026-12-15; hard stop 00:27. Base `origin/day15/mac-stack` (3a6a97af8). Rulings: Round 15 rulings 2 and 3, Round 18 (all five items), Round 11 (Delete Backup and Delete Archive keep their words).

## What landed

- One way to tell the case: `RefusedForAnotherChange.isAnotherChangeUnderWay(error)` (`Models/Undo/RefusedForAnotherChange.swift`), by type: `JournaledStepError.anotherChangeIsUnderWay` or `UndoRestoreSetAside.TheListIsBusy`. Never by text.
- **Premise found partly false.** With the list's lock held by another change (the ordinary case: another change being written this moment), `JournaledWrite.begin`/`beginOps` waited `lockWaitSeconds` and returned `couldNotRecordTheStep`, the same outcome as a list that cannot be written at all; `anotherChangeIsUnderWay` was only the rare dead step left to settle. So the live `begin` paths now return `.anotherChangeIsUnderWay` for `UndoJournalError.lockBusy` (`UndoTrailHook.listWasHeldByAnotherChange`); the trail's could-not-record line ("the list was busy") is still written. Every caller already treated the two outcomes alike (`WorkspaceModel` 3728, 3777), so nothing else changes. A list that truly cannot be written keeps `couldNotRecordTheStep` and its old words (the restores keep `RestoreSwap.listBusyReason` for it, unchanged).
- Contract `shared-rules.json` → `undo.wording.refusedForAnotherChange` (note, `waitAMoment`, 12 sentences, 2 trail lines); `activityTrail.mustRecord` → `course restore left as it was` carries the two lines.
- Callers, each through the one function: Add Section (`SectionAdder`), the unit word (`UnitWordRenamer.carryOut`), Restore from Archived section and whole course (`CourseRestorer.restore`), Restore Section from a backup (`CourseRestorer` after `swapSectionInPlace`), Restore from Backup whole course (`RestoreSwap.Failure.anotherChangeIsUnderWay`, new, said by `WholeCourseRestore.problem`), Rename Course (`CourseRenamer.MadeStep.refusedForAnotherChange`), Remove Course and Remove Section (`ScheduledDeployCleanup.refusedForAnotherChange`), New Course (`NewCourseCreator`), Deploy Later set and cancel (`ScheduledDeploy.scheduleDeploy`, `cancelAsAStep`), the timetable (`SectionTimetableStore.Problem.refusedForAnotherChange`, said by `SectionScheduleSheet.sentence(for:noun:)`; the assistant reads it as the old `couldNotWrite`), Copy a Page (`CopySkip.Reason.anotherChangeIsStillBeingMade` with the destination code).
- Trail: a whole-course restore refused for this reason writes ruling 3's line in place of "a file could not be moved, and every file went back"; a one-section restore writes Round 18's line (event `course restore left as it was`, with the section). Every other restore failure keeps its line.

## Fix round (review MEDIUM 1, LOW 2), writer started 23:08, hard stop 00:08

- The list's lock is one for every course and working folder, so a held lock cannot be tied to a course. It is now its own outcome, `JournaledWriteOutcome.theListIsBusy` and `JournaledStepError.theListIsBusy` (both doors), beside the course-scoped `anotherChangeIsUnderWay` (a step of the same course left part way). `RefusedForAnotherChange.listIsBusy(error)` tells them by type (`TheListIsBusy` counts as busy). Every sentence but New Course's then ends "because another change is still being made." (contract `endingWhenTheListIsBusy`, `whenTheListIsBusy`); the course-named ending stays for the course-scoped case. Trail: "Restore of ICS3U not started: another change was still being made." and the section form (`…TrailLineWhenTheListIsBusy`). The Archived whole-course restore writes its trail line where the case is told.
- Restore from Backup (whole course and one section) meets the list first at its step's begin, before the swap: a held lock there takes the busy ending, a step of the course left part way the course-named one (the whole course since the int26 sweep fix, `UndoRestoreBackupStep.begin`). `Failure.anotherChangeIsUnderWay` is reached only when the lock is taken between the begin and the swap.
- Tests added: the timetable driven with the list held (files door), Restore Section from a backup, a section restore refused for another reason, New Course, Deploy Later set and cancelled, the two endings by type.
- Must-fail row 7 stayed green because it was badly aimed: it removed the files door's mapping, but Add Section's step (settings and a folder) is made through the ops door. Re-aimed at the timetable's driven test; row 11 covers the ops door with Add Section; row 10 the busy ending.

## Old path, kept or dropped (rule 1)

Every refused action wrote nothing and still writes nothing; what is put back (the course's settings copy in Add Section, the rename record, the shelf lock, staging folders, the archive made before a removal) is as before; the could-not-record trail line is still written. Only the sentence changed, and the restores' trail line for this case.

## Grey out before refusing

A quick collision cannot be known beforehand: Round 16 ruling 1 greys only during the long changes (u7-23's). These are refusals, rightly, the backstop for a race. HIG Alerts (read live, 2026-12-15): "Alerts often describe problems and serious situations, so avoid being oblique or accusatory, or masking the severity of the issue." The sentence names what was not done and why; the second paragraph says what to do. Add Section's warning slot keeps its place.

## Left as they are

Delete Backup and Delete Archive (round 11's words). The assistant's tools (`saidWhenTheStepStopped`). Actions that land nothing and show nothing. Deploy Later and New Course are also reached by the assistant (`AssistToolRunner` 3743; New Course from the wizard's runner), which now reads the same ruled sentence there: the same act, the same words.
- Not built, no ruled words: renaming a special folder (`CourseSettingsView` 1336, "Nothing was changed … The file couldn’t be saved." through `SpecialFolderRenamer.nothingWasChanged`); Course Settings' save (`CourseConfiguration.swift` about 1701); re-dating and inserting classes. Their words wait on Russell.

## What Windows must do (Win-36)

Say every sentence of `undo.wording.refusedForAnotherChange`, names filled in, two paragraphs, for the same actions, from the one test of `UndoActionStep`'s busy outcome (`windows-app/Plantoir.Core/Undo/UndoActionStep.cs` 896 to 897); make a held list lock read as another change, not as could-not-record; write the two trail lines. Held in `NamedGapLedger.cs` as `refusedForAnotherChange` under `Reason899U7_22`.

## Proof

Tests first: `RefusedForAnotherChangeTests` (new, 14) and the two busy-list rows of `UndoRestoreFromArchivedStepTests`. Must-fail rows: `899-u7-22-mustfail.json`, 9, written, not run. One `xlock.sh` run after the last change (22:59 to 23:02): 35 of 35 classes, 604 tests, 0 failures, 1 skipped (as before). Gates owed: both (`contracts/` changed).

## Parked (for Russell)

- Copy a Page of three pages refused because another change to ICS3U is still being made: each page's line reads "“Unit 1, Day 2” could not be copied because another change to ICS3U is still being made." with "Wait a moment for it to finish, then try again." after each. Recommended: say "Wait a moment…" once, after the last page's line.

## Set aside

Two windows refusing each other at the same instant: each says its own sentence.
