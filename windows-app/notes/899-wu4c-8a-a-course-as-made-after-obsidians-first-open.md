# Win-13: a course is as made after Obsidian's first open (#899, Windows copy of U4c-8a)

Branch `issue/899-wu4c-8a-a-course-as-made-after-obsidians-first-open`, a stack on Win-12's head `1009aba89` (`issue/899-wu4c-7b-install-example-course-is-one-step`, holding Win-3, Win-5 and Win-6; window B had not merged). Tests first `733257004` and `0ad885111` (a refused Undo ends its list, so each refused case takes in a course of its own), code `72c90aed5`, Win-6 sweep LOW (three texts reworded to the contract's "course created" sentence, no behaviour change) `8ab48e1e1`. Started 16:16, hard stop 17:36.

## For PROGRESS

On Windows, a course's own folder (`courses/<name>`) counts as unchanged since it was made when the only differences are what Obsidian writes on its own at a first open (`shared-rules.json` → `undo.obsidianFirstOpen`). Undo of a course taken in is no longer refused as changed since after a bare open in Obsidian; a theme chosen, a core plugin switched on, a file added under `.obsidian`, a page deleted or a lesson written still are. Switch off; nothing a teacher sees changed; no word changed.

## The function

`UndoAsMade.IsAsMade(made listing, made bytes, reading now, folder path, rule)` (`Plantoir.Core/Undo/UndoAsMade.cs`), step for step as the Mac's notes 1 to 5: not listable false; listing hash equal true; not the course-folder rule false; the folders and the file paths equal (Windows listings hold no links: a link makes the reading `NotATree`); per differing file: `layoutFile` passes with any content; a file in `addsOnItsOwn` passes when made and current bytes both parse as JSON objects (`UndoJsonMember.TopLevel`, as editJSON parses), every made member is equal (`UndoJson.Same`, as editJSON compares) and every other member is in the table at exactly the table's value; any other file fails. A settings file whose made bytes are missing fails.

The table is mirrored in C# (`UndoAsMade.AddsOnItsOwn`, `LayoutFile`); `UndoObsidianFirstOpenTests.TheTableIsTheContracts` holds it equal to the contract, member for member and value for value. The replay of `undo.asMadeCases` (17 cases) is `UndoOpKindsContractTests.EveryAsMadeCase`; no case is held, no ledger row added.

## Take-out sites (self-check)

- `UndoCheck.WholeStateOf`, `createTree`/`removeTree` with a tree present: `UndoAsMade.IsAsMadeFromTheList` when a `blob` reader is given (the made listing and the settings files' made bytes from the store, each hash-checked); the rule decides inside `IsAsMade`. Callers that pass `blob`: the plan (`UndoCheck` plan, its own `blob`) and recovery's `UndoRecovery.FileStates` (its `blob`, the journal's, as the Mac's `fileStates`). Every other caller (moves, the case-only move, carrying moves, tests) passes none and stays exact.
- `UndoSwap.cs`, `TakeTree`, after a failed rename aside (on the place: as made → file in use, else changed since) and after the rename aside (on the staged name): `UndoAsMade.IsStillToTakeOut`, with the made side carried in `UndoSwapChange.TakeTree(ListingSha, Made, MadeBytes)` (the Mac's `.takeTree(made:)`), set by `UndoCheck.WholeTarget` from the listing and blobs it already reads; exact when none is carried.
- Stay exact, unchanged: the take-in (`UndoSwap.cs` `TakeInTree`, `placed.ListingSha == takeIn.ListingSha`); the make-tree (`MakeTree`, `UndoTreeReading.Make`); tidy's `matched` (`UndoSwap.cs`, the trail wording of a folder found set aside); the folder `move` sides (`UndoMoveSides.Read`); the listing and blobs recorded; Redo (a `createTree` made again from the made listing and blobs, byte for byte).

## Rider: Win-1's must-fail row 3 dropped, then restored at Win-15

`vm-tools/guest/899-wu4c-1-mustfail.json`, "the take-in rename made with replace" (`UndoSwap.cs`, `replace: true`): RESTORED at Win-15 (the Win-13 review's LOW 1). The reason given for dropping it argued from `MoveFileEx` only, but `Rename(replace: true)` tries `PosixRename` first and falls back to `MoveFileEx` only on 87 or 50. `PosixRename` opens its source with `CreateFileW` and no `FILE_FLAG_BACKUP_SEMANTICS`, which a folder refuses with 5 (access denied); 5 is not 87 or 50, so there is no fallback, and every take-in of a folder made with `replace: true` fails, place free or not. So the row CAN fail on NTFS, though not for the reason it was written for (a folder put over a folder): it is restored as row 3 against `UndoTakeInTreeTests.ForwardIsARenameOfTheStagedFolder`, which a take-in that fails turns red. The clerk runs it.

## Must-fail rows

`vm-tools/guest/899-wu4c-8a-mustfail.json`, 4 rows, each `old` found exactly once at `72c90aed5`: (1) unlisted members accepted; (2) table values not compared; (3) the swap's check after the rename aside exact; (4) the tolerance applied to every-item reading; (5), added at Win-15 (the Win-13 review's LOW 2), the swap's check after a failed rename aside exact, against `UndoObsidianFirstOpenTests.ACourseHeldOpenAfterObsidiansFirstOpenIsInUseNotChanged`. Not run by the writer.

## Runs

All in VM B, never the PC, never the suite; filter `vm-tools/guest/899-wu4c-8a-classes.ps1`.

- Red at `733257004`: `UndoOpKindsContractTests` 3 of 105 failed, the three `asMadeCases` with `asMade` true (the measured first open, the layout only, same members in another order).
- Red at `0ad885111`: `UndoObsidianFirstOpenTests` 5 of 12 failed, for the reasons meant: `ObsidiansMeasuredFirstOpenIsNotAChange`, `OnlyTheLayoutRewrittenIsNotAChange`, `RedoMakesTheCourseAsItWasMade` (refused changed since), `AFolderThatIsNotACoursesOwnIsJudgedExactly` (the course's own folder not as made), `TheTableIsTheContracts`.
- Green at `72c90aed5`, own classes plus every source-scan class (All): 1662 of 1663 passed; the one failure `ToolchainReadinessTests.ACopyStillWaitingItsTurnIsNotWaitedForAndDoesNotStartOnceTheCloseBegins`, unrelated (no Undo code), passed alone at `8ab48e1e1` (56 of 56), with `UndoObsidianFirstOpenTests` 12 of 12.

## Set aside (the Mac's five; not built)

- A later Obsidian writing another member at first open: reads as changed since until the table gains it; nothing lost.
- A plugin switched on and off again leaving `"footnotes": false`: read as Obsidian's own; the course is otherwise as made.
- Obsidian on a phone or tablet through a synced folder writing `workspace-mobile.json`: not measured; reads as changed since.
- A course opened while Obsidian's first-open write is half done: the swap's own check after its rename aside reads it again.
- A settings file whose made bytes are missing from the store: judged by its listing alone (changed since); test `MadeBytesMissingIsAChange`.

## Parked

None.
