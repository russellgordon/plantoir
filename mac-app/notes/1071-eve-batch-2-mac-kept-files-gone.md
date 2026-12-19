# #1071 eve batch 2 (Mac): a step whose kept files are gone says so

Started 21:48, hard stop 23:18 (90 minutes). Base 3dfe3effc (batch 1's head). Brief `vm-tools/briefs/2026-12-18-eve-batch-2-mac-a-step-whose-kept-files-are-gone-says-so.md`.

## The invariant
Every Undo or Redo refused `contentMissing` says `editUndoKeptFilesDeleted` / `editRedoKeptFilesDeleted` (Round 39 number 7), with the item's action for `{action}` ("this change" for a Settings change's plain item), whatever file the refusal names or if it names none. No other refusal's words change.

## What changed
- `EditUndoWording.keptFilesDeletedParts` / `keptFilesDeleted` (`EditUndoCommands.swift`), the contract's keys named in the doc comment.
- `couldNotGoAhead`: `.contentMissing` returns them before any path routing (empty path included).
- `wordsForAFileNotTheTeachers`: `.contentMissing` returns them, so a Settings change's plain item says them with "this change".
- `UndoSweepFindingsTests`: the two keys leave `notYetSaidOnTheMac` and join `ours`.
- `TheWordsApprovedOn1217Tests`: the two tests that pinned the old words (a file of Plantoir's own said nothing; a page said "could not be changed") now expect the new sentence; new `testAStepWhoseKeptFilesAreGoneSaysSo`, `testASettingsChangeWhoseKeptFilesAreGoneSaysThisChange`.
- Untouched: the clearing of the list on Undo and the dropping of the branch on Redo; the trail line ("what {path} held before is no longer kept").

## Deploy step
`websiteWords` answers only `changedSince`, `websiteBeforeUnknown`, `cannotTellNow` and `couldNotWrite`; `contentMissing` falls to `default: .notAWebsite`, so a deploy step refused `contentMissing` reaches `couldNotGoAhead` and says the new sentence. Nothing built for it.

## Runs
- Tests first, fca9452e1: `TheWordsApprovedOn1217Tests` (through xlock, own derived data `.dd`) RED, 27 tests, 12 failures, all in the four tests: nil or "could not be changed" or "this course's settings could not be changed" where the new sentence was wanted, Undo and Redo.
- After the change: TheWordsApprovedOn1217Tests, UndoSweepFindingsTests, UndoKeptCopiesTests, UndoDoorGuardTests, EditUndoCommandsTests: 108 tests, 0 failures.

Must-fail rows: `mac-app/notes/1071-eve-batch-2-mustfail.json` (7 rows, the brief's list; not run by the writer).

## Set aside
None found: `contentMissing` is reached only from `UndoCheck`'s "no kept blob and no kept original matches" path (a held content the journal no longer has).
