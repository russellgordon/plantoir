# Win-15 (#899, Windows copy of U4d-1): Copy a Page is one Undo step

Branch `issue/899-wu4d-1-copy-a-page-is-one-step`, a STACK on Win-14's head `127c059c3` (`origin/issue/899-wu4c-8-made-folder-changed-check`, which holds Win-3, 5, 6, 12 and 13), as the director's prompt named; the brief's `origin/dev` base is overridden by it. `origin/dev` (4772789b3) is already an ancestor of the base, so there is nothing to merge in. Writer's start 16:47, hard stop 18:17.

Commits: `6b93afea4` riders (their own commit); `5f8477c25` tests first; `947d2e663` the piece; `b749a0239` the copy fixture's courses folder made first; `681544e26` section keys lowest first (below); then these notes.

## For PROGRESS

Windows, switch off, nothing a teacher sees. Copy a Page writes nothing until ONE step is made (`copyAPage`, made by the sheet, holds course, course the destination): each page that passes BOTH the hidden check and the builder-agreement check of its final bytes is a new file; its pictures new files in Media, or one `createTree` of Media when there is none, only when a page passes; a page that fails is never written; a refused step creates nothing.

## What changed

- `Plantoir.Core/Models/CoursePageCopy.cs`, `Copy`: a public overload as before, and an internal one taking the list and a door (a test's). The plan, the section numbers re-read from the file, the text rewriting and the stale-name check are as they were. Each page's composed text is made into its bytes (UTF-8, no byte-order mark), read back as text, and judged: not certainly hidden is skipped `theCopyCouldNotBeMadeHidden` (or `thePageIsWrittenInAWayPlantoirCannotBeSureOf` when the builder disagrees too), and a hidden page the builder would read differently is skipped `thePageIsWrittenInAWayPlantoirCannotBeSureOf` (new: before, the builder check ran only on a page that was not hidden). No page planned: no step, no picture, the trail line. Otherwise the pictures are read now (`ReadShared`, every sharing, so a locked source reads), then ONE `UndoActionStep`: each page `WriteBytes` (no before), each picture `WriteBytes` into Media, or `MakeTree(Media)` holding them when Media is missing. Anything at a planned place when planned (`WasThereWhenPlanned`), or a refusal of the step (any `IOException` or `UnauthorizedAccessException` from `Make`): nothing created; each page `aPageOfThatNameIsAlreadyHere` when something is at its place now, else `thePageCouldNotBeWritten`; each picture `aPictureCouldNotBeCopied`; no created counts, no renames. `BeforeWritingAPage` is now called for each planned page just before `Make` (the racing creator's seam); `WhileWritingAPage`, `CreateExclusively` and every `ReferenceLock.Clear`, `File.Delete` and `FileMode.CreateNew` are gone from the executor.
- `UndoWriterScanTests`: the entry `Plantoir.Core/Models/CoursePageCopy.cs` (6, W8) REMOVED: the file holds no writing call any more (its writes all go through the door), so the entry would be red as stale. Count 6 to none.
- `NamedGapLedger.cs`: `"copyAPage"` removed from the `UndoActionStepsOnWindows` row only. Its traces (action-229 to action-234) are not held (`writeFile` only) and stay so.
- `UndoActionStepsOnWindowsTests`: `copyAPage` converted; `LayTheCopyCourses` lays the mac's two courses (`ICS4U-2025` with `Recursion`, `Loops`, `one.png`; two-section `ICS4U` with empty `Concepts` and Media); `Run` copies `Concepts/Recursion.md` into `Concepts` with linked pages, as the mac's `recordTheCopyAPageActions`.
- `CopyAPageTests.AWriteThatFailsPartWayLeavesNoPageBehind`: it threw from `WhileWritingAPage`, which no longer exists. It now fails the door's staging write (`UndoSeams.StagingWriteFailsAt`) on its own list: no page, nothing must be removed, `thePageCouldNotBeWritten`. Same meaning (a write that fails part way leaves nothing), through the door that now writes.
- `CopyAPageClearsTheLockTests`: unchanged, and what it pins changes reason. It pinned that the copier CLEARED the lock after its own write; now nothing is cleared, because the door writes fresh files that carry no read-only flag and no access entry (the source is only read). The test still proves the copy of a locked page is writable.
- `CopyPageFrontmatter.Compose`: the section keys are put in highest first, so a copy lists `publishForSection1` before `publishForSection2`, as the mac's copy does. Each `SetDraft` puts its key at the top of the block, so the rising loop wrote them reversed; the recorded `copyAPage` step (and traces action-229 to action-234, which replay it by the Windows action) holds the mac's bytes and was red on exactly that line. Both orders hide the page the same way; no contract case pins the order. A byte change to what Windows writes into a copy: the reviewer should judge it (it is the smallest change that makes the replay the mac's).
- New `UndoCopyAPageStepTests`, 7 tests (the mac's by meaning): one step for two pages and a picture; Media made by one `createTree`; a page the builder would read differently never written nor in the step; no picture when no page passes; a file at a planned place by the step stops the whole copy and says each page and picture; no step when no page is planned; Undo takes every copy and the made Media away, Redo puts them back byte for byte.

## Riders (first commit, `6b93afea4`)

- (a) Win-14 review LOW 1: `UndoNewCourseStepTests`' two stopped-run tests no longer poll. The test makes two named `EventWaitHandle`s; the stand-in sets the started event once it has written what it saw, then blocks on the go event (`WaitOne(60000)`, a limit, not a sleep); the test blocks on the started event (`WaitOne(1 minute)`), stops the run, sets go. No file polled, no `Task.Delay`, no `Start-Sleep`.
- (b) Win-13 review LOW 2: `UndoObsidianFirstOpenTests.ACourseHeldOpenAfterObsidiansFirstOpenIsInUseNotChanged` (a course after Obsidian's first open with a page held open, so the rename aside fails: refused `FileIsInUse`, the course where it is) and must-fail row 5 in `vm-tools/guest/899-wu4c-8a-mustfail.json` reverting the check after the failed rename aside to the exact compare.
- (c) Win-13 review LOW 1: Win-1's row 3 RESTORED in `vm-tools/guest/899-wu4c-1-mustfail.json`, against `UndoTakeInTreeTests.ForwardIsARenameOfTheStagedFolder`. `Rename(replace: true)` tries `PosixRename` first; it opens the source with `CreateFileW` and no `FILE_FLAG_BACKUP_SEMANTICS`, which a folder refuses with 5; 5 is not 87 or 50, so no `MoveFileEx` fallback, and every folder take-in made with `replace: true` fails. The row can fail on NTFS. Win-13's notes are corrected.
- Both rider rows are also rows 5 and 6 of this piece's must-fail file, so the clerk runs them at this head in one go.

## Must-fail rows

`vm-tools/guest/899-wu4d-1-mustfail.json`, 6 rows, each `old` found exactly once at `681544e26`; not run by the writer. (1) a failing page written (both checks skipped); (2) one step per page; (3) pictures copied when no page passes; (4) a refused step that still writes the pages; (5) rider: the swap's check after a failed rename aside exact; (6) rider: the take-in rename made with replace.

## Runs

All in VM B, never the PC, never the suite; filter `vm-tools/guest/899-wu4d-1-classes.ps1`.

- Red at `5f8477c25`, `UndoCopyAPageStepTests`: 6 of 7 failed, for the reasons meant (no step on the list; at a refused step the other page and picture written; a picture copied for no page). `ACopyThatCreatesNothingMakesNoStep` green, as it pins what already held. `APageTheBuilderWouldReadDifferentlyIsNeverWritten` red only for the missing step: before, the page was skipped by the hidden check too, so row 1 is what proves its never-written half.

- Head `681544e26`, own classes plus every source-scan class (All, `UndoActionStepsOnWindowsTests`, `UndoActionTraceContractTests`, `UndoWriterScanTests`, `UndoOpKindsContractTests` and the riders' classes among them): 1693 of 1694 passed; the one failure `LauncherRulesContractTests.TheContractCasesPassAgainstTheLaunchers`, unrelated (no launcher change), passed alone at the same head (17 of 17). The run at `947d2e663` had shown the replay and its six traces red on the key order (fixed in `681544e26`) and `ToolchainReadinessTests.ACopyStillWaitingItsTurnIsNotWaitedForAndDoesNotStartOnceTheCloseBegins`, the flake Win-13 met, green in the head's run.
- `CopyAPageFuzzTests` not run: the clerk's, once.

## Set aside

- A page of the same name made in Obsidian in the instant between the plan and the step: the whole copy is refused and every page said not copied, where before only that page was skipped. Reached only by writing that name during the copy.
- A very large picture or video: its bytes are held in memory until the step is made. Reached by copying a page that embeds a large video; memory rises for the copy's length.
- The destination's Media is a FILE: the `createTree` is refused and the whole copy said as not copied. Reached only by making a file called Media by hand.
- A refusal that is not a place taken (a full disk): each page said `thePageCouldNotBeWritten`; the trail line carries no more than the reasons.

## Parked

None.

## For the director

- Teacher sentences now unreachable on Windows (left in `contracts/`, not deleted, as on the mac): `theCopyIsStillThereAndMustBeRemoved` (`MustBeRemoved` is always empty; `CopyAPageDialog` still names it).
- No `contracts/` or `scripts/` change: PC suite only, no Mac gate.
- Win-14 review LOW 2 (its notes' "origin/dev NOT merged") is not a rider of mine and is left.

## Self-check

1. One invariant plus the three riders in their own commit; files: `CoursePageCopy.cs`, `UndoCopyAPageStepTests.cs`, `CopyAPageTests.cs`, `UndoActionStepsOnWindowsTests.cs`, `UndoWriterScanTests.cs`, `NamedGapLedger.cs`, these notes; riders `UndoNewCourseStepTests.cs`, `UndoObsidianFirstOpenTests.cs`, Win-13's notes; `vm-tools/guest` must-fail and class files.
2. Tests-first commit compiles and was seen red in VM B.
3. Own classes plus every source-scan class, once; never the suite or the PC.
4. Must-fail rows written, each `old` unique; none run by me.
5. No `File.Write`/`File.Delete` of a page left in the copier's executor (grep: no writing call in `CoursePageCopy.cs`).
6. Switch off, nothing offered, no word changes; no interim state; no timed waits added (the riders remove two).
7. Every page that reaches the step was judged on the exact bytes it writes (`judged` from `bytes`, the same `bytes` to `WriteBytes`).
