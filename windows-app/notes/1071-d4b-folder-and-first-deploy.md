# #1071 D4b (Mac line): D4a's review fixed; D4b itself cut

Started 01:43 on 2026-12-17, hard stop 03:53 (130 minutes). Branch `issue/1071-d4b-folder-and-first-deploy` from `origin/day16/mac-line` 730c49043 (holds D4a).
Tests first: b1a237ed3 (compiling, seen RED at label d4b-fix-red: 4 of the new tests failing), then the MEDIUM 2 test rewritten to watch every host reading (its first form passed at head, because the plan's first reading came before the lock).

## Step 1: the fixes of D4a's review

- MEDIUM 1: `UndoWebsiteRecovery` (in `UndoWebsiteHost.swift`). The app sets the real host at launch (`AppDelegate`, never under the test host). After the launch's recovery of each list, a folder opening's recovery, and each action's recovery (`JournaledWrite.performAndRederive`), `startSettling` looks for a step in flight whose process is gone that sets a website, and settles it by the same recovery (`UndoRecoveryLeases.recoverHolding` with `UndoMovePlaces`). A step cut off part way through its swap is set back whole, as any such step is: the website goes back to the deploy's version, the step is on the Undo side again, and Undo Deploy is offered (test `testAnUndoCutOffAfterTheWebsiteIsSettledByTheNextLaunch`). This runs in a detached task that nothing awaits: the launch, the first window and every reading go on without it. A host that cannot be reached leaves the step in flight; the next launch, opening or change tries again. One run per list at a time.
- MEDIUM 2: `UndoMovePlaces.readAhead` reads each website's live version (async, `URLSession.data(for:)`) in `UndoLeaseTaking.move` after the step's lease is taken and before the list's lock; the plan and the swap read those readings (`UndoWebsiteReadAheadHost`), and a roll-back notes what it made live. Inside the lock only the roll-back POST reaches the host. Every request is capped at 10 seconds on its whole time (`timeoutIntervalForResource`). Keychain tokens are asked once per move (`UndoWebsiteSecrets`). Recovery of a cut-off step still reads the host inside the lock (nothing was read ahead); it is rare and under the same cap.
- L1: the readings no longer block a thread. The roll-back, made inside the lock, still waits on an `NSCondition`, capped at 10 seconds; making it async needs the swap to be async. Partly fixed.
- L2: an ephemeral session with no cache, and `reloadIgnoringLocalAndRemoteCacheData` on every request.
- L3: `EditUndoMessage`'s doc comment is back on it; `EditUndoWebsiteWords` has its MARK.
- L4: the comment at the website legs' order says why they are reversed.
- Round 27 number 8: with the reading outside the lock, a change made while the host is slow goes ahead at once. If it adds a step to the same list, the Undo then finds its step is no longer the newest and answers that another change is under way (the menu is read again). That is the existing named-step rule (u7-14c), not new behaviour.

## Step 2: D4b, cut

Not started, so nothing of it is on the branch. The budget went on the fixes. What the next writer needs:
- The `folderDeploy` op is recorded by D3a (`UndoDeployRecord.folderOp`): `destination`, `keptIn` (held place), `keptFiles` (original hashes), `written` (the deploy's hashes, kept and added files), `added` (files, then folders deepest first). `UndoOpKinds` line about 1464 answers `.cannotTell` for it; `UndoCheck.plan` needs a branch like the website one, and the swap a change of its own (a set of renames between the destination and `keptIn`, reversible).
- A first deploy (`before` null) is refused as `notReadable` in `UndoCheck.plan` (the website branch). The one page goes through `deploy.py` as the brief says.
- u7-26 is changing `MultiDestinationDeployRunner.swift`; D4b's folder leg does not need those lines (it reads the op D3a already writes).

## Runs

- d4b-fix-red: UndoDeployWebHostTests, 4 failing of 19 at b1a237ed3.
- d4b-fix-3: 13 of 14 classes passed (UndoDeployStepTests, SectionDetailStructureTests, UndoWriterScanTests, UndoRenameFolderStepTests, UndoNothingStartsWhileUndoingTests, AppUpdatesStartTests, UndoLaunchRecoveryTests, UndoSettingsStepTests, PreviewBuildRecordTests, ToolchainFingerprintTests, EditUndoCommandsTests, UndoMenuAnswerTests, UndoJournalCoreTests); UndoDeployWebHostTests failed because the reading ran on the main actor (fixed: `readAhead` is `@concurrent`), and one test expected the cut-off Undo to be finished when recovery sets it back.
- d4b-fix-4: UndoDeployWebHostTests 19 of 19.

## Must-fail rows

`windows-app/notes/1071-d4b-mustfail.json`, 6 rows (the fixes only; D4b's rows belong to the piece that builds it), each `find` exactly once; not run here.

## Windows

No contract change; nothing in NamedGapLedger. Windows copies the recovery-through-the-host and the reading before the lock when it reaches D4a.

## Parked for Russell

- none.

## Set aside (Round 30: the log line that would show each)

- The website changes between the reading made before the lock and the roll-back. The roll-back goes ahead over that change. No line shows it.
- A cut-off Undo Deploy whose host stays out of reach for a long time: Undo for that folder stays greyed until a launch, opening or change finds the host. The trail's `undo or redo refused` lines show the greyed answers; no line names the waiting step.

# D4b2 (second writer): started 01:59 on 2026-12-17, hard stop 03:59 (120 minutes)

Branch `issue/1071-d4b2-folder-and-first-deploy` from `origin/day16/mac-line` a3035b0fe. Folder half first, then the first-deploy half.

Tests first: 5a94b9bff (`UndoDeployFolderAndFirstTests`, compiling, seen RED at label d4b2-red: 5 of 7 failing; the record test and the not-connected test passed, the latter because the op was then always cannotTell).

## The folder half: built

- `UndoFolderDeploy` (new, `Models/Undo/UndoFolderDeploy.swift`): each file the op names (kept and written) has two places, the destination and `keptIn`, and two sides. Undo exchanges each file from the deploy's side to the earlier side (the deploy's file goes into `keptIn`, so Redo has it; the replaced or removed file comes back), then removes the folders in `added` deepest first by `rmdir` when empty; Redo exchanges back. Judged file by file: a file on neither side is a change since; a destination folder not there at all (its disk not connected) is cannotTell, never a change since, the list kept (ruling 10). Moves across disks copy then remove (`FileManager.moveItem`). No network: the fake host's call list is empty in every test.
- `UndoCheck.plan`: a `folderDeploy` branch; its targets go after the web hosts' legs, before the course's changes. `UndoSwapChange.folderDeploy` judged again just before it moves; a refusal later in the swap moves it back. `UndoOpKinds` state reads it.
- Changed since: Plantoir knows before the command is chosen, so the menu's own judging (`UndoMenuReading.judge`, the plan) greys Undo Deploy, as for any step changed since (`grey-out-before-refusing`). Chosen in the moment after the reading, the move refuses it as changed since and clears the list (alert 1). The brief's "alert 1" for this case is therefore only reached in that moment; tests assert both.
- `UndoWriterScanTests`: the new file's 7 writing calls listed as a door.

## The first-deploy half: cut

Not started. What it needs, found: `scripts/deploy.py` has no way to upload a given folder (it builds the section's site), so "through the same deploy path" needs a new toolchain mode (a flag such as `--one-page <folder>` that skips the build and uploads that folder to the section's recorded site, printing its `PLANTOIR_DEPLOY_REPLACED:` line), which owes `verify.sh` and a contract case; then the Undo writes `stoodIn` in its `undone` line (contract `undo.deployStep.websiteOp`), `UndoCheck.websiteVerdict` passes it (both calls pass `stoodIn: nil` today), and the plan's `valueBefore == .null` refusal goes.

## Must-fail rows

`windows-app/notes/1071-d4b2-mustfail.json`, 5 rows, each `find` exactly once in `UndoFolderDeploy.swift`; not run here.

## Windows

No contract change; nothing in NamedGapLedger. Windows copies `UndoFolderDeploy` when it reaches D4b.

## Parked for Russell

- none.

## Set aside (Round 30: the log line that would show each)

- The app stops in the middle of one file's exchange: that file sits under `.plantoir-exchange-<name>` beside its place and the folder leg reads as changed since (Undo greyed). The trail's `undo or redo refused` line shows the greyed answer; no line names the file.
- `keptIn` reached through a link to outside the working folder: not checked beyond `isInTheHeldPlace`. No line shows it.

## Runs (D4b2)

- d4b2-1: 7 of 8 classes passed (UndoDeployStepTests, UndoDeployWebHostTests, UndoWriterScanTests, UndoWebsiteOpFormatTests, UndoNothingStartsWhileUndoingTests, UndoLaunchRecoveryTests, UndoMenuAnswerTests); the new class failed its two changed-since tests, which expected alert 1 where the menu greys (tests changed to assert the greyed answer and the refusal when chosen anyway).
- d4b2-2: UndoDeployFolderAndFirstTests 7 of 7.
