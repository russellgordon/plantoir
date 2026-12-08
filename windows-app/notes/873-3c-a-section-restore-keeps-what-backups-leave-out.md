# 873-3c: a one-section restore keeps the folders backups leave out beside the backups, and says so (#873, the mac's #909 and #911), 2026-12-07

Branch `issue/873-3c-section-left-out-folders` from 3b2's pushed head 11fed9bf5 (`origin/issue/873-3b2-not-in-the-archive`, used as it was). Brief `vm-tools/briefs/2026-12-07-873-3c-a-section-restore-keeps-what-backups-leave-out.md`.

## For PROGRESS

- `CourseRestorer.SwapSectionInPlace`: the out loop moves every child of `section<N>\` aside, the left-out names included (the mac's `swapSectionInPlace`); the course's top and the other sections are never in the swap. After the swap has worked and before `keepingWhatWasReplaced` and the copy's removal, `KeepWhatBackupsLeaveOut` runs 3b2's one walk (`RestoreSwap.LeftOutItemsKeptAtAnyDepth(asideSection, "section<N>")`, the same private `Walk` as `WhatTheArchiveMayNotHold`, picking the left-out names alone) and 3b2's one mover (`KeepInANotInTheArchiveFolderSayingWhich`, one stamp per restore) and returns `LeftOutFoldersKept(KeptAt, EverythingMoved, InsideTheSection)` (the mac's 888 to 905 and `LeftOutFoldersKept`). `SwapSectionHoldingTheList` returns it.
- Both routes set `staging.KeepAside = !EverythingMoved`: a keep that does not finish leaves the copy in `courses\.internal\restoring\` and nothing is said. `LeftOutWork` and `HoldsSomethingBackupsLeaveOut` are gone; the staging's `Finish` follows `KeepAside` alone (one rule: the contract's list, through 3b2).
- The menu: `OneSectionRestore.Outcome` gains `LeftOutFoldersKeptAt` and `LeftOutFoldersKept`; `OneSectionRestoreWording.Done` adds `LeftOutKept(...)` after a blank line, last (`doneJoin`). `LeftOutKeptOne(name, kept)`, `LeftOutKeptMany(count, kept)`, `LeftOutKept(inside, keptAt)` (the mac's `OneSectionRestore.swift` 423 to 435: `{KEPT}` the kept folder's own name, the last part of its path, as `doneJoin` says; `{NAME}` the path inside the section joined by `/`).
- The assistant: `CourseRestorer.SectionPutBack` and `RestoreSectionSayingWhatWasKept` (the int `RestoreSection` wraps it); `AssistSectionRestore.RestoreSayingWhatWasKept` (the int `Restore` wraps it); `AssistWindow` says `LeftOutKept` as a line of its own after `DoneMessage`, which is unchanged (#897).
- Ledger: `Reason873`'s last clause now says the one-section restore keeps the left-out folders beside the backups and tells the teacher, but writes no `section restore kept files` yet (873-7). Nothing else of it changed.
- `RestoreWholeCourseContractTests.Denies` made internal so the refused-folder fact can lay its deny.

## The replays

- `OneSectionRestoreContractTests.EveryLeftOutFoldersCase`: a theory over the 4 `leftOutFoldersCases` rows by name, by both routes (`menu`: `RestoreSectionFromTheMenu`; `assistant`: `RestoreSection`). The fixture's section 2 gets a page first (a backup holds no empty folder, so without one the backup has no Section 2); each path of `files` written holding its own path; backed up as the Section menu does (`BackupMaker.Menu(2, Section)`); `kept` every file under the one folder starting with the filled `notInTheArchive` and a space; `inPlace` every path still where it was with its text; and no set-aside copy left in staging.
- `TheLeftOutKeptSentencesAreTheContractsTemplates`, `TheMenusFinishedSentenceEndsWithTheKeptFoldersAfterABlankLine` (row 1, `leftOutKeptMany` with 6 after `\n\n`), `TheAssistantsLineForOneFolderIsLeftOutKeptOne` (`Unit 1/My App/.git`, and `DoneMessage` unchanged), `WhenTheKeptFolderIsRefusedTheCopyStaysInStagingAndNothingIsSaid` (deny of `CreateDirectories` on `courses\_backups\ICS3U`, removed in `finally`).
- Changed to the new rule: `SectionSwapTests.AGitFolderAndNodeModulesInTheSectionAreKeptBesideTheBackups`, `ADeeperGitFolderThatWentAsideWithItsFolderIsKeptBesideTheBackups`, `ADeeperFolderOfWorkABackupLeavesOutIsKeptBesideTheBackups`, `TheLeftOutListSplitsIntoTheContractsKeptAndMadeAgainNames` (pins `RestoreSwap.LeftOutNamesKeptAtAnyDepth` and `LeftOutNamesMadeAgain` against the contract, in place of `LeftOutWork`); `MenuSectionRestoreTests.AGitFolderAndNodeModulesInTheSectionAreKeptBesideTheBackups`; `ASharedPageMadeSinceTheBackupIsHiddenFromTheSectionAndTheFinishedLineSaysSo` compares the outcome without the list (a record compares a list by reference).

## For documentation 12

- One line: a one-section restore, by either route, keeps every `.git`, `node_modules`, `dist`, `build` or `out` inside the section, at any depth, in `courses\_backups\<CODE>\<CODE> not in the archive <stamp>\` and says so after the finished sentence; if that cannot be done the set-aside copy stays in `courses\.internal\restoring\`.
- The paragraph "One difference from the mac, on purpose" (left-out names left in place) is now wrong, for the window's documentation pass.

## Red lines (tests first)

Tests-first commits 727f74e92 and 76cd6ba63 (the second gives the section a page; both compile), VM B, `OneSectionRestoreContractTests` on 76cd6ba63: 7 failed of 20: `EveryLeftOutFoldersCase` rows 1 and 4 by both routes, `TheMenusFinishedSentenceEndsWithTheKeptFoldersAfterABlankLine`, `WhenTheKeptFolderIsRefusedTheCopyStaysInStagingAndNothingIsSaid`, `TheAssistantsLineForOneFolderIsLeftOutKeptOne`. Rows 2 and 3 green before the code, as expected (nothing at the top or in another section was ever moved).

## Runs (VM B, once each)

On 297267c82 (the code): app build (x64 Debug) succeeded; `NamedGapLedgerTests` 8/8, `UndoWriterScanTests` 5/5, `UndoOpKindsContractTests` 78/78, `DialogTitleScanTests` 7/7, `QuestionDialogScanTests` 16/16 (`OneSectionRestoreContractTests` answered "PrlJob_GetResult: Invalid argument" that time); five older tests still pinned the old rule and failed (see "The replays", changed in 248aa7645). On ee908420b: `OneSectionRestoreContractTests` 20/20, `SectionRestoreTests` 31/31 (its filter also matches `MenuSectionRestoreTests`), `MenuSectionRestoreTests` 15/15, `SectionSwapTests` 12/12. 192 of 192.

## Must-fail lines

`vm-tools/guest/873-3c-mustfail.json`, five rows, every `old` and `new` ASCII, each `old` once at the head. Not run by me (director's order); for the clerk's proof:

1. The out loop skips left-out names again (`CourseRestorer.cs`): turns `EveryLeftOutFoldersCase` row 1 and row 4 red by both routes.
2. The keep skipped on the menu route (`outsideFiles.Count > 0`, which only the menu passes): row 1 (menu) red.
3. A made-again name kept by the section walk (`RestoreSwap.cs`, only when `leftOutNamesOnly`): row 4 red by both routes.
4. The copy removed when the kept folder cannot be made (the menu route's `KeepAside`): `WhenTheKeptFolderIsRefusedTheCopyStaysInStagingAndNothingIsSaid` red.
5. `leftOutKeptMany` said for one folder (`OneSectionRestoreWording.cs`): `TheAssistantsLineForOneFolderIsLeftOutKeptOne` red.

## For the clerk

- `RestoreKillTests` (#911's kill rows) is a PC class and was not run: the out loop changed (left-out names now move aside), so run it on the PC.

## Parked questions

- A partial keep (the kept folder made, one move refused): the moved ones are named and the copy stays staged with the rest, as the mac does. Say nothing in that case instead? (A teacher reaches it with a file inside a section's `.git` held open by another program during the restore.)

## Self-check

1. One invariant; nothing out of scope touched (no whole-course change, no trail line, a stop's keep unchanged: `KeepTheSetAsideFiles` left as it is, moving it was not one line).
2. One walk (`RestoreSwap.Walk`, behind `WhatTheArchiveMayNotHold` and `LeftOutItemsKeptAtAnyDepth`) and one mover (`KeepInANotInTheArchiveFolderSayingWhich`); no second list of left-out names (`LeftOutWork` removed).
3. Every case and sentence read from the contract by key; `Reason873` true. Note: the brief says `{KEPT}` is the path inside the working folder; the contract's `doneJoin` and the mac's 435 say the kept folder's own name, and that is what is built.
4. The copy is never removed while a left-out item is still in it: `WhenTheKeptFolderIsRefusedTheCopyStaysInStagingAndNothingIsSaid`.
5. The tests-first commits compile; red tests named above.
6. Every must-fail `old` is ASCII and once at the head (checked by script).
7. No run left going; VM B's lock was mine and is released; VM B parked.
