# On Windows a message that reports a problem has no symbol (rulings 219.4, 221.3)

Written 2026-12-24 with no machine: **written, not built**. Base: int/74 at e5e57cebd, WITHOUT `issue/1139-real-presses`: nothing here needs it. (The first branch, `issue/219-no-icon-on-windows`, held it and is replaced by `-2`.)

**Invariant: on Windows no message that reports a problem has a symbol or picture before its sentence.**

Seven places:
1. `SectionVerbDialog.ShowThatItStopped`: the title is the dialog's own; the red circle and `Glyphs.Problem` are gone.
2. to 5. `ShowThatTheBackupStopped` and the three `ShowThatTheSaveStopped` (`SectionVerbDialog`, `LinksChecklistDialog`, `StartOfYearDialog`): no picture. `FactsQuestionDialog.Body` takes `reportsAProblem`, with no default, so each caller says which it draws.
6. `PlanShareDialog.MakeNotice`: the bold sentence, then a paragraph each. The InfoBar spoke as it opened, so the dialog now tells Narrator the same words itself.
7. `DeployFolderPicker`: the message box has no icon. Without one Windows plays its plain sound, not the exclamation.

Kept: the picture beside every question; the planning bar's banner and its sign; the cross or tick on the outcome line of a run that has ended (`TaskProgressView`, `PlanShareDialog.MakeEnded`: a question with the owner); the one mark at a box that refuses an entry.

The contract's `problemMessages.messages` are the mac's alerts. The quit question has two forms here: with two or more kinds of work under way it is a question with facts and keeps the picture. The table's `appliesTo` leaves question sheets out; the scan names it as its one exception.

**Owed by the Mac:** 221-B and 221-E. When each lands, it takes "the Mac still…" out of the contract's `whenItCannotFinish.note` and `stillOpenSheet.rule`.

No place was in a file another writer holds.

Read live 2026-12-24: Microsoft, Dialog controls (nothing there asks for an icon; "If a dialog title is used, use the content area to provide more detail") and InfoBar ("By default, an icon will be visible"; "If no Severity is set, the default informational styling is applied"), so a bar with no severity would still draw a sign.

**For the clerk.** Build the app and the tests. Unit classes: `QuestionDialogScanTests`, `DialogTitleScanTests`, `SaveThatStoppedTests`, `BackupStoppedTests`, `DeployFolderTests`, `PlanShareDialogStepTests`, `PlanShareWindowContractTests`, `StoppedSharesOwedTests`, `SectionRowMarkTests`, `RollOverLastStepTests`, `LinksChecklistRefusedCopyTests`, `StartOfYearTests`, `StartOfYearCloseTests`, `StartOfYearSheetTests`, `ARefusedCopyTests`, `SharedStateScanTests`, `SameWordsAsTheMacTests`, `DialogLineTests`, `RefusedEntryTests`, `ContractTests`. Once #1139 is in the same tree, its three as well: `HarnessSourceRuleTests`, `RealPressRuleTests`, `RealPressUiTests`. Window classes: `SectionVerbsUiTests`, `QuestionDialogKeysUiTests`, `StartOfYearRestoreOfferUiTests`, `PlanShareUiTests`. Must-fail: `vm-tools/guest/221-d-win-mustfail.json`, 9 rows, all `QuestionDialogScanTests`.

**To look at on a screen:** the rollover that stopped (title, then two paragraphs); the unit plans' notice at the end of a run, which no window test reaches.
