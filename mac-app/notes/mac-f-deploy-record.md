# Mac F: deploy record (#1099, #1098)

Started 08:47 on 2026-12-18. Hard stop 10:47. Tests on this Mac finished by 09:25.

## #1099: a run could finish before its last line was read

- Confirmed by test. The 200-run loop (`ScriptRunnerLastLineTests.testTheMarkerPrintedLastIsCollectedOnEveryRun`) never failed on this Mac before the fix (0 of 200). The order was found by reading and proved with a test-build seam, `ScriptRunner.beforeEachOutputReadForTests` (a `Mutex`-held hook run on the reading thread before each read; nil outside a test): holding the reader past the exit, both held-back tests failed before the fix (marker `[]`, console empty) and pass after.
- Fix: `PseudoTerminalReader` (PseudoTerminal.swift). The exit no longer queues `finishRun` directly: the termination handler first reads, under the same lock as the readability handler, everything the script wrote before it exited (already in the pseudo-terminal, since a write completes before the process can exit), non-blocking until nothing is waiting, then queues the finish. The handler reads nothing once that last read is made. No sleep, no drain-for-N, no GCD.
- "To its end" is the end of what the script wrote, not an end of file on the pty: the app keeps the slave side, and anything the script left running (a preview server, a helper) keeps the terminal open, so waiting for EOF could hang a run for ever.
- Every `ScriptRunner` caller gets it (deploy, build, preview, setup; the console's last sentence: `testTheLastSentenceReachesTheConsoleWhenTheReaderIsHeldBack`).
- Other places the app reads a child's output: `PreviewStopper` and `DeployTokenPanel` read the pipe to its end inside the termination handler (ordered: read, then finish); `UndoWebsiteHost`'s stand-in waits for both exit and end of file (`UndoStandInRun`); `BuilderWarmUp` writes to a log file and reads it after the exit. None has this race.
- `UndoDeployWebHostTests.testRedoDeployMakesTheDeploysVersionLiveAgain` now asserts the head step holds the website op before the Undo.
- Windows (read only): `ReadLoop` reads to end of stream and only then posts `FinishRunNumber`, which is ordered; but `ExitWatch` closes the pty and then `readerThread.Join(3000)` before posting its own finish, so a reader slower than three seconds after the exit would lose the last line the same way. A timed join, not a dependency. For the director (a Windows issue).

## #1098: a folder deploy recorded the folder one level too high

- Confirmed by test (`UndoDeployRealFolderLegTests`, the repository's `deploy.sh` folder leg into a folder the test makes, no website, no network): before the fix `destination` was the chosen folder, `written` was empty, every added path was missing from it, and Undo left the deploy's pages in place.
- Fix: `UndoDeployRecord.folderOp` takes the section and records `<chosen folder>/section<N>` through `DeployedFolderOffer.sectionFolderPath` (the contract-tested resolution of `deploy.sh`'s TARGET_DIR: relative from the working folder, one trailing slash dropped). The contract's meaning holds: file-formats.json `folderDeploy.destination` is "the folder the deploy copied the website into". Both callers (app deploy, scheduled run) pass it. D4b's put-back (`UndoFolderDeploy`), the greyed and changed-since verdicts (`UndoCheck`, `UndoDeployStep.folderShapeIsKnown`) all read `op.destination`, so they read the same folder; the real-leg Undo/Redo test proves the put-back.
- Stand-ins now copy into `section<N>` as `deploy.sh` does (`UndoDeployFolderAndFirstTests`, `UndoDeployStepTests`, `UndoScheduledDeployRunStepTests`).
- Order: an app deploy and a scheduled run record every website op before any folder op (shared-rules.json undo.deployStep.step), tests `testAFolderLegListedFirstStillRecordsTheWebsiteOpFirst` and `testAFolderLegThatRanFirstStillRecordsTheWebsiteOpFirst`.
- No contract line is untrue; `contracts/` unchanged. Nothing under `windows-app/` changed.

## Set aside

1. A relative deploy-folder setting puts the destination inside the working folder, which the contract forbids for `folderDeploy`; recorded as before (resolved, now with section<N>). Trail line: none new.
2. A chunk of output split inside a multi-byte character between two reads is decoded per chunk (as before the fix); a stray replacement character in the console. Trail line: none.
3. `PreviewStopper` and `DeployTokenPanel` read a pipe only after the exit; output larger than a pipe holds would stop the child before it exits (unchanged, older). Trail line: none.

## Questions

None.

## Runs (this Mac, before 09:25)

- 76 covering classes (every test class naming ScriptRunner, deployReplacedLines, folderOp, UndoDeployRecord or MultiDestinationDeployRunner; every deploy and Undo Deploy class; UndoLaunchRecoveryTests, PublishStoppedPartWayTests; DataRaceOptOutTripwireTests) plus UndoDeployRealFolderLegTests, on d1ee478b9: 993 tests, 0 failures, 29 skipped (the integration and real-host classes' own skips). Log: scratchpad wideall.log.
- UndoScheduledDeployRunStepTests again with its new order test: 11, 0 failures.
- The scheduled-run order test was written after the fix and has not been seen failing (its must-fail row 5 would show it).
