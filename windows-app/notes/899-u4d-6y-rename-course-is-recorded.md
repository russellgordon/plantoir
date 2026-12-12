# #899 U4d-6y: Rename Course is recorded (Mac)

Base: 6x's pushed head `origin/issue/899-u4d-6x-a-course-folder-move-is-read-as-a-course-folder` (c2e76da4d). `origin/dev` (1a9a99139) was already in it and had not moved at hand-back, so there is no merge commit.

## For PROGRESS

Rename Course is now in `contracts/undo-action-steps.json`, recorded from `CourseRenamer.rename` (`UndoActionStepsRenameCourse.swift`): `renameCourse` (ops `move`, `editJSON`) and `renameCourseWithASchedule` (ops `move`, `editJSON`, `external`). The format gains one key, `externals`, written only for a step with an `external` op. `make_undo_traces.py` makes those ops and seeds each target's `before`; the Mac's replay plays them with launchd a fake. 12 new action traces (action-271 to action-282); the 270 earlier ones are unchanged.

## For documentation 12

The whole of row 6 (U4d-6, 6x, 6y), for the Windows copy. Unbuilt; window F's PC run proves it.

What Windows' Rename Course must plan, in order, as ONE step (action `renameCourse`, made by the menu, holds `course`, its course the NEW code, no section):

1. Today's refusals first, before anything is planned (reference course frozen, a code that cannot be used, the same code, something already at the new name): no step, nothing changed, today's sentences.
2. The course folder's move, `courses/<OLD>` to `courses/<NEW>`, one `move` op with a `listingSha` (the folder's listing now). A folder whose listing cannot be read refuses the rename before anything changes.
3. `course_code` as one `editJSON` named at the NEW place (`courses/<NEW>/course_config.json`, opKinds.wholeOps: carried by the move), planned from the bytes read now; every other member and the teacher's spacing kept.
4. Each scheduled publish of the course in THIS working folder (found by reading the jobs themselves, scoped by working folder) one `external` op on `scheduledDeploy:<job name>` from its value now to nothing; it stands apart. A job whose value cannot be read is not planned and is named as not turned off. A job the scheduler will not remove when the step is made is dropped from the step, the rest made, and named as not turned off.
5. The step is made whole or not at all. After it lands, and only then, the built site outside the working folder is moved to the new code's place (not a step).

A move between two course folders is read by the course-folder rule at both places (6x: `opKinds.move`, `forMove(from, to)`; documentation 12 in `899-u4d-6x-...md`), so the built-site link and links checklist written after the rename never stop its Undo.

The recording format (`undo-action-steps.json`): `externals`, present only when a step has an `external` op; a list, in op order, of `{target, before?, after?}`, each value as the op stores it (left out: absent), in the shape `members` uses. A Windows reader turns each into one `external` op and puts it where the step's `ops` list puts `external` (the other ops keep their own order), and sets each target to its `before` before the trace's `action` call. On the Mac a `scheduledDeploy` value is `{plist, script}` in base64; Windows defines its own value, so the recorded one is only replayed on the Mac. Windows' readers (`UndoActionTraceContractTests.WhatThisReplayDoesNotMake`, `UndoActionStepsOnWindowsTests`) read named keys only; none of them reads every key, so `externals` chokes nothing (read, no Windows test changed).

Which rows hold what (`Reason899U4d`, checked by script): `UndoActionStepsOnWindows` holds `renameCourse` and `renameCourseWithASchedule` (9 of 9 held names are recorded steps); `UndoActionTraces` holds action-271 to action-282, all twelve Rename Course traces, each stopping by name at `folderMoves` (42 of 42 held positions exist and stop); 6x's `UndoCheckCases` row holds its three course-folder move cases. `Reason899U4d` gains the clause for U4d-6 and 6y.

## Runs

- Tests first, e4ade02c2 (`UndoActionStepsTests` alone, 19 tests): red only at `UndoActionStepsTests.swift:654 testEveryDailyActionIsOneStepThroughTheDoor : XCTAssertEqual failed: ("{` (the committed file does not hold the two recordings). `python3 -m unittest ...test_a_recorded_external_on_a_scheduled_deploy_is_made_standing_apart` red before the script read the key: `AssertionError: None != {'plist': 'cGxpc3Q=', 'script': 'c2NyaXB0'} : the target's before is in the starting state`.
- Recording: `TEST_RUNNER_PLANTOIR_WRITE_UNDO_ACTION_STEPS=1` on `testEveryDailyActionIsOneStepThroughTheDoor`, `** TEST SUCCEEDED **`; the 45 earlier steps identical, the note gained one sentence. `python3 scripts/make_undo_traces.py`: `wrote undo-traces.json (20 traces, 282 action traces, 552322 bytes)`.
- Check by script against the copy taken before: `action traces before 270 unchanged 270 after 282 new ['action-271'] ['action-282']`, `seeded traces unchanged True`, `other keys unchanged True ['note', 'seed', 'fixture', 'fixtureHashes']` (only `actionNote` gained a sentence).
- `python3 scripts/test_make_undo_traces.py`: 39 tests OK.
- At the head, once: `UndoActionStepsTests`, `UndoRenameCourseStepTests`, `UndoWriterScanTests`, `UndoJournalContractTests` (it replays `undo-traces.json` through `UndoContractReplay`): 53 of 53, `** TEST SUCCEEDED **` (one rerun after `testEveryRecordedFolderMoveHoldsTheListingItNames`' count went from 3 to 5 folder moves, now four rename steps).

## Must-fail lines

`windows-app/notes/899-u4d-6y-mustfail.json`, 3 rows, each on `CourseRenamer.swift`, each judged by `testEveryDailyActionIsOneStepThroughTheDoor`, every `find` exactly once at the head (script): 1 `setExternal` skipped; 2 each schedule planned to its own value; 3 `course_code` planned before the folder's move. Not run by me.

Refreshed (director's rider): `899-u4d-5b2-mustfail.json` row 3 rewritten against today's code, not removed (no 5bfix row judges `testTheActivityLinesAreWrittenAfterTheStepLands`): find `writeTheHeldStepTrailLines(landedBy: trimmed)` in `ScriptRunner.swift`, same sabotage (`heldStepTrailLines = []`). Every row of `899-u4d-6-mustfail.json` and `899-u4d-6x-mustfail.json` still finds its text exactly once (script).

## Set aside

- A recording made on a day after a fixture's fixed moment would see a schedule as gone by: the moment is fixed in 2099, so it never does in practice. (Brief.)
- The schedule's recording uses the fixed folder `/private/tmp/plantoir-undo-action-steps-rename-course` (removed before and after), so its job name and plist are the same text on every Mac; two suites recording at once on one Mac would share it. Reached only by running the suite twice at once; one would fail its recording.

## Parked

None.

## For U7

- `undoNewestAndRederive` and `redoNewestAndRederive` are `@concurrent`, and a scheduled publish is written only on the main thread, so through them a Rename Course (or rollover) schedule is always left apart. The Mac's replay undoes a step with externals through `undoNewest`/`redoNewest` on the main actor, as `UndoRenameCourseStepTests` does. U7's Undo menu must reach launchd on the main actor.

## For the director

- The replay changes only for a step with `externals`: its schedule folders are the trace's own, launchd a fake; every other trace replays exactly as before.
- `make_undo_traces.py` reads `externals` only in a step with a folder move (the one shape that holds them) and refuses any other by name, as it already did for `folderMoves` beside `moves`.
- `file-formats.json` does not describe `undo-action-steps.json`'s keys, so only the file's own `note` (and `actionNote` in `undo-traces.json`) changed.

## Self-check

1. One invariant; files: the new recording class, `UndoActionStepsTests.swift` (recorder, document, replay), `UndoActionStepsCourseSettings.swift` (a count), both scripts, the two generated contracts, the ledger, documentation 09, these notes, two must-fail JSONs.
2. Tests-first commit e4ade02c2 compiles and was seen red (above).
3. Own classes and the source-text reader only, once green; no gate, no whole suite, no UI class, nothing launched.
4. Must-fail rows in the JSON, every `find` unique; none run by me.
5. House style: the grep is empty for my lines; MARK sections in the new extension.
6. Switch off, nothing offered, no interim state, no link code, nothing a teacher sees.
7. Both recordings in the Mac's replay (282 traces); Windows holds both names and all twelve positions by exact name (script).
8. Set aside filled.
9. Every trace that existed before is unchanged: `action traces before 270 unchanged 270`.
10. No product file changed (`git diff c2e76da4d --stat -- mac-app/QuartzTeachers` empty).
11. Held names and positions checked by script after the last `make_undo_traces.py`.
