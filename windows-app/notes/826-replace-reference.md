Invariant: after a replace, its Undo and its Redo, the teacher's folder, the reference shelf and the Undo list hold what the Mac leaves: one whole course at the old one's place and in its group, locked, one `replaceReferenceCourse` step, and a checked backup of the old course that stays in Backups, or, when anything fails, the old course exactly as it was and one of the contract's sentences.

# 826: replacing a reference course, on Windows

WRITTEN, NOT BUILT: no machine. Started 2026-12-24 03:25, hard stop 06:45. From `origin/int/68-ninth-window` (ce280ce0d).

## Premise

- Nothing of #826 was on Windows but the "course restored from a backup" trail line (2026-11-13).
- The issue's first text is out of date. Ruling 82 (2026-12-23, 06:25): nothing beside the code as it is typed; Keep Both, Stop or Replace is asked when the window's own button is pressed. The old doors' "Replace It…" and its warning sheet are void. The words of the new question are not in `contracts/` yet (the Mac's `1002-e`), so the three doors are not built here. What runs once Replace is chosen is the same under both forms, and is built.
- Windows had no replacement pair in its Undo list (the Mac's u7-7a, 14 rows held under #899). The step cannot exist without it, so it came first.

## Built

- `Undo/UndoReplacementPair.cs`: a `removeTree` then a `createTree` at one path, read, judged and recovered as one place. Used by `UndoFormat` (readable), `UndoCheck.Plan`, `UndoRecovery` (states; the take-out finished before the tidy; no trail line for a side put back as recorded). A new stop for tests, `afterTheLastSwap`.
- `UndoActionStep.ReplaceTree`. The folder taken in has a held-by table of its own: the two ops share a path and only the first is held by a zip.
- `UndoLeaseTaking.Move` locks the step's own reference course again after an Undo and a Redo. Before, only a course a step had removed was.
- `Models/ReferenceReplacer.cs`: what may be replaced, the refusals, backup, check, asked again, swap, trail; and the settle at the top of `WorkspaceViewModel`'s reading. The backup is held (`BackupHolds.Hold`, as `ReferenceZipSource.OpenHeld` does) from the moment it is made until the act ends, and each backup the settle opens while it is open.
- `Models/ReferenceReplaceWording.cs`: only the sentences the act says. `Models/PageCopySourceReads.cs`: a Copy a Page pass counts as reading its source.
- Three trail events. `replaceReferenceCourse` of `refusedForAnotherChange`.

## What a door does when it comes

Claim the old name (`ReferenceStaging.TryClaim`), make, mark, neutralise and lock the new course in its staging folder, ask `Refusal` before that work and `Replace` after it, both off the window's thread, then give the claim back. `Replace` removes the staged course on every failure.

## For the clerk

1. Build `Plantoir.Core`, `Plantoir`, `plantoir-mcp` and `Plantoir.Tests`.
2. Classes: `ReferenceReplacerTests`, `UndoReplacementPairCasesTests`, `RefusedForAnotherChangeTests`, `ReferenceShelfTests`, `ContractTests`, `ActivityTrailWiringTests`, `UndoWriterScanTests`, `BackupOccasionTests`, `UndoHeldByZipTests`, `UndoRemoveCourseStepTests`, `UndoCourseListingTests`, `ReferenceCopierTests`, `ReferenceImportTests`, and every `Undo*` class once.
3. Rows: `vm-tools/guest/826-win-mustfail.json`.
4. Measured by those tests, never seen run: `Directory.Move` and `MoveFileEx` of a folder whose files carry the DENY entries; names outside ASCII in a zip .NET wrote; a zip cut to 300 bytes.
5. No window test: there is no window yet.

## Not done

- The question (Keep Both, Stop, Replace) at New Course, Import for Reference and Keep a Copy for Reference, and `alreadyBeingReplaced`, `notTheCourseInTheWay` and `replacedNote`, which only a door says. They wait for the Mac's contract of the question.

## Set aside

- A teacher deletes the backup after a replace: Undo of the replace has nothing to put back.
- A page whose name is not whole Unicode text cannot be matched in a zip, so its course is not replaced.
