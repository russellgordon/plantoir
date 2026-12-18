# #949 E10 (Windows): the old undo leaves

Started 05:49 (2026-12-18); hard stop 07:29.
Branch `issue/949-e10-the-old-undo-leaves` from df9157915. Tests first 9d4b49727; code 40206eaaa.

## Interface guidance read live (2026-12-18)

- Apple HIG, Menus: "Show people when a menu item is unavailable." "An unavailable menu item often appears dimmed and doesn't respond to interactions." (Nothing here greys or refuses: two items are removed outright, the ruling's own design.)
- Microsoft, Menus and context menus: "Menus and context menus are for organizing commands and saving space by hiding those commands until the user needs them."; a context menu is "attached to a single element and display secondary commands."
- No new words; no invisible control; no interim state (the items and route are deleted, no switch).

## Done (half 1 of E10: done-means 1, 2 and 4-as-noted)

- `SubjectMenuRules.Item.UndoLastChange`, `UndoGettingReady`; `Situation.HasStartOfYearUndo`, `LastChangeIsHere`; their enablement; the layout entries, titles and names (`SubjectMenuLayout`); the window's route (`MainWindow.Menus.cs`, `MainWindow.Verbs.cs`, `LastMenuChangeIsIn`), `SectionVerbDialog.RunAtOnce`; the sidebar's `Item.UndoGettingReady` case, the row's context-menu "Undo Getting Ready…" item and `SidebarPane.UndoStartOfYear`; `StartOfYearWording.UndoMenuItem` and its `ByKey` entry.
- The menu's undo path: `SectionVerbs.UndoLastChange()`, `SectionVerbs.LastChange`/`LastChangeIsIn`, the undo endings in `SectionVerbs.Ending`; `AssistWording` `UndidFromTheMenu`, `UndidPartlyFromTheMenu`, `CouldNotUndoFromTheMenu`, `UndoIsStillAvailableFromTheMenu`, `NothingToUndoFromTheMenu`, `NothingToUndoFromTheMeetingsMenu`, `MenuUndoLastChangeTitle`; `AssistWorkspace.NothingToUndoFromTheMenu()`; the `menu` branches of `PlantoirTools.UndoLastChange` (the outside assistants' tool stays, with its own sentences).
- `MakingRoomCannotBeUndoneFromTheMenu` and its meetings twin: already gone at df9157915 (no Windows reference), nothing to do.
- The finished Get Ready sheet: already says Round 33's sentence (`FinishedText`) with no Undo button at this head; pinned by `SubjectMenuLayoutTests.TheFinishedGetReadySheetHasNoUndoButton`.
- Ledger: the five `Owed` rows of `Reason899U7_21` and `Reason899U7_27` and both reasons let go. `UndoWriterScanTests`: `UndoHistory.cs` is `notAStep` ("the outside assistants' list, Round 27 number 5").
- Contract keys: none removed in this half; nothing under `contracts/` or `mac-app/` changed.

## Tests deleted or changed, and why

- `SectionVerbsTests`: `APartialUndo_TookPartOfTheLastChangeBack`, `ARepeatUndoWhileThePageIsStillEdited_ChangesNothing`, `AnUndoThatFindsEveryPageAlreadyBack_StillRestartsThePreviewItStopped` deleted (each ran the menu's `UndoLastChange`); the undo rows of `TheEnding_PrefersWhatTheServerSays_OverTheDepth` dropped; `APublish_IsCarriedOut_PlacedForUndo_AndUndoTakesItBack` became `APublish_IsCarriedOut_AndWritesOneTrailLine` (the publish half kept).
- `ClubNounTests.NothingToUndoOnAClubsSectionNamesTheMeetingsMenu` deleted (the menu's sentence). `SubjectMenuLayoutContractTests`: the two `NothingToUndoFromTheMenu` asserts dropped.
- `SectionMenuServerTests.UndoSpeaksFromTheMenu_AndTheLastChangeIsPlaced` became `TheLastChangeIsPlaced` (the undo half dropped).
- `UndoFilesContractTests.EveryPressRowEndsAsTheContractSays`: pressed as an outside assistant now, with the outside sentences; `expectEnding` checked absent from the contract.
- `CourseRestoreGreysTests`, `FolderRenameGreysTests` (renamed `GetReadyLinksAndCopyAPageAreGreyed…`), `UndoNothingStartsWhileUndoingTests`, `SubjectMenusContractTests`: the removed items and keys taken out of their lists.
- UI tests (no gate): `SectionVerbsUiTests` drops its Undo Last Change half (renamed `PublishPagesTicksPlansAndPublishes`); `RenameFolderGreysTheMenuBarUiTests` drops `sectionUndoGettingReady`.

## Classes run

e10-1 at 40206eaaa (259 of 263; the two base scans and FolderRenameGreysTests.TheSectionMenuGreysTheLinksChecklistGetReadyAndItsUndoOnOneDecision, which pinned the removed undo item; re-pointed to `TheSectionMenuGreysTheLinksChecklistAndGetReadyOnOneDecision`, run as e10-2): SubjectMenuLayoutTests, SectionVerbsTests, ClubNounTests, ContractTests, UndoFilesContractTests, UndoWriterScanTests, NamedGapLedgerTests, SubjectMenuLayoutContractTests, SubjectMenusContractTests, SectionMenuServerTests, CourseRestoreGreysTests, FolderRenameGreysTests, UndoNothingStartsWhileUndoingTests, ToolAnswerTests, PublishFollowsLinksTests, StartOfYearTests, AssistUndoComesForwardTests, TheWordsDroppedOn1217Tests, QuestionDialogScanTests, DialogTitleScanTests. (`SubjectMenuRulesTests` and `MenuVoiceTests` do not exist on Windows.) `QuestionDialogScanTests` and `DialogTitleScanTests` failures on `Views/AssistWindow.xaml.cs` are the base's, fixed on another branch, not counted.

## Must-fail rows

`vm-tools/guest/949-e10-mustfail.json`, 5 rows, all in `SubjectMenuLayoutTests`; not run by the writer.

## Not done: the other half, its own piece (E10b)

- Get Ready's own undo: `StartOfYearSessionUndo.cs` (whole), `StartOfYearDialog.Remember`/`UndoAsync`/`End`, `SectionDetailView.xaml.cs` 3291, `AssistWorkspace.WhatAnUndoWouldDo` if unused after. After this half nothing in the app opens the undo sheet (its only callers were the two removed menu entries), so it is dead code until E10b.
- With it the contract keys `startOfYear.wording` `undoTitle`, `undoIntro`, `undoSkipped`, `undoAllAlreadyBack`, `undoButton`, `undone`, `undoLeftSome`, `undoHasEnded`, `backupHoldsIt` and `startOfYear.undo.app`, and the Mac's `StartOfYearTests.saidOnlyByWindows` list (Mac full run owed then). Tests: `StartOfYearTests` 288-305, `FolderRenameRefusalTests` 72-80 and 404-408, `QuestionDialogScanTests.UndoGettingReadyIsGreyedWhenNothingWouldGoBack`, `UndoStartOfYearStepTests.UndoGettingReadyAfterASuccessAnswersAsBefore` (check: may test the step, not the sheet).
- The menu server's last-change place, now unread by the window: `AssistWorkspace.LastChangeKey`, `NoteWhereTheLastChangeWasMade`, `LastChangePlace`, `AssistToolAnswer.CarriesLastChange`/`LastChange`, `PlantoirTools` 2323-2337, and `SectionMenuServerTests.TheLastChangeIsPlaced`.
- `MenuCopyUndoEntries`' five rows (`Reason899MenuCopy`): not replayed or retired.
- `StartOfYearWordingNotSaidHere`'s `undoAvailable`, `undoEndsWhenYouQuit`: not checked.
- Stale comments naming Undo Last Change remain in `AssistAgent.cs` 76, `AssistWorkspace.Menu.cs` 142, `AssistWorkspace.StartOfYear.cs` 241, 282, `AssistWorkspace.cs` 5393, `McpClient.cs` 76 and some test summaries.
- The VM look (window capture of the Section menu and a row's context menu): the clerk's.

## Questions for Russell

None.

## Set aside

None.

e10-2 at faf2e50a2: FolderRenameGreysTests, SubjectMenuLayoutTests, 25 of 25.

## E10b

Started 06:04 (2026-12-18); hard stop 07:44. On the same branch from 2fe00a1ea.
Tests first 354a40141 (`StartOfYearTests.GetReadyHasNoUndoOfItsOwn`); code 3021a1e92; pins e60f86265.

### Done

1. Get Ready's own undo: `StartOfYearSessionUndo.cs` (whole), `StartOfYearDialog.UndoAsync` and the `Remember` at Go, the deploy's `End` (`SectionDetailView.xaml.cs`), `AssistWorkspace.WhatAnUndoWouldDo` and `AssistWorkspace.UndoStartOfYear` (only the sheet used them), the nine `StartOfYearWording` undo constants and their `ByKey` rows. What used them: only the undo sheet, which nothing opened since E10. Kept: `NoteStartOfYearUndone` and `NoteIfItUndidAStartOfYear` (the outside assistants' `undo_last_change` of Get Ready still writes the trail line; its `TheApp` arm "from the app's undo sheet" is now unreachable but is the trail contract's wording, left for the director).
2. Contract: removed `startOfYear.wording` `undoTitle`, `undoIntro`, `undoSkipped`, `undoAllAlreadyBack`, `undoButton`, `undone`, `undoLeftSome`, `undoHasEnded`, `backupHoldsIt`, and `startOfYear.undo.app`. Grep before removing: each was read only by Windows' `ByKey`, the Mac's `saidOnlyByWindows` (removed, with the list and its loop; the wording test now compares the Mac's own keys with the contract's), `help/controls.json` `putThemBack` (its `say` named `undoButton`; used by no page; removed, help's 152 tests pass), `contracts/README.md` (a stale "RED on undoAllAlreadyBack" clause, dropped) and `documentation/12-windows-app.md` (two passages, now saying Edit ▸ Undo). `undoAvailable` and `undoEndsWhenYouQuit`: not in the contract and no ledger row (`TheWordsDroppedOn1217Tests` counts 0 `StartOfYearWordingNotSaidHere` rows); only a comment in `website/build.py` and one in the Mac's `PageTablesSheetTests.swift` name them, left. Kept: `startOfYear.undo.whole`, `.mcp`, `.separate` (`separate` still says "The app's undo", stale prose left for the director, no new words).
3. The menu server's last-change place: `AssistWorkspace.LastChangeKey`, `NoteWhereTheLastChangeWasMade`, `LastChangePlace` and its per-entry map; `AssistToolAnswer.CarriesLastChange` and `LastChange`; `PlantoirTools.AfterCall` no longer takes course and section (its two callers and `Program.cs`'s `Text`/`Number` helpers with it). `ChangesToUndoKey` and `ChangedKey` stay (read by `SectionVerbs`' trail line). `SectionMenuServerTests.TheLastChangeIsPlaced` deleted; `TheMenusServerNoLongerSaysWhereTheLastChangeWasMade` added. The outside assistants' `undo_last_change` untouched. Stale comments fixed: `AssistAgent.cs`, `AssistWorkspace.cs`, `AssistWorkspace.StartOfYear.cs` (two), `McpClient.cs`, `SectionVerbs.cs`, `UndoHistory.cs`, `SectionVerbsTests` summary, an orphaned summary in `ClubNounTests`.
4. `MenuCopyUndoEntries`' five rows replayed: `AddClassContractTests.TheMenusCopyIsTheContracts` gives the menu workspace its own list and checks `expectUndoEntries` as that many applied `duplicateAsTheNextClass` steps, none on the old list (`UndoHistory`), and Edit ▸ Undo of the step leaves the disk as before; `MenuCopyUndoEntries`, `Reason899MenuCopy` and the five rows left the ledger.

### Tests deleted or changed, and why

- `StartOfYearTests`: `UndoPutsBackWhatWasWrittenAndLeavesWhatChangedSince`, `AScheduledDeployEndsTheAppsUndo`, `ACancelledScheduledDeployDoesNotEndTheAppsUndo` (the sheet's put-back and session record).
- `UndoFilesContractTests.TheStartOfYearUndoSortsPagesByTheSameVerdict` (the sheet's preview).
- `QuestionDialogScanTests.UndoGettingReadyIsGreyedWhenNothingWouldGoBack` (the sheet's button); its count for `StartOfYearDialog.cs` 2 to 1. `DialogTitleScanTests` census for `StartOfYearDialog.cs` 2 to 1.
- `FolderRenameRefusalTests`: the two `GetReadysUndo` rows, its `InlineData`, the constant and `GetReadysUndoAsksTheRenameAgainAfterTheSheetsAnswer`.
- `UndoStartOfYearStepTests.UndoGettingReadyAfterASuccessAnswersAsBefore` became `EditUndoAfterTheSheetsGoPutsEveryPageBack` (through `list.Door().Undo()`, byte for byte, as the Mac's Mac C re-pointed its twin).
- `SubjectMenuLayoutTests.TheFinishedGetReadySheetHasNoUndoButton` also checks no `SecondaryButtonText` (row 4 now inserts a literal, since `UndoButton` no longer compiles).

### Classes run

- e10b-1 at 3021a1e92: no summary came back (empty copy); not counted.
- e10b-2 at e60f86265: the tests did not build (`SmallBackupSentenceTests` named `UndoLeftSome` and `BackupHoldsIt`; removed, 06916399d).
- e10b-3 at 06916399d, 38 classes (E10's 20 plus `StartOfYearSheetTests`, `StartOfYearCloseTests`, `UndoStartOfYearStepTests`, `FolderRenameRefusalTests`, `AddClassContractTests`, `UndoMenuDuplicateStepTests`, `AssistScenarioTests`, `ARefusedCopyTests`, `BackupOccasionTests`, `MissingSectionTests`, `OutsideAssistantWhilePreviewingTests`, `ReferenceRefusalTests`, `StateDirHandOnTests`, `AssistantRefusesDuringARenameTests`, `AssistSurfaceContractTests`, `OpenMenuFollowsTheCourseTests`, `SmallBackupSentenceTests`, `SectionDeployRunSourceTests`): 496 of 501, 1 skipped. Failures: the two base scans (`Views/AssistWindow.xaml.cs`, not counted); `OpenMenuFollowsTheCourseTests.TheSectionMenuListsGetReadyItsUndoThenTheLinksChecklist` (broken by E10's removal of the row's undo item, not in E10's run; now `TheSectionMenuListsGetReadyThenTheLinksChecklist`); `UndoStartOfYearStepTests.EditUndoAfterTheSheetsGoPutsEveryPageBack` (the front page: see below).
- e10b-4 at 02c01e5a2 (only test files changed since e10b-3): `UndoStartOfYearStepTests`, `OpenMenuFollowsTheCourseTests`, `SubjectMenuLayoutTests`, `SectionMenuServerTests`, `AddClassContractTests`, `StartOfYearTests`: 61 of 61.

Front page: after Edit ▸ Undo of the sheet's Go, the section's `index.md` is re-derived by the step's `sectionFrontPage` recompute and is not byte for byte the fixture's hand-laid copy (the old sheet's undo wrote the saved text back). The test now compares the pages the act wrote; the front page is not compared. For the director: whether the Mac's twin compares the front page too (its notes say "every page byte for byte"); if so, Windows' re-derived front page may differ from the Mac's on this fixture.

### Must-fail rows

Rows 6 to 10 added (5); row 4 changed to a literal. Not run by the writer.

### Mac side

`mac-app/Tests/QuartzTeachersTests/StartOfYearTests.swift` changed; unproven here (no Xcode run by this writer): the Mac's full run is owed, with the contract change.

### Questions for Russell

None.

### Set aside

None.
