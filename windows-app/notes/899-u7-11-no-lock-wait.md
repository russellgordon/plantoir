# #899 u7-11 (Mac, U7d): the window never waits for the list's lock

Started 01:26 on 2026-12-16; hard stop 03:56 (150 minutes, the director's prompt). Base `origin/issue/899-u7-10-recovery-at-launch` (f16186e93) with `origin/day16/integration-26` merged in first (e986eefd7).

## For PROGRESS

- Rider (the review of u7-8 to u7-10), one commit each, pushed before the rest: A-L1 33bcdada3 (the finish of a `-gone` folder runs detached at a reading), C-L2 3f211c1d1 (`inShadow: true` at the shadow launch recovery), C-L1 tests first 66ce6d739 and code 5cf66a7a7 (an unzip folder names its owner; recovery leaves a live owner's), u7-7b lows row 7 97e3663a1 (badly aimed; a shadow test now guards it).
- u7-11 proper: `JournaledStep.makeOffTheMainActor()`, the async form; the runner's six main-actor callers already in `async` contexts converted; `UndoMainActorNeverWaitsTests` (live and shadow). Size guard tripped: the rest is u7-11b (below).

## Premise check (01:40, at e986eefd7; within 15 minutes)

- `JournaledStep.make()` is still synchronous and throws; the doc paragraph ("for U7 to settle") was still there; `UndoLock.take` still waits on an `NSCondition` on the caller's thread. True.
- `git grep -n "\.make()" -- mac-app/QuartzTeachers` outside `Models/Undo/`: 45 step makes (was about 41). Of these:
  - already off the main actor: `CourseArchiver` 268 and 351, `ReferenceReplacer` 226, `SpecialFolderRenamer` 776 (`Task.detached`), `CoursePageCopier` 1165 (`@concurrent`), `CourseRenamer.make` and `SpecialFolderRenamer.rename` (nonisolated, run detached by their callers);
  - on the main actor in an `async` function: `AssistToolRunner` 1548 (`wholeUnitRequested`), 4395, 4496, 4531 (`duplicateClassRequested`), 4961 (`duplicateAsTheNextClassFromTheMenu`), 7117 (`writeHowITeach`): 6, all converted here;
  - on the main actor in a synchronous function: 31 (listed under "Left for the next piece"), plus the doors in `Models/Undo/` that take the lock themselves from main-actor callers (`UndoRestoreBackupStep`, `UndoRestoreSectionStep` `beginOps`; `WorkspaceModel` 3714 and 4276, the trash door's `JournaledWrite.perform`). More than 20: the size guard holds.

## The design

A main-actor caller awaits `makeOffTheMainActor()`. It hands the step over whole (`StepHandedOver`) to a Foundation `Thread` of its own, which runs `make()` and answers through a checked continuation, exactly once (`resume()` or `resume(throwing:)`). The lock is asked for exactly as `make()` asks for it (the same kernel-queued `UndoLock` request, 2 s to begin and 10 s to finish live, a tenth in shadow). The caller's next effect still comes after the step, so each action keeps its order of effects. A thread rather than `Task.detached`, so a wait of up to 10 s never holds a thread of the cooperative pool. No GCD, no polling, no timed sleep.

The brief describes the continuation as answering the LOCK's grant, with the rest of `make()` on the main actor. That would mean an async copy of every door path (`perform`, `begin`, `finish`, `beginOps`, the shadow paths): far past this piece's size. Making the whole step on the thread is what Remove Course, Replace, Rename Course and Rename Folder already do (`Task.detached`). `JournaledStep` is `nonisolated` and stores no closures, so the compiler checks that `make()` touches nothing of the main actor. For the director: if the review wants only the lock off the main actor, that is a piece of its own.

HIG: "Undo and redo" (read live) says nothing about waiting. "Loading" (read live): "Let people do other things in your app or game while they wait for content to load." That is the line this follows. No interface change.

## For documentation 12

What Windows must do: no step's wait for the list's lock is ever on the UI thread. A UI-thread caller awaits the step, made on a thread of its own that waits for the lock exactly as before (2 s to begin, 10 s to finish live; a tenth in shadow). The step still finishes before the caller's next effect. No contract key added or changed; no Windows test turns red.

Rider C-L1, for the Windows copy of `UndoHeldByZip`: before an Undo or Redo unzips beside a place, it writes a small file beside the unzip folder, named like it with the role `unzip-owner` (`.<place>.plantoir-undo-<seq>-unzip-owner`). The file holds the process (`UndoProcess` JSON: host, pid, name, started). It is removed with the folder. Recovery removes an unzip folder only when that file is missing, cannot be read, or names a process the work leases' rule says is gone. The contract row "killed after the unzip, before the rename" is replayed with a gone process (a killed Undo); `contracts/` unchanged.

## Runs

- C-L1 tests first, 01:32: `testRecoveryLeavesAnUnzipALiveProcessIsUsing` red: `XCTAssertEqual failed: ("[]") is not equal to ("[".TST1O.plantoir-undo-1-unzip"]") - the live process's unzip is left as it is`.
- u7-11 tests first (cd at the tests-first commit: `makeOffTheMainActor` calls `make()` on the caller), 01:37, real build: live `("["refused", "probe"]") is not equal to ("["probe", "made"]")` (the window was held for the whole 2 s wait, then the step gave up), and `the step's change went in` and `one step on the list` failed; shadow `("["made", "probe"]") is not equal to ("["probe", "made"]")`.
- Green, 01:44, at the head's code: 17 of 17 classes, 341 tests, 0 failures (UndoMainActorNeverWaitsTests, UndoHeldByZipTests, UndoReplaceReferenceStepTests, UndoReplacementPairTests, UndoLaunchRecoveryTests, UndoWriterScanTests, UndoReadAheadTests, HowITeachTests, UndoActionStepsTests, DuplicateAsNextClassTests, AssistToolRunnerTests, PublishStoppedPartWayTests, JournaledStepTests, and the source readers of AssistToolRunner.swift: AssistSettingsFreshnessTests, DeployAsksAboutLaterClassesTests, UndoPreviewDatesStepTests, WorkingFolderReachTests).

## Must-fail lines

`windows-app/notes/899-u7-11-mustfail.json`, 5 rows, each `find` once at the head (checked by script): 1 the blocking form, 2 a continuation resumed twice, 3 the order of effects in `write_how_i_teach`, 4 and 5 rider C-L1. Rider A-L1 re-aims u7-7b lows row 5 (now the detached finish), and row 7 is re-aimed at `testReplaceWithoutARecordInShadowLeavesTheNewCourseWhole`. C-L2 has no row: nothing observable guards it but a 0.2 s wait (the review's own cost).

## Row 7 of u7-7b's lows

Badly aimed. The row swaps the two targets in `JournaledStep.makeWithoutARecord`'s target list, which is used only by the swap made with no record (shadow, with a list that cannot take the step). `UndoReplaceReferenceStepTests` runs live (`modeOverride = .live`), where the swap follows the record's ops (`UndoCheck`), so test 1 stayed green with the break in. Live, "neither course is left" is guarded by `testAStopAtEachMoveThenRecoveryLeavesOneWholeCourse` (u7-7b's row 6). The no-record path had no test: added `testReplaceWithoutARecordInShadowLeavesTheNewCourseWhole` (the list's lock held elsewhere, in shadow: no record, the new course whole at the place, nothing beside it), and the row now names it.

## Left for the next piece (u7-11b)

The synchronous main-actor callers, each to become `async` up to an `async` caller and to `await makeOffTheMainActor()`:
`AppSettings` 350; `AssistCurriculumMentions.apply` 415; `AssistPublishPlan.apply` 1659; `AssistToolRunner.makeTheRolloverStep` 5767; `ClassInsertionPlanner.apply` 483; `ClassesDatedLater.write` 175; `CourseConfiguration.writeAsOneStep` 1701; `CourseRestorer.restore` 309 and 395; `HowITeachPage.startOrFind` 219; `LinksChecklistOffer.write` 288; `LinksChecklistPublisher.publish` 537; `ObsidianFigureAddOns.install` 630; `PlaceholderClassPlanner.apply` 208; `PreviewSettingsStep.land` 327; `ReferenceShelfStore.change` 223, `startAgain` 752, `landAsOneStep` 889; `ScheduledDeploy.scheduleDeploy` 1565, `cancelAsAStep` 3334; `SectionAdder.addSection` 134; `SectionReDatePlanner.apply` 348; `SectionTimetable.applyRememberTimetable` 474; `SiteHealthRepair.landInOneStep` 591; `StartOfYearPlanner.apply` 924; `TodaysClassOnTheFrontPage` 140 and 322; `NewCourseCreator.land` 566; `CourseSettingsView.createFoldersOnDisk` 1599. And the doors taking the lock themselves: `UndoRestoreBackupStep` and `UndoRestoreSectionStep` (`beginOps`), `WholeCourseRestore`'s begin (another writer, `issue/899-u7-sweep26-fix`, is changing how its and `UndoRestoreBackupStep`'s refusals are told: merge that first), and the trash door in `WorkspaceModel` (3714, 4276). Then the scan the switch needs: a source test that no main-actor caller calls `make()`. The already-detached makes (`Task.detached { make() }`) could move to the new form so no wait holds a pool thread.

## Set aside

- Two readings at once both start a finish of the same `-gone` folder (A-L1): both delete a folder that is going anyway; at worst a false "could not be tidied yet" line. Reached by two windows over one folder; nothing lost.
- A process killed between writing the unzip owner file and its unzip, whose pid is reused by a live process with the same name and start time: impossible by the leases' rule (start time).

## Parked

None.

## For U7

The `undo.laterPieces.U7` sentence in `contracts/` still says U7 must settle the waits; left as it is (no `contracts/` change in a Mac-gate piece). The director's next contracts window can say u7-11 settled it.

## For the director

- The design runs the whole step on its own thread rather than only the lock wait (above). Say if the review wants the narrower form.
- Gates: Mac gate only (no `contracts/`).

## Self-check

1. One invariant plus the ruled rider; files: the brief's, the rider's, notes, documentation 09, a scan count. 2. Both tests-first commits compiled and were seen red (quoted). 3. Own classes only. 4. Rows written, every `find` unique, none run. 5. House style: no GCD, no map/filter/reduce/$0 in my lines; MARK sections in the new class. 6. Switch off, nothing offered, no interface change, no link code. 7. No contract row. 8. Set aside filled.
