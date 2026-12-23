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
- Buttons: "When you use buttons of the same size to offer two or more options, you signal that the options form a coherent set of choices. By contrast, placing two buttons of different sizes near each other can make the interface look confusing and inconsistent." The three-button row departs from this by a few points of width, never of height: equal buttons cut "Restore Whole Course" off in the sheet's one width, and a button whose words cannot be read is worse.
- Sheets: read; nothing there decides more than the above.

## Measured
- Three equal buttons cut "Restore Whole Course" off (140 points each, it needs about 164). So with three, the two that go ahead are as wide as their words need and Cancel takes the rest; the sheet's width is unchanged, and two-button questions are drawn as before. `QuestionKeysTests` compares each button with its natural width.
- SwiftUI's buttons and rows in a test sheet are read and pressed through `AccessibilityTree`; `NSButton` titles and AppKit's `accessibilityChildren()` see nothing of them.
- An alert raised by an answer still shows once the sheet has closed (`testAnAlertRaisedByAnAnswerShowsAfterTheSheetCloses`): a restore refused at once says so.
- Seen red: the colon taken out, and the middle answer no longer marking itself answered (Cancel then ran after it).

## Rulings since
- 178: "Made:" for a backup Plantoir made is accepted. 179: "2026-27" keeps its hyphen. Still queued for Russell: the row "ICS3U as it is now: Kept in a folder of its own with its backups".

## What Windows must copy (piece 3b-1; from the review of 7d4fe4659)
1. New lists: `backups.restoreWholeCourse.questionRows` (`when`: `madeByTheTeacher`, `notMadeByTheTeacher`, `listed`, `folderNotListed`; with no folder, no row), `backups.restoreOneSection.questionRows`, `assistantModelChoice.removal.questionRows`, `unitPlanning.share.stopSharing.questionRows` (no address, no Address row), `outsideAgents.setUp.removeQuestionRows`.
2. Rewritten sentences: `restoreOneSection.wording.message`, `restoreWholeCourse.wording.confirmMessage` (new), `removal.words.message` (no `{size}` now), `share.words.stopMessage` (no address, no machine word), `setUp.wording.removeBody`. `{MADE_BY}` starts with a capital in a row.
3. Gone: `confirmArchived`, `confirmKeptWithItsBackups`, `confirmNoCourseFolder` (`RestoreWholeCourseWording.cs` 212 to 224, used in `SidebarPane.xaml.cs` near 2062); `documentation/12-windows-app.md` 7378 names them.
4. `SidebarPane.xaml.cs` 2036 to 2067: `DefaultButton = Primary` goes from both restore questions; no default (`DialogButtons.AskWithNoDefault`). **Queued question, not decided:** the contract's order is Cancel, Restore Whole Course, Restore Section N from the left, and a Windows `ContentDialog` puts Cancel last. Which order on Windows?
5. Keep the guards after the answer (`RestoreChoice.Nothing` first, `TheFolderMovedUnderThisConfirmation`).
6. Red from the contract alone: `RestoreWholeCourseContractTests` (392 to 401, 419 to 432, 678, and `confirmMessage` unsaid), `OneSectionRestoreContractTests` 35, `RemovalQuestionsContractTests` 78, `MachineWordContractTests` (the removal sentence, and the new `usedIn` entry `unitPlanning.share.stopSharing.questionRows[2].value`, a named gap until Windows shares plans); UI tests `WholeCourseRestoreUiTests` 113 and 128. Once the dialog changes: `MenuSectionRestoreClickTests` 166 to 185, `RestoreSectionDialogUiTests`.
7. Windows has no Stop Sharing and no assistant set-up screen: their rows are named gaps, not screens to build there.
8. Test the real dialog's three answers, not a copy of it: `QuestionWiringTests.swift` is the Mac's.

## Fix round (review of 7d4fe4659)
- `QuestionWiringTests.swift` presses the buttons of the app's own screens: the sidebar's restore question, the share bar, and both Settings panes. Each was seen red with its screen's wiring broken (the two restore buttons swapped, the wrong year stopped, each Remove doing nothing). Every wait ends on what it waits for.
- `AssistantSettingsView`'s `library` and `removing` are no longer private, so the test passes its own library in. Nothing else in the app changed.
