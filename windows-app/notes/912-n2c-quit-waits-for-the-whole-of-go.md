# #912 n2c: Quit waits for the whole of Go, the copy included (Mac)

Branch `issue/912-n2c-quit-waits-for-the-whole-of-go`, from `origin/issue/912-eve-b-quit-waits-for-the-assistants-start-of-year` abcb981f6, `origin/dev` 731944ff4 merged in first (f5aef0648; documentation 09 conflict, both sides kept). Round 7 Q8 (Russell, 2026-12-12): "Quit waits for the whole of Go, the copy included, asking nothing"; the "still saving a copy" question on Quit goes for Go and for the assistant's run.

## Invariant

A run of Get Ready for the Start of the Year (the sheet's Go, `StartOfYearPreparation.carryOut`, or the assistant's `prepare_for_start_of_year`) is counted from before its safety copy until its write and trail line are done; a quit during any of it waits and asks nothing. Its copy is not asked about (`CourseActivity.copiesAQuitAsksAbout`), every other copy still is.

## For documentation 12

Windows must: begin its `StartOfYearGoing` mark before the safety copy (not after), for the dialog's Go and (with eve-b's twin) for the assistant's write, ended on every way out, the copy failing included; and its close question must not name that copy (a copy of the same course while its start-of-year run is marked), while any other copy still asks. Contract: `shared-rules.json` → `quittingWhileWorkIsUnderWay.whatCountsAsUnderWay` gains one sentence saying so; no case, key or wording added or removed, so no Windows test turns red. No contract wording was used only by this question: "saving a copy of …" stays for the other copies.

## Other actions that still use the "saving a copy of …" question (left as they are)

Back Up Course (`CourseArchiver.backUpCourse` from the menus); the assistant's and the Section menu's own copies before any other change (`AssistToolRunner.savingACopy`); the archive before Remove Course or a whole-course restore (`CourseArchiver.archiveCourse`) and before a section is archived (`archivingSection`); a reference-course replace's backup (`ReferenceReplacer.replace`).

## HIG

Nothing a teacher sees is added; a question is removed. Alerts (read live for the question's removal): the rule followed is the standing one, no confirmation for what is waited for.

## Runs

- Tests-first f051fe563, RED (`StartOfYearTests`, 40 tests, 8 failures): `testGosRunIsCountedWhileItsCopyIsBeingSaved` ("Go's run was not counted while its copy was being saved"; "a quit during Go's copy would not wait"; "a quit during Go's copy would ask: saving a copy of ICS3U"; "saving 2 copies" for the other course), `testTheAssistantsRunIsCountedWhileItsCopyIsBeingSaved` (the same four for the assistant). `testAGoWhoseCopyFailedLeavesNoRunToWaitFor` is a guard, green on both.
- eve-b's `testTheAssistantsRunIsNotCountedWhileItsCopyIsBeingSaved` pinned the old copy-time question and is replaced by the assistant's test above (round 7 Q8 reverses it); eve-b's must-fail row 3 aims at that retired test.
- Head: 7 classes (StartOfYearTests, AssistSettingsFreshnessTests, BackupTests, DeployAsksAboutLaterClassesTests, UndoPreviewDatesStepTests, WorkingFolderReachTests, AssistBackupOffTheMainActorTests), 124 of 124.

## Must-fail lines

`windows-app/notes/912-n2c-mustfail.json`.

## Set aside

- A teacher's own Back Up Course of the same course started while its start-of-year run is under way would not be asked about at quit, and is not waited for (the menus grey Back Up while the course is busy, so only a second window racing the Go could reach it); it would be cut short with nothing kept, as Quit Anyway did before.

## Parked

None.

## For the director

contracts/ touched (one sentence in `quittingWhileWorkIsUnderWay.whatCountsAsUnderWay`, no case or key): both gates. No `scripts/`: no Windows pre-check. eve-b's must-fail rows 1, 2 and 4 now aim at moved code (the begin and its `defer` take a record and sit before the copy); row 3's test is retired. This branch carries eve-b's commits, so it can replace eve-b at the merge.

## Self-check

1. One invariant; files: `AssistToolRunner.swift`, `CourseActivity.swift`, `QuitConfirmation.swift`, `StartOfYearPreparation.swift`, `StartOfYearTests.swift`, documentation 09, the contract sentence, these notes and the JSON.
2. Tests-first commit compiles and was seen red (above).
3. Own classes and source-text readers only, once green; no gate, suite or UI class.
4. Must-fail rows in the JSON (4), every `find` once; none run.
5. House style grep empty; MARK sections kept; `StartOfYearRunRecord` is a plain struct inside `CourseActivity`.
6. No interim state, no link code; the only change a teacher sees is a question no longer asked.
7. No undo contract rows touched.
8. Set aside filled.
