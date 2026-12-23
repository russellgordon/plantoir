# Batch D: restore and put-back safety (#1044, #1049, #1030)

**#1044.** `skipDescendants` after a file skips the next folder's contents on
APFS too, not only on exFAT (measured 2026-12-23 on both: eight folders and a
`.DS_Store` file, seven folders read). So a one-section restore of an ordinary
course with a `.DS_Store` could miss one shared folder. Every walk that passes
over an entry by its name now asks through `RestoreSwap.skipIfAFolder`:
`CourseRestorer.planPerSectionKeys`, `SectionAdder.planCourseLevelPages`,
`SectionPublishState` (three), `ClassPages.pagesOfSection` (two),
`AssistToolRunner.fileNames` and, not on the issue's list,
`SpecialFolderRenamer.markdownPages`. `ReferenceLock`, `ReferenceReplacer` and
`BuildFreshness` already asked first.

**#1049.** In `UndoSwap.swap`'s `reverse`, an edit is put back only while the
page still holds what the swap wrote (`putBackAKeptOriginal`), and a new file
is taken away only while it does (`takeAwayTheFileMade`); otherwise the swap
is `notPutBack` and recovery settles it. A page gone altogether is still put
back, by a rename that replaces nothing. The page is read just before the
rename, as the swap's own check does; a write in that instant is not seen.
After recovery the page as it was stays beside the page under its hidden kept
name and is named on the trail, as `undo.recoveryCases` already has it for a
page changed since.

**#1030.** `AssistTurnRecord.askedLines` and `lines` go through
`ProblemReportStore.safeTrailLine`: redact, clean, redact.

## What the Windows check for #1049 must look at

`windows-app/Plantoir.Core/Undo/UndoSwap.cs`, read on `a7b41b4c2`, not run:

- The local function `Reverse()` in the swap, its last part (after the
  `switch` on `target.Change`). An original goes back with
  `RenameWithRetries(original.Path, target.FullPath, replace: true, seams)`
  whatever the page holds by then. The same line puts back a REMOVED page
  (`target.Replacement` is null), so Windows seems to lack U4b3's exclusive
  put-back as well: that case needs `replace: false`.
- `else if (!TryDelete(target.FullPath))` just after it removes a file the
  swap made without reading it; `TryDelete` also clears read-only first.
- `SwapAFile` puts nothing back itself: it answers `wentIn` true with a
  refusal, and `Reverse()` then does it, so the one guard covers both.
- The guard: `UndoCurrent.Read(target.FullPath)` (`UndoCheck.cs`) against
  `target.Replacement` with `Holds`; anything else sets `whole = false`, the
  original stays Hidden under its kept name (`HideTheKeptFile`), and the
  caller answers not put back.
- The seams for the tests: `UndoSeams.BeforeEachSwap` and `PutBackFailsAt`
  (`UndoSwapTests.cs`, `UndoStoppedStepTests.cs`). The Mac's cases are the
  four under "An edited page and a new page" in
  `UndoKeptPageUnderAVisibleNameTests.swift`.
