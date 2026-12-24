# Windows says and offers what the Mac does: the faults the Help review found

Branch `fix/win-parity-from-help` from `origin/int/74-fifteenth-window` 0e530c6fc. Started 13:12, 2026-12-24; hard stop 15:02. WRITTEN, NOT BUILT. Source: `vm-tools/briefs/2026-12-24-review-help-windows-passages.md`, F1 to F6. Reviewed (`vm-tools/briefs/2026-12-24-review-win-parity.md`); its findings are fixed below, with four sentences moved into `contracts/` and read by both apps. `origin/int/74-fifteenth-window` with #1031 is merged.

## Fixed

- **F1, folder lists** (`FormBuilders.StringListEditor`; Course Settings and New Course). A row has a right-click menu: Rename… where renaming is offered, a divider, Remove. Remove is left out for what the course needs, while − stays greyed (ruling 209.24K). The menu acts on its own row, not on the selected one. Shift+F10 and the Menu key open it on the row with the keyboard. A double-click on a row renames; on the row's own buttons it does nothing more. File lists have Remove only, and New Course has no Rename, as on the Mac.
- **F2, class dates** (`ClassDatesDialogWords.Plan`, `SectionScheduleDialog.cs`). After the dates are read: where they came from, what they replace, or that nothing would change. The plan follows the "Where these came from" box as it is typed in.
- **F3, Schedule a deploy** (`SidebarPane.xaml.cs`, `AskWhenToDeploy`; `ScheduledDeploy.cs`). The label "Deploy at"; what a PC asleep then does (the sentence the assistant's plan already said, now one function for both); what goes out (the Mac's sentence, true here: the run builds first unless nothing changed, #799).
- **F4, New Course** (`NewCourseDialog.cs`). Advanced, folded, last after Footer, holding Language and region.
- **F5, a club's settings** (`CourseSettingsView.xaml.cs`). The locked rows are a part of their own, Class Pages, before Deploying.

The words "Advanced", "Class Pages" and "Meeting Pages" are held to `help/controls.json`, which now names the Windows words for the six entries that said Windows had none.

## After the review

- **HIGH and L1, Schedule a deploy.** A `ContentDialog` cuts off what does not fit. The order is now the Mac's: day, time, the reason Schedule is grey, Netlify's note, then the words, in the one scroller. `DialogScroller.KeepTheRestOnScreen` gives that scroller what the window leaves (`PlanTableLayout.LeftToScroll`). Tab reaches it, so the arrow keys scroll it. The time is named "Deploy at" too.
- **M1, Class Dates.** The form is the scroller, by the same helper; the day-first question and the plan stand under it, whole. A long list of refused lines scrolls in its own.
- **M2.** `ScheduleReading.CameFrom` follows `schedule-rules.json` → `whereTheyCameFrom`. The source box opens empty, a chosen file's name goes in and comes out with the file, and the teacher's own words are never changed.
- **M3.** The asleep sentence takes the course's noun through #1031's helper, `ClassPageSchemes.Say`, in the dialog and the plan; on the Mac through `couldBeWellAfterTheClass(noun:)`. The merge also made a club's locked rows "Meeting Pages", as the Mac now says.
- **M4.** `assist-wording.json`: `classDatesCameFrom`, `classDatesReplace` and its two forms. `shared-rules.json`: `scheduledDeployRefusals.planClosing`. The Mac's sentences are unchanged.
- **M5.** "off or asleep", ruling 211.19A's words.
- **L2.** After Remove the keyboard goes to the table, or to + when the table is empty. **L4.** A window test opens the sidebar's menu on a backup. **L6.** Five Help pages follow.
- **L3, left.** New Course greys nothing before a code is typed, the whole form; its own piece of work.

## Not faults

- **F6, Restore on a backup's or archive's row.** Already left out: every row menu that can grey ends its opening in `LeaveOutWhatCannotBeUsed` (`SidebarPane.Menus.cs`), which hides each item greyed at that moment. The review read only the line that greys it. Open in Obsidian goes the same way. Nothing changed; a must-fail row pins it.
- **A working folder that was never one** (the director's seventh). The Mac is silent too, on purpose: `WorkspaceModel.reloadCourses`, "Not a working folder: keep the picker up, no error". Nothing built.

## For the owner

- F2 in a folder list still renames the COURSE: ruling 213.8 gives that key to Rename, wherever the menu item acts. File Explorer would rename the row. Left as ruled.
- Seen in passing, not touched: a Google Sheet with more than one column is read a whole row at a time here, where the Mac takes each row's first field; and Class Dates offers .xlsx files that the reader then refuses.

## Microsoft's guidance

Read live: "Dialogs" (says nothing of a dialog too tall for its window; its buttons stay in view), "Menus and context menus" and "Collection commanding" (every command for an item is in its context menu, whatever the input). Not found there, from memory: F2, the Menu key and Shift+F10.

## For the clerk

Build app and tests, then: `ListTablesSourceTests`, `SameWordsAsTheMacTests`, `WizardWordingTests`, `ClubNounTests`, `ScheduledDeployTests`, `SharedRuleContractTests`, `HarnessSourceRuleTests`, `OpenMenuFollowsTheCourseTests`, `PlaceholderFieldNamesSourceTests`, `DialogFirstFocusTests`, `DefaultButtonScanTests`, `ContractTests`, `ClubShortLabelTests`, `ScheduleRulesContractTests`, `SectionScheduleCalendarTests`, `ClubWordsTests`, `RollOverLastStepTests`, `AssistTests`, `DateTextTests`, `DialogTitleScanTests`, `QuestionDialogScanTests`, `DialogDeferralRuleTests`, `SharedStateScanTests`, `RefusedEntryTests`, `ClubWizardTests`, `WizardSkeletonToggleTests`, `SettingsAutosaveTests`, `FolderRenameButtonsTests`, `FolderRenameShownTests`, `FolderRenameRefusalTests`, `ConfirmationFolderGuardTests`, `UndoDeployLaterStepTests`, `KeptDownloadsReportTests`.

Window tests: `DialogsAtTheSmallestWindowUiTests` (new, 900 x 600), `ListTablesUiTests`, `AllBackupsUiTests` (new: `ABackupsRowInTheSidebarLeavesRestoreOutWhileACopyIsMade`), `MarksPoolRemovalUiTests` (new: `AFoldersRowHasAMenuAndADoubleClickRenames`), `ClassDatesPressesUiTests` (new: `ThePlanSaysWhereTheDatesCameFromAndWhatTheyReplace`, `ASheetsDatesSayTheyCameFromASheetAndWhichWayRoundTheyAre`), `NewCourseWizardUiTests` (new: `AdvancedFoldsDownToLanguageAndRegion`), `ClubSettingsUiTests`, `MenuBarUiTests`, `PublishingDestinationsUiTests`, `CourseSettingsAutosaveUiTests`.

Must-fail rows: `vm-tools/guest/winparity-mustfail.json` (27; rows 13, 14, 17, 20, 21, 26 and 27 are window tests).

## Help

`course-folders`, `schedule-deploy`, `new-course`, `club` and `course-settings` now say what Windows does. `class-dates` was true once the plan was built. `right-click-menus` line 39 and `working-folder` are true as they stand.
