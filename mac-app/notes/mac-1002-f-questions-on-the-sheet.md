# Mac: five questions move to the question sheet, with rows (#1002 f, #1000)

CONTRACT COMMIT 380420cf8d742329c107049737eb9b5eaea8dfca PUSHED (branch issue/1002-f-questions-on-the-sheet; Windows piece 3b-1 starts from it).

Started 13:52, hard stop 17:12, 2026-12-23.

## What changed
- Five questions are asked in `FactsQuestionSheet`, no longer in system alerts, each with one sentence and its facts as rows (R43-86, R43-92): Restore from Backup (both forms), Stop Sharing, removing a downloaded assistant, removing an assistant Plantoir set up. Nothing is red, nothing is the default; Return answers nothing, Escape and Command-Period are Cancel.
- The restore question for a backup made for one section has three plain buttons: Cancel, Restore Whole Course, Restore Section N (R43-83; it replaces the ruling of 2026-11-13 that Restore Section N was the default). `FactsQuestion.otherAction` with `FactsQuestionSheet.otherGoAhead`; both must be given, or there is no third button.
- The colon after a label is drawn in one place, `FactsQuestionFacts`. Contract labels carry none, and VoiceOver reads "label, value".
- `BackupRestoreQuestion` is worked out once, when `backupRestoreRequest` is set, so nothing in the sheet changes while it closes.
- `WorkspaceModel.courseBeforeARestore(of:)` replaces `wholeCourseRestoreConfirmation(for:)`: listed, folder not listed, no folder (no row).
- The pictures-only paragraphs (`mediaIsAlwaysIncluded`) were never in the alert, so nothing was kept from them.
- Remove Token (`DeployTokenRows.swift`) is batch 3d's and was not touched.

## Apple's guidance relied on (read live 2026-12-23)
- Alerts: "alerts display a title, optional informative text, and up to three buttons"; "If you want to encourage people to read an alert and not just automatically press Return to dismiss it, avoid making any button the default button"; "Cancel buttons are typically on the leading side of a row"; "Use the destructive style to identify a button that performs a destructive action people didn't deliberately choose."
- Buttons: "When you use buttons of the same size to offer two or more options, you signal that the options form a coherent set of choices."
- Sheets: read; nothing there decides more than the above.

## Measured
- Three equal buttons cut "Restore Whole Course" off (140 points each, it needs about 164). So with three, the two that go ahead are as wide as their words need and Cancel takes the rest; the sheet's width is unchanged, and two-button questions are drawn as before. `QuestionKeysTests` compares each button with its natural width.
- SwiftUI's buttons and rows in a test sheet are read and pressed through `AccessibilityTree`; `NSButton` titles and AppKit's `accessibilityChildren()` see nothing of them.
- An alert raised by an answer still shows once the sheet has closed (`testAnAlertRaisedByAnAnswerShowsAfterTheSheetCloses`): a restore refused at once says so.
- Seen red: the colon taken out, and the middle answer no longer marking itself answered (Cancel then ran after it).
