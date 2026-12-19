# #1071 D4a1 (Windows): Undo Deploy and Redo Deploy put a deploy's folder back

Writer, 2026-12-18. Started 20:17, hard stop 22:07. Base D3a2's head with its fix round, c146e6e90
(holds D3a1). Brief: `vm-tools/briefs/2026-12-18-eve-win-D4a-undo-deploy-puts-a-folder-back.md`, D4a1.
Tests first: 59fa132f2.

## What landed
- `Plantoir.Core/Undo/UndoFolderDeploy.cs` (new), the mac's `UndoFolderDeploy.swift` folder half:
  `FilePaths`, `Side`, `HoldingAt`, `KeptPlace`, `StateOf`, `VerdictOf`, `CopyPlace`
  (`.plantoir-exchange-<name>` beside the target), `Move`, `Exchange`, the empty-folder removals.
  `Exchange` copies each file beside the place it goes to, on that place's own disk; only when both
  copies stand is each renamed in (`File.Move(..., overwrite: true)`), the destination first. Nothing
  is removed before its whole copy stands. A file Windows will not let be read (sharing or lock
  violation) is its own holding, `InUse`, never "changed since".
- Where the bytes are (the brief's "check, do not assume"): never in the blob store. The held place
  (`keptIn`) holds whichever side is not in the destination: before an Undo the replaced files, after
  it the deploy's own files, exchanged back by Redo (the mac's design). So an added file removed by
  Undo is first copied into the held place, and nothing needs a held copy of its own.
- `UndoCheck.WholeStateOf`: `folderDeploy` reads `UndoFolderDeploy.StateOf` (was cannot tell).
- `UndoCheck.Plan`: a folder op is judged on its own (the mac's 365): changed since joins the pages in
  the way by the deploy's folder (clears the list, the ordinary "has been changed since then" alert
  naming the folder, as the mac does: its plan appends the destination to `inTheWay`); the
  destination not there is cannot tell (list kept); a file in use is `PlanResult.DeployFolderFileInUse`;
  a move goes to `Ready.Folders` (op order either way).
- `UndoDoor.TargetsOf`: websites, then folders, then the rest. A folder that fails sets the websites
  back by the swap's existing reverse; its own files are moved back inside `Move`.
- `UndoSwap`: `UndoSwapChange.FolderMove` judged once more then moved; its reverse moves it the other
  way; never "leading out" (the destination is outside the working folder by design). Failure:
  sharing or lock violation is in use; access denied on a file not read-only is in use (Round 39's
  rule, holder asked); anything else could not write (disk full flagged). `UndoRefusal.DeployFolder`
  carries the folder; `Path` is the failing file's full path (asked of the Restart Manager as is).
- `EditUndoWording`: four constants, Round 40 number 2 letter for letter, named for the keys a later
  both-platform piece will add (`editUndoDeployWebsiteFileInUseByAProgram`,
  `editRedoDeployWebsiteFileInUseByAProgram`, `editUndoDeployWebsiteFileInUseByAnotherProgram`,
  `editRedoDeployWebsiteFileInUseByAnotherProgram`). NOT in `contracts/`: every Windows-only
  `undo.wording` key is also listed in the mac's `UndoSweepFindingsTests.swift` 336-342
  (`saidOnlyOnWindows`), so a contract key here would fail the mac's test unless the mac changes too.
  `DeployFolderWords`: shown in use, Round 40; full disk, `UndoDiskFull`; otherwise Round 33 number 1
  naming the deploy's folder ("“site” could not be changed." / "Wait a moment, then choose Edit >
  Undo again."). Trail reason: "could not write <file> in a folder deploy's folder" (the mac's words).
- `UndoSeams.FolderExchangeStopsAfterTheCopies`: a test seam between the copies and the renames
  (default: none). D4a2 builds the cut-off settling on it.
- `NamedGapLedger.cs` comment: folderDeploy is read and moved since D4a1. No row let go or added.

## Not done (D4a2)
- A move cut off part way (leftover `.plantoir-exchange-` copies) is not settled; a leftover reads as
  changed since. D4a2's.

- `UndoRecovery.RootOf`: a step whose only op is a folder deploy reaches its working folder (its held
  place is there, though the op names no course path); before, its root was "" and the plan unreadable.
- A copy of the move's own that took a read-only file's attribute is removed (its attribute cleared
  first), so a refused move leaves no `.plantoir-exchange-` copy behind.
- `UndoWriterScanTests`: `UndoFolderDeploy.cs` added, 11.

## Tests
`UndoDeployFolderTests` (11, new; the brief's eleven names). In-use by a file opened with
`FileShare.None` (caught at the check: a file another program will not let be read); the holder seam
is `FileHolders` passed to `WhatToSay`, as `EditUndoInUseByAProgramTests` does. Not writable: a
read-only destination file (Windows' form of the mac's 0555 folder). The cut between copies and
renames: `UndoSeams.FolderExchangeStopsAfterTheCopies` looks at both places there.

## Runs (vmb)
- RED at 59fa132f2: the class did not build (`UndoSeams.FolderExchangeStopsAfterTheCopies`).
- `wd4a1-w4` at 6a0199f78: UndoDeployFolderTests, UndoDeployFolderLegStepTests, UndoDeployWebHostTests,
  EditUndoInUseByAProgramTests, EditUndoTheWordsOfRound33Tests, UndoWordingHeldHereTests,
  UndoCheckContractTests, UndoWriterScanTests, NamedGapLedgerTests: 387 passed, 1 skipped
  (pre-existing), of 388.
- Must-fail rows: `vm-tools/guest/1071-wd4a1-mustfail.json`, 8, each `old` found once at the head.

## Set aside (very unlikely)
- A teacher's destination file marked read-only, kept and put back by Undo with its attribute: a
  later Redo onto it is refused as could not be changed; the trail's "undo or redo refused" line
  ("could not write ... in a folder deploy's folder").
