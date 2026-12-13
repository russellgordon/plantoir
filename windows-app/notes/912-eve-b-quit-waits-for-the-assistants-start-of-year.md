# #912 eve-b: Quit waits for the assistant's start-of-year run (Mac)

Branch `issue/912-eve-b-quit-waits-for-the-assistants-start-of-year`, from `origin/dev` 4a1ba8f16. Tests-first commit 642512ded.

Invariant: Quit waits for the assistant's start-of-year run exactly as it waits for the sheet's Go (morning round 17 Q4, "Yes, Quit waits"; settled in `2026-12-12-2100-QUESTIONS.md`, "Settled already").

## Premise check

Confirmed at 4a1ba8f16: `AssistToolRunner.prepareForStartOfYear` saves its own copy through `savingACopy` and writes through `StartOfYearPlanner.apply` without `carryOut`, so pm-7's `beginStartOfYearRun` never ran for it. pm-7's mechanism is reused unchanged: the run registers after its copy is saved and ends by `defer`.

## For PROGRESS

#912 eve-b (Mac): a quit that goes ahead while the assistant (the window or an outside assistant) is getting a section ready for the start of the year waits for it to finish, then quits; nothing is asked or shown. During the assistant's copy the quit asks about the copy, as during Go's.

## For documentation 12

- Windows today: only the dialog's Go is marked (`StartOfYearDialog.cs` → `StartOfYearGoing.Begin()`); the assistant's start-of-year write is not, so closing Plantoir while the assistant writes does not wait. Not changed here.
- What Windows must do: mark the assistant's start-of-year write with the same `StartOfYearGoing` mark, from the moment its own safety copy is saved until it returns on any path (refused after the copy included), so the close waits for it exactly as for Go.
- No contract key added or changed; no ledger row.

## Runs

- Red at 642512ded, `StartOfYearTests` (37 tests, 3 failures):
  - `StartOfYearTests.swift:863: testAQuitDuringTheAssistantsRunDecidesToWait : XCTAssertTrue failed - the quit does not wait for the assistant`
  - `StartOfYearTests.swift:898: testAQuitDuringTheAssistantsRunWaitsUntilItHasFinished : XCTAssertEqual failed: ("0") is not equal to ("1") - the quit is not waiting for the assistant`
  - `StartOfYearTests.swift:902: ... ("Optional(...PageVisibilityAnswer.visible)") is not equal to (...hidden) - the quit went on before the assistant had written`
- Head: `StartOfYearTests`, `AssistBackupOffTheMainActorTests`, and the source-text readers of `AssistToolRunner.swift` (`AssistSettingsFreshnessTests`, `DeployAsksAboutLaterClassesTests`, `UndoPreviewDatesStepTests`, `WorkingFolderReachTests`): 92 of 92, 6 classes.
- Review M1 fix: the run now ends once the write and its trail line are done (`carryingOutTheStartOfYear`, its own `defer`), before `bringThePreviewUpToDate`, as Go's span ends before its preview. Red at b3d741c8e: `testAQuitDoesNotWaitForTheAssistantsPreviewRebuild : XCTAssertFalse failed - a quit would wait for the assistant's preview rebuild` (rebuild held through the stub `siteWork`). Head: same 6 classes, 93 of 93. Must-fail row 4 added.

## Must-fail lines

`windows-app/notes/912-eve-b-mustfail.json`, 3 rows (the run not registered; the ending `defer` removed; the run registered before the copy). Every `find` checked unique by script. None run by the writer.

## Set aside

- An outside assistant calls `prepare_for_start_of_year` in the instant after a quit has gone ahead but before its wait begins: the run could begin writing after the quit decided not to wait (the same case pm-7 set aside for Go).

## Parked

None.

## For the director

No `contracts/`, no `scripts/`: Mac gate only, no Windows pre-check. One production hook added: `AssistToolRunner.whenTheStartOfYearCopyIsSaved`, default does nothing; tests hold the run there.

## Self-check

1. One invariant; files: `AssistToolRunner.swift`, `StartOfYearTests.swift`, documentation 09, these notes and the JSON.
2. Tests-first commit compiles and was seen red (above).
3. Own classes and source readers only, green once; no gate, suite or UI class.
4. Must-fail rows in the JSON, every `find` unique; none run.
5. House style grep empty; MARK sections in the new test helper type.
6. No interim state, no link code, nothing a teacher sees changes.
7. No contract rows touched.
8. Set aside filled.
