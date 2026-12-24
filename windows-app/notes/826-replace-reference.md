Invariant: after a replace, its Undo and its Redo, the teacher's folder, the reference shelf and the Undo list hold what the Mac leaves: one whole course at the old one's place and in its group, locked, one `replaceReferenceCourse` step, and a checked backup of the old course that stays in Backups, or, when anything fails, the old course exactly as it was and one of the contract's sentences.

# 826: replacing a reference course, on Windows

WRITTEN, NOT BUILT: no machine. Started 2026-12-24 03:25, hard stop 06:45. From `origin/int/68-ninth-window` (ce280ce0d).

## Premise

- Nothing of #826 was on Windows but the "course restored from a backup" trail line (2026-11-13).
- The issue's first text is out of date. Ruling 82 (2026-12-23, 06:25): nothing beside the code as it is typed; Keep Both, Stop or Replace is asked when the window's own button is pressed. The old doors' "Replace It…" and its warning sheet are void. The words of the new question are the Mac's `1002-e` (39846944c, reviewed clean), merged here on 2026-12-24 at 448538e13; the one conflict was this piece's section of `documentation/12-windows-app.md`.
- Windows had no replacement pair in its Undo list (the Mac's u7-7a, 14 rows held under #899). The step cannot exist without it, so it came first.

## Built

- `Undo/UndoReplacementPair.cs`: a `removeTree` then a `createTree` at one path, read, judged and recovered as one place. Used by `UndoFormat` (readable), `UndoCheck.Plan`, `UndoRecovery` (states; the take-out finished before the tidy; no trail line for a side put back as recorded). A new stop for tests, `afterTheLastSwap`.
- `UndoActionStep.ReplaceTree`. The folder taken in has a held-by table of its own: the two ops share a path and only the first is held by a zip.
- `UndoLeaseTaking.Move` locks the step's own reference course again after an Undo and a Redo. Before, only a course a step had removed was.
- `Models/ReferenceReplacer.cs`: what may be replaced, the refusals, backup, check, asked again, swap, trail; and the settle at the top of `WorkspaceViewModel`'s reading. The backup is held (`BackupHolds.Hold`, as `ReferenceZipSource.OpenHeld` does) from the moment it is made until the act ends, and each backup the settle opens while it is open.
- `Models/ReferenceReplaceWording.cs`: every sentence of the question, the act and the doors. `Models/PageCopySourceReads.cs`: a Copy a Page pass counts as reading its source.
- Three trail events. `replaceReferenceCourse` of `refusedForAnotherChange`.

## The three doors (2026-12-24, from 04:08; written, not built)

- Microsoft's page read live the same day: "Dialogs and flyouts" (learn.microsoft.com). Close is "the safe, nondestructive action" and the rightmost; "by default, no default button is set"; "there can only be one ContentDialog open per window at a time". So Replace, Keep Both, Stop, no default, and the focus on Stop (`FactsQuestionDialog`, unchanged).
- New Course: `NewCourseDialog.TheNameIsSettled`, `GoOnWith`; `SidebarPane.OpenNewCourseWizard`; `NewCourseCreator.CreateReferenceCourse`; `ReferenceCreation.Prepare` and `Finish`.
- Import for Reference: `SidebarPane.Reference.cs`, the import's loop; `ReferenceImport.Request.Answer`, `Outcome.Replaced`. A sheet of several courses is as it was.
- Keep a Copy for Reference: `SidebarPane.Reference.cs`, `KeepACopy` and `MakeTheCopy`; `ReferenceCopier.KeepACopyReplacing`. The course made is now selected on the shelf.
- A Replace refused at the press is said in the window that asked, its button live; the sentence goes at the next press or when the year or the group changes.

Not copied from the Mac, on purpose: its button order. The Mac's three faults this piece did not copy (a dead end for a course gone from the disk, "Other" for a renamed group, an ordinary new course after Replace) are mended there (`1002-e`, b30480479).

At the merge into int/69 (2026-12-24; written, not built): the contract's new words for `question.rule` and `twoAtOnce` were met. The shelf and the folder names are read from the disk at each press; "that very folder" is its volume and file ID, carried in the question and the answer; the window that asked says `notTheCourseInTheWay` before anything is made. Tests: `ACourseThatArrivedSinceIsAskedAbout`, `AnotherCourseUnderTheSameNameIsNotReplaced`, `AtThePressACourseThatIsNotInTheWayIsSaidSo` (`ReferenceNameTakenTests`). Rows 14 to 16 and 20 follow the code, 24 to 28 are new.

The review of b4ff7a047 (`vm-tools/briefs/2026-12-24-review-826-win.md`): M1 is the paragraph above, and the act asks for the very folder again before the backup and before the swap (`ACourseSwappedWhileTheNewOneIsBeingMadeIsNotReplaced`; one press in `KeepACopyAsksAndEachAnswerIsCarriedOut`). L1 `AStopDuringTheBackupReplacesNothing` (the Mac owes the same); L2 `FinishTakeOuts`, off the window's thread; L4 the shelf read off it at a press, and never while typing; L5 the source test and the window press; L6 `ASwapTheUndoListRefusesSaysWhy`; L7 a failure is said although the window has changed folder. Not done: L3 (how long a held file is waited for), with the owner's question.

## For the clerk

1. Build `Plantoir.Core`, `Plantoir`, `plantoir-mcp`, `Plantoir.Tests` and `Plantoir.UiTests`.
2. Classes: `ReferenceNameTakenTests` (new), `ReferenceCreationTests`, `ReferenceReplacerTests`, `ReferenceShelfTests`, `ReferenceCopierTests`, `ReferenceImportTests`, `ReferenceZipSourceTests`, `ReferenceCopyNumberTests`, `ReferenceCourseTests`, `UndoReplacementPairCasesTests`, `RefusedForAnotherChangeTests`, `ContractTests`, `NamedGapLedgerTests`, `ActivityTrailWiringTests`, `BackupOccasionTests`, `UndoHeldByZipTests`, `UndoRemoveCourseStepTests`, `UndoCourseListingTests`, `DateTextTests`, `ConfirmationFolderGuardTests`, `QuestionDialogScanTests`, `DialogTitleScanTests`, `RefusedEntryTests`, `UndoWriterScanTests`, and every `Undo*` class once.
3. Window tests, `PLANTOIR_UI_TESTS=1`: `ReferenceNameTakenUiTests` (new, three), `ReferenceCourseUiTests`, `NewReferenceCourseUiTests`, `ImportForReferenceUiTests`.
4. Rows 1 to 28: `vm-tools/guest/826-win-mustfail.json`.
5. Never seen run: `Directory.Move` and `MoveFileEx` of a folder whose files carry the DENY entries; names outside ASCII in a zip .NET wrote; a zip cut to 300 bytes; the wizard shown again after it has hidden itself.
6. One picture of the question, by `plantoir-shot.sh` or the Windows equivalent for one window. Nobody has seen it drawn.

## Set aside

- A teacher deletes the backup after a replace: Undo of the replace has nothing to put back.
- A page whose name is not whole Unicode text cannot be matched in a zip, so its course is not replaced.
- Another window lands a course of the same code between the question and the arrival: two courses can both read "ICS3U 2", in different folders.
- With no school year the title read "…in Reference Courses for Other."; it says "…in Reference Courses, in Other." since ruling 209.24J.
