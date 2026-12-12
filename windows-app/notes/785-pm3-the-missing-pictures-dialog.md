# #785 pm-3: the missing-pictures dialog (Mac)

Branch `issue/785-pm3-the-missing-pictures-dialog`, base `origin/dev` 4c9d8a990. Tests first f6c79dae2 (compiles, red).

## For PROGRESS

- Mac #785 pm-3 (2026-12-12): a restore from Backups that could not find some pictures shows ONE dialog in the Section menu plan sheet's shape (`PicturesMissingSheet`): `picturesMissingTitle`, `picturesMissing` (two paragraphs), the kept-files sentences as their own paragraph when files were kept, a read-only table with one column `picturesMissingColumn` ("Picture"), one row per picture as its folder inside Media and its name, Copy List (`copyListButton`) at the bottom left copying every row one per line, OK the default at the bottom right. No sentence names a picture; the backup alert is not shown as well. `picturesNotPutBack` and `onePictureNotPutBack` are retired.

## HIG

Read live 2026-12-12 (developer.apple.com, alerts.json, sheets.json, buttons.json):
- Alerts: "Append a custom view if it's necessary to provide additional information." "In informational alerts only, you can use "OK" for acceptance." "Always place the default button on the trailing side of a row or at the top of a stack." Followed: OK alone dismisses, the default, trailing.
- Sheets, macOS: "Present a sheet in a reasonable default size. ... In some cases, however, people appreciate a resizable sheet — such as when they need to expand the contents for a clearer view — so it's a good idea to support resizing." Followed: the plan sheet's `.presentationSizing(.fitted)`, `SheetGrowsToItsMinimum`, `flexibleTableHeight` (opens at its content, the table takes height added).
- A button that does not dismiss, at the leading edge: neither Sheets nor Buttons says anything about it directly. The nearest line is Buttons' help-button placement: "Dialog with dismissal buttons (like OK and Cancel): Lower corner, opposite to the dismissal buttons and vertically aligned with them." Copy List follows that placement: bottom left, in the row of OK.
- Keys: Return is OK (the default button, `.defaultButton(isEnabled:)`). Esc: the plan sheet's finished stage has no Cancel (`SectionVerbSheet.buttons`, `if model.stage != .finished`), so no button carries `.cancelAction` there; this dialog adds none either. Copy List has no shortcut (no HIG page read gives one; parked below). No invisible controls.

## The parts reused

All at `origin/dev` 4c9d8a990, copied, `SectionVerbSheet` unchanged:
- Frame: `Views/Section/SectionVerbSheet.swift` 804 to 834 (VStack 12, content stack with `.frame(maxHeight: .infinity, alignment: .top)`, `.padding([.horizontal, .bottom], 20)`, `.sheetTitle(_:)` from `Views/Helpers/SheetTitle.swift` 117, `SectionVerbSheet.width` (655) read, not copied, `SheetGrowsToItsMinimum(fitsItsContent: false)`, `.presentationSizing(.fitted)`).
- Text: 883 to 885 (`.fixedSize(horizontal: false, vertical: true)`).
- Table: `planRowsTable` 936 to 962 (no `selection:`, `.tableStyle(.bordered(alternatesRowBackgrounds: true))`, `.flexibleTableHeight` from `Views/Helpers/FlexibleTableHeight.swift` 21 with `ListTableMetrics.height(forRowCount:showsHeader:)` from `Views/CourseSettings/ListTable.swift` 50, `.help` on the cell, accessibility label and identifier).
- Buttons: 1186 to 1198 (`HStack`, `Spacer()`, the default), OK `AssistWording.menuDoneButton` (`Models/Assist/AssistWording.swift` 2544) with `.defaultButton(isEnabled:)` (`Views/Helpers/DefaultButton.swift` 54); Copy List before the `Spacer()`.
- Clipboard: `Views/Planning/PlanShareBar.swift` 201 to 202 (`clearContents`, `setString(_:forType: .string)`).

New: `Models/PicturesMissingReport.swift` (rows, `listToCopy`, `after(_:courseCode:)`), `Views/Backups/PicturesMissingSheet.swift`; `WorkspaceModel.picturesMissingAfterARestore`, set in `restoreBackup` where the kept sentence was set (the backup alert then stays nil); `SidebarView` `.sheet(item:)` beside the backup alert. `sentenceForWhatWasKept` keeps its name: it now says only what was kept, which is what its name says.

## For documentation 12

What Windows must do (the twin, merged in the same window):
- Contract `backups.restoreWholeCourse.wording`: ADDED `picturesMissingTitle` ("The course was restored, but some pictures are missing."), `picturesMissing` (two paragraphs joined by one blank line), `picturesMissingColumn` ("Picture"), `copyListButton` ("Copy List"). RETIRED `picturesNotPutBack`, `onePictureNotPutBack`. `joins` rewritten (the dialog), `backups.sharedMedia.restoreRule` and the refusal line of `backups.sharedMedia` (around line 1757) point at the dialog.
- Behaviour: after a whole-course restore with `PicturesNotPutBack` not empty, show one dialog (not the restored alert): title, message, kept sentences as their own paragraph when files were kept (the same text `WhatWasKept` gives today, minus any picture sentence), a read-only one-column table, one row per picture as its path inside Media (drop the leading `Media/`), in the order the restore hands them back; Copy List at the bottom left copies every row joined by a line break and does not close; OK, the default, bottom right, closes. No sentence names a picture. When nothing is missing, behave exactly as today.
- Turns red on Windows when this merges: see "For the director".
- `documentation/12-windows-app.md` 2871 and 2887 to 2889 describe the retired keys; the twin rewrites them.

## Must-fail lines

`windows-app/notes/785-pm3-missing-pictures-mustfail.json`, 6 rows, every `find` exactly once at head (checked by script).

## Runs

- Red, at f6c79dae2 (`.dd/run-red.log`, 7 tests, 5 red, 2 guards green):
  - `RestoreWholeCourseContractTests.swift:511: XCTUnwrap failed: expected non-nil value of type "String" - picturesMissingTitle` (and the other three keys)
  - `WholeCourseRestoreDoorTests.swift:656: testTheMissingPicturesAreRowsOfTheDialogNeverASentence : XCTUnwrap failed: expected non-nil value of type "PicturesMissingReport" - the dialog is shown`
  - `WholeCourseRestoreDoorTests.swift:687: testKeptFilesAndAMissingPictureShowOneDialog : XCTUnwrap failed: ... - the dialog is shown`
  - `WholeCourseRestoreDoorTests.swift:738: testTheCopiedListIsEveryRowOnePerLine : XCTAssertEqual failed: ("") is not equal to ("a.png ...`
  - `PageTablesSheetTests.swift:910: XCTAssertGreaterThanOrEqual failed: ("470.0") is less than ("559.5")`; `:911: XCTUnwrap failed: ... NSTableView - the pictures are not a table`
- Green (`.dd/run-green.log`): 58 classes (the brief's, the grep list, and every class reading a changed file as source text), 812 of 812 passed.

Test 6 measured: SwiftUI draws the dialog's buttons itself, so neither the hosted sheet nor a `TableHost` window holds an `NSButton`, and off screen no accessibility element either (both lists came back empty). The test therefore proves OK is the default by pressing Return in a `TableHost` and seeing `close` called, and reads the row's order (Copy List, `Spacer()`, OK) from the view's source. `SheetTitleScanTests.sheets` gains `PicturesMissingSheet` (23 sheets).

## Parked

- Copy List has no keyboard shortcut; none of the HIG pages read gives one. Should it have one (for example in the Edit menu's Copy while the dialog is open)?
- If a teacher presses Copy List, nothing on screen says the list was copied. Is that enough, or should the button say so?

## Set aside

- Several thousand missing pictures (already set aside by the ORDER): a teacher restores a backup made on a computer whose pictures never synced; the table would hold thousands of rows and scroll inside itself after 20.
- A settle sentence arriving while this dialog is open: a teacher restores, and another restore elsewhere finishes at the same moment; the backup alert would wait behind the sheet until OK.

## For the director

- Keys added: `picturesMissingTitle`, `picturesMissing`, `picturesMissingColumn`, `copyListButton`. Keys retired: `picturesNotPutBack`, `onePictureNotPutBack`. `joins`, `sharedMedia.restoreRule`, and the `sharedMedia` refusal line rewritten.
- Windows lines that read a retired key (turn red when this merges without the twin): `windows-app/Plantoir.Tests/RestoreWholeCourseContractTests.cs` 241, 242, 261 (and the test around them, 241 to 261) and 590 (`said.UnionWith(["picturesNotPutBack", "onePictureNotPutBack"])`); product `windows-app/Plantoir.Core/Models/RestoreWholeCourseWording.cs` 169 to 180 (`onePictureNotPutBack`/`picturesNotPutBack` wording, pinned by those tests).
- Both gates; needs the Windows twin in the same window. Documentation 09 updated (the 785b-6b paragraph).

## Self-check

1. One invariant; files: the brief's, plus `documentation/09-mac-app.md` (its stale 785b-6b paragraph) and these notes. 2. Tests-first commit compiles and was seen red (quoted). 3. Own classes and source readers only, once green; no gate, suite or UI class. 4. Must-fail rows written, every `find` unique, none run by me. 5. House style: no GCD, map, filter, reduce or `$0` in my lines; MARK sections in every type touched. 6. No interim state; no link code. 7. Contract rows pinned by `RestoreWholeCourseContractTests`; no undo rows touched. 8. Set aside filled.
