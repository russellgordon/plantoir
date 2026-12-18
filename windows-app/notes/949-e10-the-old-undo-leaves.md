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
