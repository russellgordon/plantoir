# #899 u7-11b-1: the assistant runner's seven step makers await the Undo list (Mac)

Started 03:04 on 2026-12-16; hard stop 04:14 (brief: 70 minutes). Branch `issue/899-u7-11b1-planners-await` from u7-12b's head (823ce6874), worktree `wt-899-u7-18`.

## What changed

Each of the seven is now `async` and awaits `JournaledStep.makeOffTheMainActor()` where it called `make()`, with nothing moved before or after it: `ClassInsertionPlanner.apply`, `SectionReDatePlanner.apply`, `StartOfYearPlanner.apply`, `PlaceholderClassPlanner.apply`, `AssistCurriculumMentions.apply`, `AssistPublishPlanner.apply` (`AssistPublishPlan.swift`), `AssistToolRunner.makeTheRolloverStep`. Their callers already ran in `async` functions (the runner's tools, `StartOfYearPreparation` 235) and now `try await`; the tests that called them became `async`. Order of effects, answers and trail lines unchanged: the only new thing is the suspension at the step, and each caller already had awaits on both sides.

- LOW 1: `makeOffTheMainActor`'s doc says which main-actor callers still use `make()` until u7-11b is in.
- LOW 2: u7-11's must-fail row 3 now moves `history.record` (and the read-back it records) before the awaited make in `writeHowITeach`, aimed at `HowITeachTests.testUndoTakesBackTheWriteAndNeverTouchesAPreview` by reading.
- u7-11's row 2 rewritten: the double resume trapped (`SWIFT TASK CONTINUATION MISUSE`, a crash the proof read as BUILD-FAILED), so the row now resumes before the step is made; it builds and breaks "resumed once, after the step".

## Runs

- Tests first (9ab99b4a5), RED in a real build: `ClassPlanningTests.testAddingAndMakingRoomAnswerTheWindowWhileTheListIsBusy` (`["made", "probe"]` is not `["probe", "made"]`, for Add Classes and for Make Room), `StartOfYearTests.testGettingReadyAnswersTheWindowWhileTheListIsBusy` (the same), `UndoMainActorNeverWaitsTests.testTheRunnersSevenStepMakersAwaitTheList` (all seven listed as waiting).
- Head: 24 of 24 classes, 477 tests, 0 failures (the planners' own classes, AssistToolRunnerTests, HowITeachTests, the runner's tool classes, and every source reader of a changed file).
- The probe (`UndoMainActorNeverWaitsTests.whileTheLockIsHeld`) holds the list's lock as another process does, waits for the step to begin waiting (`UndoLock.aWaitBegins`), schedules a main-actor probe, then lets go. Re-dating, the curriculum mentions, publishing pages and the rollover have no cheap fixture of their own: the source table holds all seven.

## Must-fail lines

`windows-app/notes/899-u7-11b1-mustfail.json`, 5 rows, each `find` exactly once (checked by script); u7-11's rows 2 and 3 rewritten. None run by the writer.

## Gates owed

Mac gate only (no `contracts/`, no interface).

## Set aside

None.
