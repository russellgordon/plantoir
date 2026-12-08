# 873-7c: every restore the next reading settles leaves its line on the activity trail, and the contract stops saying Windows owes the staged restore (#873, the mac's #909), 2026-12-07

Branch `issue/873-7c-the-trail-at-the-reading`, stacked on `issue/873-5f-one-settler-takes-a-claim` at 7b3f6b5b4 (the prompt's base; the brief named 7b, written before 5 to 5f). Tests first: 875ad26ed (the trail at the reading) and d13401e9c (review 3a LOW 1, carried here at the coordinator's word), each built in VM A before any push. Code: a5bf5eef5, ce4383605 (LOW 1). Contract prose: 324703393.

## For PROGRESS

- `RestoreSettle.Settled` gains `Backup` (the record's backup file name, null for no record) and `Found` (the plain phrase), set in `SettleOne` from the record as read under the claim, before `Act` can change its phase (a blocked put-back writes `stopped`; the line still says what was found).
- `ActivityTrail.Event.UnfinishedRestoreSettled` ("unfinished restore settled"); `UnfinishedRestoreSettledLine` (the mac's `unfinishedRestoreSettledLine`, the found part in plain words, no brackets); `FoundPhrase`; `NoteSettled` (the mac's `settleUnfinishedRestores` loop: the settled line; `course restore stopped part way` with `atTheNextReading` when the settle says `StoppedPartWay`; `course restore kept files` when it finished and kept, `NoArchive` for `KeptWhatWasInTheFolder`, otherwise `NotInTheArchive`). `CourseRestoreStoppedPartWayLine` gains `atTheNextReading` (the mac's words).
- Written in ONE place for a settle: `RestoreSettle.Settle`'s loop, after each outcome is added. Another computer's restore: in `UnfinishedOnAnotherComputer`, beside the sentence, after `alreadyTold.Add`, so once per staging folder per window (the mac's `unfinishedOnAnotherComputer`).
- `RestoreSettleTests` and `RestoreKillTests` join `SharedActivityState` (a settle writes the trail now); `RestoreSettleTests` sends it to its own file.
- Ledger: `Owed(ActivityTrailEvents, 873, …)` and `Reason873` removed (no other row used it); its stale comment line too.
- Review 3a LOW 1: `RestoreSwap.Failure.LeftAsItWas` gains `BeforeAnythingMoved`, set only by the pre-swap catch (staging folder, either record, the aside folder, the listing); `WholeCourseRestoreTrail.NoteTheEngineFailure` notes it `OtherProblem` ("it could not finish"), as the mac notes such an error. The alert is unchanged.

## The five found phrases (`ActivityTrail`)

- `FoundBeforeAnythingMoved` (unpacking): "before anything of the course had moved"
- `FoundPartWayThroughMoving` (swapping): "part way through moving the course's files"
- `FoundAfterEveryFileMoved` (done): "after every file had moved"
- `FoundAfterItStopped` (stopped): "after it had stopped part way"
- `FoundNoRecord` (no record): "a folder a restore had set aside, with no record of it"

The line: "found a restore of ICS3U from ICS3U backup.zip that did not finish part way through moving the course's files: put back as it was". The contract's `carries` asks for "what was found"; its bracket lists the states, and the plain phrase says the same state, so no line is held (Russell's ruling 3; the mac's own words are ORDER question 10).

## Clauses rewritten (prose only; no key, value the mac reads, case or count changed)

- `contracts/shared-rules.json` 317 (`section restored`): "Windows' whole-course and section restores still empty first (#873)." to "Windows' section restore is staged since #911 and its whole-course restore since #873."
- 322 (`section restore stopped part way`): "Windows owes it with the staged swap." to "Windows writes it since #911."
- 327 (`course restore left as it was`), 332 (`course restore stopped part way`), 342 (`course restore kept files`): "Windows owes it with the staged restore (#873)." to "Windows writes it since #873."
- 337 (`unfinished restore settled`, `why`): added "Windows writes it since #873, saying what was found in plain words rather than the phase's name."
- 347 (`section restore kept files`): "Windows owes it with #873: until then its one-section restore keeps such a folder in its aside copy (#911)." to "Windows writes it since #873."
- `contracts/README.md` 653: "**Owed on Windows** (#873, the `windows` issue drafted from #909)" to "**On Windows since #873** (the `windows` issue drafted from #909)".
- `contracts/README.md` 2148: "**Owed**, with #873 … **Unrun rather than red** … until Windows implements them or holds them by name …" to "**Run on Windows since #873** … Windows writes [the four events], so `SharedRules_ActivityTrailEvents_Exist` holds none of them …; the rows a small backup's restore owns stay held by name under #912".
- `documentation/12-windows-app.md` "What #909 owes Windows": the left-out-folders bullet and the trail-event bullet say built; the whole-course set-aside bullet stays (873-8a).

## For documentation 12

Every folder the next reading settles writes one `unfinished restore settled` line from `RestoreSettle.Settle`'s loop, what was found in plain words, with `course restore stopped part way` at the next reading and `course restore kept files` for a finish that kept; another computer's restore writes its line once per window.
A whole-course failure before anything moved is noted "it could not finish", never as a move that failed.

## Red lines and runs (VM A)

Red: at 875ad26ed `RestoreSettleTests` 7 failed of 44 (every new test, no line written); at d13401e9c `RestoreTrailTests` 1 failed of 11 (`AFailureBeforeAnythingMovedWritesItCouldNotFinish`). All three builds succeeded at each.

At 31f632a6c (app x64, tests and UI tests built): `RestoreSettleTests` 44/44, `RestoreTrailTests` 11/11, `RestoreWholeCourseContractTests` 110/110, `ActivityTrailWiringTests` 4/4, `ContractTests` filter 1632/1633 (the one is `EveryQuestionTheMacDeployLauncherAsksIsGuardedAtTheTopLevel`, #1034, red on `dev`), `NamedGapLedgerTests` 8/8, `UndoWriterScanTests` 5/5, `UndoOpKindsContractTests` 78/78.

## Must-fail lines

`vm-tools/guest/873-7c-mustfail.json`, five rows, each `old` ASCII and once at the head (checked by script). Not run by the writer.

1. The phase in brackets for `swapping`: `RestoreSettleTests.ASwappingRecordPutBackWritesOneSettledLineInPlainWords`.
2. The kept-files line keyed on `Leave` instead of `Finish`: `ADoneRecordFinishedThatKeptAPageWritesTheSettledLineAndOneKeptFilesLine`.
3. `atTheNextReading: false`: `APutBackThatCouldNotPutEveryFileBackWritesStoppedPartWayAtTheNextReading`.
4. `alreadyTold` not consulted: `AnotherComputersRestoreWritesItsLineOnceAWindow`.
5. The pre-swap `LeftAsItWas` not marked: `RestoreTrailTests.AFailureBeforeAnythingMovedWritesItCouldNotFinish`.

## Parked

- A record whose phase this build does not know: the line says "that did not finish" with no found phrase (the settle keeps it). Should it have a sixth phrase? A teacher reaches it only by a record written by a newer Plantoir.
- Review 3a LOW 3 (two summaries on `RenameIfNoOneElseHasIt`) is not carried here: the coordinator named only LOW 1.

## Self-check

1. One invariant (the trail at the reading, and the contract's "Windows owes" clauses), plus LOW 1 as the coordinator asked; nothing of 8a or 9 touched; no Mac product code.
2. Settle lines written in one place in Core (`Settle`'s loop); another computer's once per window in `UnfinishedOnAnotherComputer`.
3. No phase word, size, record file or internal folder in any line: `AssertSaysNoPhaseSizeOrRecord` in every new test; no list of names.
4. Ledger true: `Reason873` gone; the whole-course set-aside still named in documentation 12.
5. Contract edits are prose only (JSON parses; the diff touches `why` strings and README prose). Both gates owed at window D (`contracts/` changed by 7a and 7c).
6. Tests-first 875ad26ed built in VM A before any push. Rows ASCII, once each.
7. VM A's lock is `writer-873-7c`'s, released after park.
