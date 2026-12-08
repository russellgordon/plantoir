# 873-7b: every whole-course restore said to the teacher leaves its line on the activity trail, and so does a one-section restore that kept folders (#873, the mac's #909), 2026-12-07

Branch `issue/873-7b-the-trail-at-the-restore`, stacked on `issue/873-7a-a-reason-names-no-path` at 80de77655. Tests first: 6065d0f1d. Code: 08ba8eb9c, 26c9498fd and 4543c17d8 (the fault replay checks its `trail` key).

## For PROGRESS

- `ActivityTrail.Event`: `CourseRestoreLeftAsItWas`, `CourseRestoreStoppedPartWay`, `CourseRestoreKeptFiles`, `SectionRestoreKeptFiles`, with their contract names; `CourseRestoreLeftAsItWasLine`, `CourseRestoreStoppedPartWayLine` (at the restore only), `CourseRestoreKeptFilesLine` with `KeptBecause`, `SectionRestoreKeptFilesLine` and `NoteSectionRestoreKeptFiles` (nothing when none was kept): the mac's words.
- `Plantoir.Core/Models/WholeCourseRestoreTrail.cs` (new): `DidNotGoAhead` and `AskedWhen` with the mac's phrases (no `mediaNotPutBack`: #912), `Refused(WholeCourseRefusal)`, THE one writer `NoteDidNotGoAhead`, `NoteTheEngineFailure` (the mac's `noteLeftAsItWas(_ failure:)`; a stop writes `course restore stopped part way` and nothing else), `NoteWhatWasKept`.
- A refusal is noted where it is asked: `RefuseIfAnyApplies` takes `asked` and the backup's file name and marks its `RestoreException` with `Data[WholeCourseRestoreTrail.Kind] = Refusal`; `RestoreWholeCourseFrom`'s catch notes every other error once (the unpack's unreadable archive, marked `Unreadable` in `RestoreSwap`, as `the backup could not be read`; anything else `otherProblem`), and `NoteWhatWasKept` after the engine returns. `RestoreWholeCourse`: the space check notes `notEnoughSpace` with no size; an archive that fails notes `otherProblem`. A data marker, not a subclass, because `Assert.Throws<RestoreException>` is exact-type in many existing tests.
- The Archived whole course: its refusals are not noted (asked is null), as the mac's archived route notes none; its engine failures and kept files are, through `RestoreWholeCourseFrom`.
- The click (`SidebarPane.AskWhichRestore`): the switch now yields the title and message; one `NoteDidNotGoAhead` call, asked before the archive, then the one `ShowError`.
- Get Ready's Restore Course held back by a rename (`folderRename`) or a deploy (`busy`), asked before the archive (2b review LOW 5).
- `section restore kept files`: after `section restored` in `MenuSectionRestore.Run` and in `AssistWindow` (no unit test reaches the window's call).
- Rides with this piece: the one-section swap's `LeftAsItWas(n, error.Message)` now goes through `RestoreSwap.ReasonWithoutStagingPaths`.
- `RestoreWholeCourseContractTests` joins `SharedActivityState` (it redirects the trail now) and its fault replay checks `trail`: one line of the event the row names, none of the other.
- Ledger: the four out of `Owed(ActivityTrailEvents, 873, …)`; `Reason873` names only `unfinished restore settled` (873-7c).

## Where a line is written

| File | Event | Kind | Asked |
|---|---|---|---|
| `CourseRestorer.RefuseIfAnyApplies` | left as it was | the refusal's | as passed: before the archive, after it, before the swap (`RestoreWholeCourse`) |
| `CourseRestorer.RestoreWholeCourse`, space check | left as it was | notEnoughSpace (no size) | none |
| `CourseRestorer.RestoreWholeCourse`, the archive | left as it was | otherProblem | none |
| `CourseRestorer.RestoreWholeCourseFrom`, Failure | left as it was / stopped part way | per `NoteTheEngineFailure` | when it began, for another restore |
| `CourseRestorer.RestoreWholeCourseFrom`, other error | left as it was | unreadable or otherProblem | none |
| `CourseRestorer.RestoreWholeCourseFrom`, success | kept files | noArchive / notInTheArchive | none |
| `SidebarPane.AskWhichRestore` | left as it was | the refusal's | before the archive |
| `StartOfYearRestoreOffer.RestoreCourseIsPressed` | left as it was | folderRename / busy | before the archive |
| `MenuSectionRestore.Run`, `AssistWindow` | section restore kept files | count | none |

## Where Windows' words differ from the mac's

- `notEnoughSpace` carries no "(about … more needed)": Russell's ruling 5, 2026-12-07 (ORDER questions 9 and 10 ask about the mac's line).
- A top-level item held open by another program (Windows' `InUse`) is said as `lockedAtTheTop` with its name: "locked or cannot be changed" covers it.

## For documentation 12

Every whole-course restore said to the teacher leaves one `course restore left as it was` line (why, as the mac's fixed phrase, and when a refusal was asked), or `course restore stopped part way` for a stop, written where it is decided; one that worked and kept files writes `course restore kept files` per kept folder.
A one-section restore that kept folders backups leave out writes `section restore kept files` after `section restored`, on both routes, with a count and where, never which.

## Red lines (tests first, 6065d0f1d, VM A)

Built (tests built and ran). `RestoreTrailTests` 8 failed of 10: every restore test. `EachWayTheEngineLeavesTheCourseAsItWasIsItsOwnPhrase` was green at tests-first (the mapping function was in the commit; nothing called it) and `ARestoreThatWorkedAndKeptNothingWritesNoneOfTheseLines` green by nature. The `StartOfYearTests` and `MenuSectionRestoreTests` facts were not run red (budget).

## Runs (VM A)

On 08ba8eb9c: app x64 build 0 errors; `StartOfYearTests` 20/20, `MenuSectionRestoreTests` 17/17, `SectionSwapTests` 13/13, `SectionRestoreTests` 33/33, `RestoreRefusalContractTests` 18/18. On 4543c17d8 (26c9498fd did not compile: the replay helper lacked `trail` and `name`; fixed before any push): `RestoreTrailTests` 10/10, `RestoreWholeCourseContractTests` 109/109, `ActivityTrailWiringTests` 4/4, `ContractTests` 30/30, `NamedGapLedgerTests` 8/8, `UndoWriterScanTests` 5/5, `UndoOpKindsContractTests` 78/78. 345 of 345 across the twelve classes.

## Must-fail lines

`vm-tools/guest/873-7b-mustfail.json`, five rows, each `old` ASCII and once at the head (checked by script). Not run by the writer.

1. AfterTheArchive noted as BeforeTheArchive: `RestoreTrailTests.ARestoreRefusedAfterTheArchiveWritesOneLineAskedAfterTheArchive`.
2. A stop also noted as left as it was: `RestoreTrailTests.AStopPartWayWritesStoppedPartWayAndNotLeftAsItWas` (and the fault replay's stop rows).
3. No-archive kept line not written: `RestoreTrailTests.ARestoreWithNoArchiveOverACourseWritesOneKeptFilesLine`.
4. Section helper writing when none kept: `MenuSectionRestoreTests.ASectionRestoreThatKeptNothingWritesNoKeptFilesLine`.
5. Get Ready's deploy hold writing nothing: `StartOfYearTests.ADeployHoldingRestoreCourseBackWritesOneBusyLineAskedBeforeTheArchive`.

## Parked questions

- The Archived whole course's refusals write no line (as the mac's archived route); should they, and asked when? A teacher reaches it by restoring an archived course while another restore of it has not finished.

## Self-check

1. One invariant; only `windows-app/` and the rows file touched.
2. One function writes `left as it was`; a refusal is marked and skipped by the engine's catch; a stop writes only its own line; `course restored from a backup` is written only after the engine returns.
3. `RestoreTrailTests.AssertNoSizeAndNoPath` reads the refusal, space and kept lines; the stop line names a path inside the working folder only.
4. Ledger: `Reason873` names only `unfinished restore settled`.
5. Tests-first commit built in VM A before any push; rows ASCII, once each.
6. VM A parked and unlocked by its owner `writer-873-7b`; nothing left running.
