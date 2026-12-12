# #912 night 3w: a restore that could not find some pictures shows them in a table with Copy List

The Windows twin of #785 pm-3 (`windows-app/notes/785-pm3-the-missing-pictures-dialog.md`). One invariant: after a restore from Backups that could not find some pictures, ONE dialog: `picturesMissingTitle`, the two paragraphs of `picturesMissing`, the kept-files paragraph when files were kept, a read-only list headed `picturesMissingColumn` with one row per picture inside Media in the restore's order, Copy List bottom left (copies every row, one per line, does not close), OK the default bottom right. No sentence names a picture.

## Base

`origin/issue/785-pm3-the-missing-pictures-dialog` 43e97058e (pm-3, reviewed clean). Branch `issue/912-n3w-the-missing-pictures-dialog`. Tests first d5b104fba (seams: the four constants empty, `PicturesMissingReport` with no rows); product e8687015f; census f664f3a5c; UI fixture e0a3ce3dc, 1b5580445.

## Mac files copied

- `mac-app/QuartzTeachers/Models/PicturesMissingReport.swift` -> `Plantoir.Core/Models/PicturesMissingReport.cs` (`Pictures`, `KeptFiles`, `Title`, `Message`, `ColumnHeading`, `ListToCopy`, `After(restored, course)`).
- `RestoreWholeCourseWording.swift` (pm-3): the four constants; `WhatWasKept` without its pictures clause; `OnePictureNotPutBack` and `PicturesNotPutBack` retired (`PathInsideMedia` stays, the report uses it).
- `Views/Backups/PicturesMissingSheet.swift` -> `Plantoir/Views/PicturesMissingDialog.cs`, shown from `SidebarPane.RestoreWholeCourse` in place of the restored alert when `PicturesMissingReport.After` is not null, through `ShowWhenTheSlotIsFree` (waits for a dialog holding the slot, never dropped, as the restored alert did).

## HIG

Read live 2026-12-12 (alerts.json, buttons.json); lines as pm-3's notes quote them:
- Alerts: "Append a custom view if it's necessary to provide additional information." "Always place the default button on the trailing side of a row or at the top of a stack." Followed: OK, the default (Enter), trailing.
- Buttons: "Dialog with dismissal buttons (like OK and Cancel): Lower corner, opposite to the dismissal buttons and vertically aligned with them." Followed: Copy List at the leading end of the same row.
- No invisible controls: Copy List is a visible button with no key of its own; Escape closes as OK (the ContentDialog's Close button), the Windows contract line.

## Where Windows differs

- The dialog is a `ContentDialog`: Copy List is its secondary button (the left of the row, since there is no primary), cancelling its own close (`args.Cancel = true`); OK is the close button and `DefaultButton = Close`. The list copies the plan table's look (`SectionVerbDialog` 885: `ListView`, `SelectionMode.None`, border `PageTableLayout.TableBorder`, corner 4, `CardStrokeColorDefaultBrush`, rows `PlanTableLayout.RowPitch` with `PageTableLayout.RowPadding`, tooltip with the whole text); `SectionVerbDialog` itself was not reusable for a list outside the Section menu and is unchanged. The column heading sits above the `ListView` inside one border (the review's LOW 2), so only the rows scroll and "Picture" stays in view; the list's automation name is the heading, as the Mac's VoiceOver name.
- Clipboard: `DataPackage.SetText` plus `Clipboard.SetContent` and `Flush` (so the text survives the app closing). Rows are joined by `Environment.NewLine` ("\r\n"), the review's LOW 1: CR-LF ends each line of clipboard text by Windows' own convention (CF_TEXT), and classic edit boxes run LF-joined lines together; the Mac joins by "\n", which the contract ("one picture per line") allows.

## Runs

VM A, after `912-w8a-full-fetch.ps1`. Tests first d5b104fba: 7 red of 617 (the three report tests, the three contract tests, `ARestoreWithAPictureMissingShowsItAsARow`); the guards green. Head (census fix f664f3a5c, UI fixture 1b5580445): my classes plus every source-scan class, 86 classes in two filtered runs, 617 + 712 passed, 0 failed (`DialogTitleScanTests.EveryDialogIsCounted` was red until the census row). UI, under `runs/SCREEN.lock`: `PicturesMissingDialogUiTests` 1 of 1 passed at 1b5580445; `WholeCourseRestoreUiTests.ARestoreThatKeptWhatWasInTheFolderSaysWhereInTheRestoredAlert` passed (the guard: all pictures found, the restored alert as before). The UI test's fixture at d5b104fba named a section backup and is not the red proof; the red for the dialog is must-fail R3.

## Review lows (912-G)

LOW 1 CR-LF (`TheCopiedListIsEveryRowOnePerLine` now expects "\r\n"; must-fail R2's `old` moved to the `Environment.NewLine` line); LOW 2 the heading pinned above the list; LOW 3 `PicturesMissingReportTests.OkIsTheDialogsDefaultButton` reads the dialog's initializer for `DefaultButton = ContentDialogButton.Close`. The review's set-aside (a clipboard held by another program) is parked for Russell; nothing built.

## Must-fail rows

`vm-tools/guest/912-n3w-mustfail.json`, three rows, each `old` once at e8687015f: R1 `WhatWasKept` names the pictures again; R2 the copied text joins with ", "; R3 Copy List closes the dialog (a UI row: win-proof.sh runs no UI rows, so run by hand under SCREEN.lock).

## Set aside

None new beyond pm-3's two (thousands of rows; a settle sentence arriving while the dialog is open).

## Parked

pm-3's two stand for Windows too: a shortcut for Copy List; no sign the list was copied.

## Self-check

Tests-first commit built in VM A; the retired keys read nowhere in `windows-app/` (`git grep -n "onePictureNotPutBack\|picturesNotPutBack" -- 'windows-app/Plantoir*'`: only the retired-key test and `RestoreSwap`'s field of that name); `contracts/` and `mac-app/` untouched; must-fail rows ASCII, each `old` once; no interim sentence; edge cases only above.
