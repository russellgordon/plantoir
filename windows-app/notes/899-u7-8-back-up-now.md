# #899 u7-8: Back Up Now is not a step (Mac)

Brief: `vm-tools/briefs/2026-12-13-u7-8-back-up-now.md` (main part), run brief `2026-12-15-RUN.md`. Base: the u7-7b lows head c4153c04f (a stack). Branch `issue/899-u7-8-back-up-now`, worktree `wt-899-u7-8`. Started 01:08 on 2026-12-16; hard stop 03:25 for the whole line.

## Premise check (at c4153c04f)

- Holds: `WorkspaceModel.backUp(_:)` calls `CourseArchiver.backUpCourse`: a zip into Backups, then `pruneBackups`. The scan's `CourseArchiver.swift` entry still says `waitsFor: U5 (Back Up Now's backUpCourse and its prune, u7-8)`.
- Changed: the prune deletes only the assistant's copies and the Section menu's copies (five of each), never a teacher's backup. Test 3 plants the assistant's.
- Assistants: the built-in assistant has a back-up tool, `back_up_course` (`AssistToolRunner.backUpCourse`, through `savingACopy` into the same `backUpCourse`). The test covers it (test 4). The outside assistant's server (`AssistMCPServer`) offers the same tool set through the same runner.

## The invariant (as built)

Back Up Now makes no step. With steps on the list, a Back Up Now from the menu (`WorkspaceModel.backUp`) or from the assistant's `back_up_course` leaves every byte of the list's folder as it was, live and in shadow: no step, no `cleared` line, the same newest. Its prune of the oldest assistant copies records nothing either. Nothing in the app changed: the behaviour already held. This piece pins it (`UndoBackUpNowIsNotAStepTests`, 6 tests), relabels the scan entry and says it in the contract.

- Scan: the `Models/CourseArchiver.swift` entry is now `notAStep:` and names Back Up Now (from the menu and from `back_up_course`) with Russell's words. The count is unchanged (9).
- Contract: in `shared-rules.json` -> `undo.rule.clearing`, after the sentence on setting up an outside assistant: "Back Up Now is not a step and clears nothing (Russell, 2026-12-13): it changes nothing in a course; a backup no longer wanted is removed with Delete Backup." A new last `undo.stepCases` row, `step: backUpNow`, `undo: noStep`, `listAfter: asItWas`. The Mac's page replay passes it over to this class and counts it out (`UndoJournalContractTests.testStepCases` stays 5). Windows holds it by name under `Reason899U5` (`NamedGapLedger.cs`, the reason extended). The `listAfter` key is one Windows' replay does not check, so the held case still stops at its gap.

## For documentation 12 (Windows)

Back Up Now (and any assistant back-up tool) makes no Undo step and writes nothing to the list, its prune included; pin it with a test and take the stepCases row off the ledger.

## Runs

- Tests first ea884ed9b: red in a real build, 01:09. `testTheScanSaysBackUpNowIsNotAStep` failed ("waitsFor: U5 (Back Up Now's …"), and so did `testTheContractRowSaysNoStep` ("0 is not equal to 1 - one backUpNow row"). Tests 1 to 4 were green at red, because the behaviour already held. Must-fail rows 1, 2 and 4 aim at them.
- Green at the head: 11 of 11 classes (UndoBackUpNowIsNotAStepTests, UndoWriterScanTests, UndoJournalContractTests, UndoDeployLaterStepTests, SharedRulesContractTests, ContractTextShapeTests, BackupTests, UndoDeleteBackupStepTests, WhileACopyIsSavedTests, AssistBackupOffTheMainActorTests, CourseArchiverTests), through xlock. On the first run `UndoJournalContractTests.testStepCases` counted 6 page cases, not 5; the row is now counted out as the schedule rows are, and the rerun was green.

## Must-fail lines

`windows-app/notes/899-u7-8-mustfail.json`, 4 rows: a step recorded by Back Up Now (1), a `cleared` line from the menu's Back Up Now (2), the scan entry put back to `waitsFor: U5` (3), and a `cleared` line from the backup door itself, which catches the menu, the prune and the assistant's tool together (4). Each `find` occurs once in its file. Not run by the writer.

## Gates owed

Both gates (the contract changes). Windows: `NamedGapLedger.cs` only, not built here.

## Parked / Set aside

Parked: none. Set aside: none.

## Self-check

One invariant, no interface change, no new teacher-visible words (the contract sentence is Russell's, as the brief gives it). Own classes only, through xlock. House style followed. Must-fail rows written and not run.
