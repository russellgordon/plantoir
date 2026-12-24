# Windows says and offers what the Mac does: the faults the Help review found

Branch `fix/win-parity-from-help` from `origin/int/74-fifteenth-window` 0e530c6fc. Started 13:12, 2026-12-24; hard stop 15:02. WRITTEN, NOT BUILT. Source: `vm-tools/briefs/2026-12-24-review-help-windows-passages.md`, F1 to F6. No change under `contracts/`, no Mac change.

## Fixed

- **F1, folder lists** (`FormBuilders.StringListEditor`; Course Settings and New Course). A row has a right-click menu: Rename… where renaming is offered, a divider, Remove. Remove is left out for what the course needs, while − stays greyed (ruling 209.24K). The menu acts on its own row, not on the selected one. Shift+F10 and the Menu key open it on the row with the keyboard. A double-click on a row renames; on the row's own buttons it does nothing more. File lists have Remove only, and New Course has no Rename, as on the Mac.
- **F2, class dates** (`ClassDatesDialogWords.Plan`, `SectionScheduleDialog.cs`). After the dates are read: where they came from, what they replace, or that nothing would change. The plan follows the "Where these came from" box as it is typed in.
- **F3, Schedule a deploy** (`SidebarPane.xaml.cs`, `AskWhenToDeploy`; `ScheduledDeploy.cs`). The label "Deploy at"; what a PC asleep then does (the sentence the assistant's plan already said, now one function for both); what goes out (the Mac's sentence, true here: the run builds first unless nothing changed, #799).
- **F4, New Course** (`NewCourseDialog.cs`). Advanced, folded, last after Footer, holding Language and region.
- **F5, a club's settings** (`CourseSettingsView.xaml.cs`). The locked rows are a part of their own, Class Pages, before Deploying.

The Mac's sentences in F2 and F3 and the words "Advanced" and "Class Pages" are in no contract. They are copied from the Mac's Swift source or `help/controls.json`, and tests hold them there. `help/controls.json` now names the Windows words for the five entries that said Windows had none.

## Not faults

- **F6, Restore on a backup's or archive's row.** Already left out: every row menu that can grey ends its opening in `LeaveOutWhatCannotBeUsed` (`SidebarPane.Menus.cs`), which hides each item greyed at that moment. The review read only the line that greys it. Open in Obsidian goes the same way. Nothing changed; a must-fail row pins it.
- **A working folder that was never one** (the director's seventh). The Mac is silent too, on purpose: `WorkspaceModel.reloadCourses`, "Not a working folder: keep the picker up, no error". Nothing built.

## For the owner

- F2 in a folder list still renames the COURSE: ruling 213.8 gives that key to Rename, wherever the menu item acts. File Explorer would rename the row. Left as ruled.
- The Mac says "asleep or switched off" of a deploy's time; the PC's sentence says only "asleep". Saying it of a PC switched off would be a new sentence, so it was not written.

## Microsoft's guidance

Read live: "Menus and context menus" and "Collection commanding" (every command for an item is in its context menu, whatever the input). Not found there, from memory: F2, the Menu key and Shift+F10.

## For the clerk

Build app and tests, then: `ListTablesSourceTests`, `SameWordsAsTheMacTests`, `WizardWordingTests`, `ClubNounTests`, `ScheduledDeployTests`, `SharedRuleContractTests`, `HarnessSourceRuleTests`, `OpenMenuFollowsTheCourseTests`, `PlaceholderFieldNamesSourceTests`, `DialogFirstFocusTests`, `DefaultButtonScanTests`, `ContractTests`, `ClubShortLabelTests`.

Window tests: `MarksPoolRemovalUiTests` (new: `AFoldersRowHasAMenuAndADoubleClickRenames`), `ClassDatesPressesUiTests` (new: `ThePlanSaysWhereTheDatesCameFromAndWhatTheyReplace`), `NewCourseWizardUiTests` (new: `AdvancedFoldsDownToLanguageAndRegion`), `ClubSettingsUiTests`, `MenuBarUiTests`, `PublishingDestinationsUiTests`, `CourseSettingsAutosaveUiTests`.

Must-fail rows: `vm-tools/guest/winparity-mustfail.json` (11).

## Help pages that can now be finished

`course-folders`, `class-dates`, `schedule-deploy`, `new-course`, `club` (and `course-settings`, for Class Pages). `right-click-menus` line 39 is true as it stands. `working-folder` is true: both apps are silent.
