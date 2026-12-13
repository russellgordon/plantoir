# #912 n7w2: the missing-pictures dialog is one dialog; Copy List over a held clipboard shows nothing

Russell, 2026-12-13, round 11 M4: "Just make this one dialog, custom if necessary, that has a button to copy the list and separately to close the dialog." Asked what to show when another program holds the clipboard and the copy fails: SHOW NOTHING.

## Premise found on `dev` (aaf3f727b)

`Views/PicturesMissingDialog.cs` already was that shape: one `ContentDialog`, Copy List the secondary button (copies, `args.Cancel = true`, the dialog stays), OK the close button and the default, Escape closes it; `PicturesMissingDialogUiTests.TheDialogListsTheMissingPictureAndCopyListLeavesItOpen` pins Copy List left of OK, the copy, and OK closing. What was wrong: Copy List called `Clipboard.SetContent` and `Clipboard.Flush()` with no catch. While another program holds the clipboard open they throw `COMException` (CLIPBRD_E_CANT_OPEN, 0x800401D0), unhandled on the UI thread, and Plantoir closes.

## What changed

- `Plantoir.Core/Models/ClipboardCopy.cs` (new; the seam from the stopped 7w): `IClipboardWriter` and `ClipboardCopy.CopyAsync`, which tries 5 times 100 ms apart (round 7 Q7's "retry for a moment", which M4 did not undo) and returns false, never throws.
- The dialog copies through it, greys Copy List while it tries (so a second press cannot start a second round) and gives the keyboard focus back to Copy List if it had it. Nothing is shown when the copy fails. OK keeps its title, "OK", the Mac's `menuDoneButton` (pinned by `PicturesMissingReportTests.OkIsTheDialogsDefaultButton`).
- No trail line: the Mac's `PicturesMissingSheet.copy` writes none.
- Dropped from 7w: the TeachingTip, its focus and Escape handling, and its words (`copyListFailedTitleOnWindows`, `copyListFailedOnWindows`, never on `dev`). No contract change.

## HIG (alerts, read 2026-12-13)

- "Avoid using an alert merely to provide information. People don't appreciate an interruption from an alert that's informative, but not actionable." A failed copy says nothing, as ruled.
- "Always place the default button on the trailing side of a row": OK, the default, stays at the right; Copy List at the left. Escape closes it (HIG: "Pressing Escape (Esc) … cancel an onscreen alert").
- "Avoid using OK as the default button title unless the alert is purely informational": the dialog is informational; OK is the Mac's title.

## Tests

- `PicturesMissingCopyTests` (unit, new): a refusal twice then a copy; a clipboard held through every try returns false and never throws; a working copy is tried once; a source read that the dialog is one `ContentDialog` with Copy List, OK as close and default, `args.Cancel`, copying through `ClipboardCopy.CopyAsync`, and no `TeachingTip`, `InfoBar`, `Flyout`, `ShowAsync` or primary button.
- `PicturesMissingDialogUiTests.CopyListWhileTheClipboardIsHeldShowsNothingAndTheDialogStays` (UI): the test holds the clipboard open, presses Copy List, waits for it to be greyed and usable again, then the one dialog and its row are still there and no other OK is on screen; with the clipboard free Copy List copies; Escape (a real key) closes the dialog.
- Must-fail rows: `vm-tools/guest/912-n7w2-mustfail.json` (N5 is UI).

No Mac issue: the Mac's pasteboard does not refuse a copy this way.
