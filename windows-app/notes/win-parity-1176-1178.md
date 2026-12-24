# Windows does what the Mac does: New Course, class dates, the links checklist

Branch `fix/win-parity-1176-1178` from `origin/int/74-fifteenth-window` 124bfef09. Started 15:03, 2026-12-24; hard stop 16:43. WRITTEN, NOT BUILT, on either platform (the three Mac test files were parsed only). No Mac product file is changed. All three premises held.

## #1178, the date on each row of the links checklist

- **Mac reference:** `LinksChecklistSheetModel.secondLine(for:)` and `dateLine(for:)`, `Views/Section/LinksChecklistSheet.swift`.
- **Changed:** `LinksChecklistSheet.SecondLine` and the new `DateLine` (`AssistWorkspace.LinksChecklist.cs`). The offer's `claimedBy` and `firstClass` are read now (`LinksChecklist.cs`). The date comes first, then where the page is linked from. A page first used in a hidden class says so only while its own tick is off. "datedByTheBuild" says "has the same date as", not "keeps the date it has". A club says ruling 221.14's words.
- **Contract:** `shared-rules.json` → `linksChecklist.rowSays` (10 cases).

## #1176, New Course before a code is typed

- **Mac reference:** `hasChosenCourse` and each `.disabled(!hasChosenCourse)`, `Views/Wizard/NewCourseWizardView.swift`. The province, the code and the choice to keep the course for reference stay live.
- **Changed:** `NewCourseDialog.cs`: everything after the reference choice is built by `BuildBelowTheCode` and held in one `ContentControl`, greyed by `NewCourseAnswers.ACourseIsNamed`. A control greyed for its own reason stays greyed once the rest is live.
- **Microsoft's guidance**, read live: `Control.IsEnabled` ("A control inherits the IsEnabled property from its parent control"; a disabled control takes no focus and is not in the tab order) and "Forms" (says nothing of a field that waits for another). Labels and captions, which are plain text, keep their colour, as beside every greyed control in this app.
- **Contract:** `shared-rules.json` → `wizard.belowTheCode` (6 cases).
- Two window tests used the form before a code; they type one first now.

## #1177, class dates from a Google Sheet or a file

- **Mac reference:** `Models/SectionScheduleSource.swift` (`firstField(inCSVRow:)`, `looksLikeHTML`, `read(fromFileAt:)`, `Problem.sentence(noun:)`) and `readableFileTypes` in `Views/Section/SectionScheduleSheet.swift`.
- **Changed**, `SectionScheduleSource.cs` and `SectionScheduleDialog.cs`:
  1. A sheet's row is read as a .csv row is: its first filled cell. A comma inside quotation marks no longer ends the cell, in either.
  2. Only .csv and .ics are offered and read (.xlsx, .txt and "any file" are gone from the picker), and the line beside Choose a File says so.
  3. Google's sign-in page is recognised and the teacher is told the sheet is not shared. The answer is read whatever its status, as the Mac does.
  4. The sentences for a file that cannot be read, a calendar with no events and a failed fetch are the Mac's.
  5. Not one of the issue's three, same reader: a two-digit year is refused, as on the Mac, where Windows guessed the century; and a day that does not exist (31/02) gets the contract's own refusal.
- **Contract:** `schedule-rules.json` → `files`, `problems`, `refusedForms`, `rowsWithSeveralColumns` (4 cases), `sheetsNotShared` (3 cases). The six sentences are the Mac's, copied from Swift word for word; no contract held them before.
- **Microsoft's guidance**, read live: `FileOpenPicker.FileTypeFilter` (an extension with its full stop, or "*" for any).

## For the Windows clerk

Build app and tests, then: `LinksChecklistNamingContractTests`, `LinksChecklistPublishContractTests`, `LinksChecklistGateContractTests`, `LinksChecklistWordingContractTests`, `LinksChecklistShowingTests`, `LinksChecklistRefusedCopyTests`, `UndoLinksChecklistStepTests`, `KeptPagesNotListedTests`, `DeclinedPagesAreNamedTests`, `ClubWordsTests`, `ClubNounTests`, `NewCourseAnswersTests`, `WizardWordingTests`, `WizardSkeletonToggleTests`, `WizardSkeletonLabelTests`, `ClubWizardTests`, `ClubShortLabelTests`, `ReferenceCreationTests`, `ReferenceNameTakenTests`, `RefusedEntryTests`, `ItemProtectionTests`, `TerminologyAndContentTests`, `PickerEscapeTests`, `DefaultButtonScanTests`, `QuestionDialogScanTests`, `DialogTitleScanTests`, `DialogFirstFocusTests`, `PlaceholderFieldNamesSourceTests`, `SameWordsAsTheMacTests`, `SharedStateScanTests`, `ListTablesSourceTests`, `ScheduleRulesContractTests`, `SectionScheduleCalendarTests`, `ContractTests`.

Window tests: `NewCourseWizardUiTests` (new: `WhatIsBelowTheCodeIsGreyedUntilACodeIsTyped`; changed: `AdvancedFoldsDownToLanguageAndRegion`, `TheGroveSwitchStandsAloneAndNeverGivesAClubACurriculumFolder`), `NewCourseClubBoxUiTests`, `NewReferenceCourseUiTests`, `QuestionDialogKeysUiTests`, `PublishingDestinationsUiTests`, `ClassDatesPressesUiTests`, `LinksChecklistUiTests`.

By eye, once: with no code typed, the mouse wheel over New Course's greyed parts still scrolls the form.

Must-fail rows: `vm-tools/guest/winparity2-mustfail.json` (14; row 8 is a window test).

## For the Mac clerk

New tests, never compiled: `LinksChecklistFollowingTests.testARowSaysTheDateItsPageWillHave`; `ReferencePanelTypingTests.testWhatIsBelowTheCodeIsGreyedUntilACodeIsTyped`; `SectionScheduleSourceTests` `testTheFirstFilledCellOfEachRowIsTheDate`, `testAWebPageIsASheetThatIsNotShared`, `testTheFilesReadAndTheProblemsSaidAreTheContracts`. Run those three classes whole, with `ScheduleRulesContractTests`, `ClubWordsTests` and `SharedRulesContractTests`.

## Set aside (edge cases, not built)

- Numbers with spaces round the slashes ("8 / 9 / 2026") are read on Windows and refused on the Mac.
- An offer row whose `why` neither app knows: the Mac drops the row, Windows shows it with no date part. The build writes no such value.
