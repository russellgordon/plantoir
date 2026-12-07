# 873-4b: the next reading settles what this computer's unfinished restore left, before the courses are listed (#873, the mac's #909), 2026-12-07

Branch `issue/873-4b-the-next-reading-puts-it-back`, stacked on `issue/873-4a-the-settle-rule` at 92e5b19fc. Tests first: 886780cfc. Code: 8182197ea; fixes 3e7f03e46 (the neither-end row's fixture) and 08fe51273 (the contract test's said keys, the writer scan's entry).

## For PROGRESS

- Built: `RestoreSettle` in `Plantoir.Core/Models/RestoreSettle.cs`. `FactsOf` reads one staging folder's facts from the disk (the record; a record that does not read is left alone; owner alive by `WorkLease.ReadBody` and `OwnerIsAlive`, kind `restore`; written here by `ThisComputer.Id`; age from `writtenAt` or the folder's last change; only an unpack; an original at neither end). `Settle(courses)` decides each folder with 4a's `RestoreSettleRule.Decide` and acts: remove; put back through the engine's `RestoreSwap.WayBack` (newcomers kept with `KeepNewcomers`, the course locked again with `LockAgainIfKeptForReference`, a blocked way back written `stopped` and kept with `KeepTheSetAside`); keep this computer's record with `KeepTheSetAside`; keep a no-record folder whole with `MoveToTheBackupsFolder` as `Files a restore set aside <stamp>` (`courses\_backups\` when no course can be told). `Sentence` makes the sentence by key.
- `RestoreWholeCourseWording.DidNotFinish`, `DidNotFinishFromArchived`, `SetAsideFilesKept`.
- `WorkspaceViewModel.Reload` keeps what was said in `UnfinishedRestoresSaid` for 873-9.
- `RestoreSwap.NewcomersName`, `InsideTheWorkingFolder` and `ItemExists` are internal now (were private).
- Ledger: `didNotFinish`, `didNotFinishFromArchived`, `setAsideFilesKept` out; `didNotFinishTitle` moved to `Reason873Shown`; `Reason873Settle` now names only 873-5 (with 4c, 4d); `Reason873`'s "settles nothing (873-4)" clause rewritten.

## Where the settle sits in Reload, and why

Between `Workspace.Classify` and `Workspace.DiscoverCourses`, inside the branch where the courses folder exists: a course put back as it was is then in the list (the mac's `WorkspaceModel.swift` 2213 to 2245; `recoveryWhy`). `plantoir-mcp.exe` runs no `Reload`, so the outside assistant's server never settles.

## For 873-5

Another computer's record decided `keep` is returned from without moving (`SettleOne`'s default branch), as is `finish` (873-4c). The claim is not taken: `ClaimedByALiveSettler` is always false here.

## For documentation 12

Windows settles an unfinished restore at each reading of the working folder, before the listing: `RestoreSettle.Settle` reads each staging folder's facts, `RestoreSettleRule.Decide` judges, and the engine's own way back and keeps act.
The sentences are kept in `WorkspaceViewModel.UnfinishedRestoresSaid`; 873-9 shows them.

## Red lines (tests first)

886780cfc, VM A: app build succeeded; `RestoreSettleTests` 15 of 15 failed (the stubs throw; the source fact finds no settle in `Reload`).

## Runs (VM A, once each)

App build x64 at 8182197ea: Build succeeded. At 3e7f03e46: `RestoreRecordTests` 11 of 11, `ReferenceLockTests` 11 of 11, `NamedGapLedgerTests` 8 of 8. At 08fe51273: `RestoreSettleTests` 15 of 15, `RestoreWholeCourseContractTests` 89 of 89, `UndoWriterScanTests` 5 of 5, `UndoOpKindsContractTests` 78 of 78. 217 of 217.

## Contract cases now run

`settleCases` 1, 2, 4, 5, 7 (by row in `EverySettleCaseThisPieceOwns`; 3, 9, 10, 12 are 873-4c's, 11 and 13 873-4d's, 6 and 8 873-5's, listed in a comment); `wording.didNotFinish`, `didNotFinishFromArchived`, `setAsideFilesKept`.

## Must-fail lines

`vm-tools/guest/873-4b-mustfail.json`, seven rows, each `old` ASCII and once at 08fe51273 (checked by script). Not run by the writer.

1. Settle moved after `DiscoverCourses`: `TheSettleComesBeforeTheCoursesAreListed`.
2. Owner always alive: `EverySettleCaseThisPieceOwns` row 1 (and 2, 4) left.
3. Newcomers deleted instead of kept: row 4 (no `newcomersKept`).
4. Neither-end fact false: row 5 put back instead of kept.
5. No-record folder deleted: row 7 (nothing settled, nothing said).
6. Lock not put back: `AReferenceCoursePutBackIsLockedAgain`.
7. `From == "archived"` never matched: `ARecordFromArchivedSaysDidNotFinishFromArchived`.

## For the clerk

`win-proof.sh vma 873-4b 08fe51273 RestoreSettleTests,RestoreWholeCourseContractTests,RestoreRecordTests,ReferenceLockTests,NamedGapLedgerTests,UndoWriterScanTests,UndoOpKindsContractTests --red 886780cfc --red-classes RestoreSettleTests --mustfail guest/873-4b-mustfail.json`

## Parked questions

- A settle that throws part way (a disk error) leaves that folder as found and goes on, and the reading lists the courses anyway; is silence right there? A teacher reaches it only with a disk that fails during the reading after a crash.

## Self-check

1. One invariant; no claim, done record, items written into the backup, kill row, refusal, trail line or showing touched.
2. One function reads the facts (`FactsOf`); one rule decides (4a's); the way back is the engine's `WayBack`; one function makes the sentences (`Sentence`).
3. Every case and sentence read from the contract by row or key; the ledger is true (three keys out, the title moved, two reasons rewritten).
4. Nothing that may hold an original is removed: the neither-end row (5) and the no-record row (7) prove the keeps; a blocked way back writes `stopped` and keeps.
5. The tests-first commit 886780cfc compiled in VM A; red: all 15 `RestoreSettleTests`.
6. Every must-fail `old` is ASCII and occurs exactly once at the head (script).
7. No run left going; only VM A's lock, mine, taken and released; VM A parked.
