# #1071 D6b (Mac line): D4b's and D6's review fixes, then a scheduled deploy's folder legs and build in its step

Started 02:34 on 2026-12-17, hard stop 04:34 (120 minutes). Branch `issue/1071-d6b-scheduled-folder-and-build` from `origin/day16/mac-line` c9430cac5.

## D4b review fixes (`UndoFolderDeploy`)

- MEDIUM 1: `exchange` copies each file to `.plantoir-exchange-<name>` beside the place it goes to (that place's own disk), then renames the destination's copy in, then the held place's (one atomic `rename` each, replacing); nothing is removed before its whole copy stands in its new place. A kill leaves either a side with spare copies, or the destination done and the held place's copy (or a duplicate) still to go in. `leftover` reads which (no writing); `verdict` judges as settled, so the menu never greys a cut-off move; `move` settles first, with one trail line naming the leg ("finishing a folder deploy's move that was cut off", no path). Seam `UndoFolderDeploy.stopsAt`. Tests on a small disk image the test makes and detaches (`hdiutil`), never the teacher's disks.
- L1: a lone `.DS_Store` is removed before `rmdir`. L2: Redo removes again, when empty, the folders of files the deploy removed (no test: `files(under:)` sees files only). L3: the director's scripts should know `1071-d4b2-mustfail.json` holds the folder half only.

## D6 review fixes

- MEDIUM 1: one `scheduleRan` line for every done Schedule Deploy step of the job (`takeOffTheScheduleThatRan`); test renamed `testEveryDoneSchedulingStepOfTheJobLeaves`; row 9 of `1071-d6-mustfail.json` rewritten for it.
- L1: `contracts/shared-rules.json` (`undo.deployStep.step`, `scheduledRun`): madeBy is the Schedule Deploy step's (sheet when gone), and every scheduling step of the job leaves. Text only; nothing for NamedGapLedger.
- L2: the run's `stamp` closure returns `UndoScheduledDeployRun.record`'s answer, which is now true on a step left part way only if the planned stamp is on the disk. L3 (a test running `runScheduled` with a fake script): not done.

## D6b

- The run names a held folder for each folder leg (`deployPlan(keepingFolderLegsIn:)`, `readAtTheRun`) and a report file for its build (`oneShotCommand(buildReportFile:)`); the wrapper written when the deploy is set names neither, so the byte-identical test is unchanged.
- `UndoScheduledDeployRun.record(folderLegs:buildReportFile:)`: a folder leg's op is `UndoDeployRecord.folderOp`, as an app deploy's; held folders no op names are removed; the build's report (its marker line in the job's log) lands last in the step through `PreviewSettingsStep.plan`, or its part is dropped with D3b's trail line. Console sentences and held activity lines: none in a run nobody watches.

## Runs

- d6b-5..8: UndoScheduledDeployRunStepTests 10 of 10, UndoDeployFolderAndFirstTests 10 of 10; 21 changed and related classes pass but `RealHomeTripwireTests.testOnlyTheSeamAsksForTheHomeFolder` (fails at the base: `UndoWebsiteHost.swift` 419, not touched here); UndoWriterScanTests after its list was updated.
- Tests written with the code, not seen RED (the seams did not exist at the base); the 10 rows stand for it.

## Must-fail rows

`windows-app/notes/1071-d6b-mustfail.json`, 10 rows, each `find` exactly once; not run here. Already broken at the base, not mine: rows 1 and 5 of `1071-d3a-mustfail.json`, rows 1 and 2 of `1071-d4b-mustfail.json` (code moved by D6).

## Not reached

Item 4 of `2026-12-17-u7-27-old-menu-undo-goes.md` and the Mac LOWs of `2026-12-17-sweep-int33.md`.

## Set aside (Round 30: the log line that would show each)

- A teacher's own file put at a `.plantoir-exchange-` name, or changes made in the destination after a cut-off move: read as not an exchange, so changed since (greyed). The trail's `undo or redo refused` line shows it.
- A file name within 19 bytes of the 255-byte limit: its copy cannot be made, the Undo is refused as could not write; the same line shows it.
- A course with two folder legs to the same folder is impossible (destinations never repeat a type), so one held folder per leg is enough.
