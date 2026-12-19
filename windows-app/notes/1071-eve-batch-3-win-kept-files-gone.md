# #1071 eve batch 3 (Windows): a step whose kept files are gone says so

Started 01:10 on 2026-12-19, hard stop 02:40 (90 minutes). Base a9e1eae10 (`origin/base/eve-batch-on-dev`). Brief `vm-tools/briefs/2026-12-18-eve-batch-3-win-a-step-whose-kept-files-are-gone-says-so.md`.

## The invariant
Every Undo or Redo refused `ContentMissing` says `editUndoKeptFilesDeleted` / `editRedoKeptFilesDeleted` (Round 39 number 7), with the item's action for `{action}` ("this change", `SettingsChangeAction`, for a Settings change), whatever file the refusal names or if it names none. No other refusal's words change.

## What changed
- `EditUndoWording.UndoKeptFilesDeleted` / `RedoKeptFilesDeleted`, each `<summary>` naming its key.
- `WhatToSay`: `ContentMissing` answers first, after "not the named step" and before the website leg, the folder deploy, the in-use and the file routing and the `judged.Name` test, so a page, a file of Plantoir's own, a website leg, no path and a Settings change all say it (the mac's batch 2: "before any file is looked at"; its deploy step falls through `websiteWords` to the new sentence too). Shown as the alert Edit > Undo or Redo already shows for a refusal: title the first sentence, message the second.
- D4a1 check: the folder-deploy routing (`DeployFolderWords`) catches any refusal with `DeployFolder`; no `ContentMissing` refusal carries one (`UndoDoor.cs` `RefusalOf`, `UndoSwap.cs` 807-822 set it only on `FileIsInUse` / `CouldNotWrite`), and the new branch comes before it anyway.
- `EditUndoTheWordsOfRound33Tests`: the test that pinned "could not be changed" for `ContentMissing` keeps only `CannotTellNow`.
- `NamedGapLedger`: the row `Reason1071EveBatch1KeptFilesDeleted` (`UndoWordingHeldHere`) is paid and removed; the Redo Remove Course row stays.
- Untouched: the clearing of the list on Undo and the dropping of the branch on Redo (ruling 22); the trail line.

## Constants equal rows
No general test compared a Windows constant with its key: `UndoWordingHeldHereTests` only looks for each contract sentence as a literal anywhere in the code. Added `EditUndoKeptFilesDeletedTests.TheSentencesAreTheContracts`, key against constant.

## Runs (VM A, lock web3, checkout checked after each sync)
- Tests first, 99abf6864: `EditUndoKeptFilesDeletedTests` RED, 5 of 7 failed (every routing test; the two `TheSentencesAreTheContracts` rows pass, the constants being in that commit).
- After the change, 7f0a19493: EditUndoKeptFilesDeletedTests, EditUndoTheWordsOfRound33Tests, EditUndoSaysWhyTests, EditUndoInUseByAProgramTests, UndoWordingHeldHereTests, UndoCheckContractTests, NamedGapLedgerTests: 368 passed of 368. x64 app build exit 0.

Must-fail rows: `vm-tools/guest/1071-eb3-mustfail.json` (7 rows, the brief's list; not run by the writer).

## Set aside
`ContentMissing` comes only from `UndoCheck`'s held content the journal no longer has (`PlanResult.ContentMissing`); trail line "what {path} held before is no longer kept".
