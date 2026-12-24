# Windows: questions with their facts as rows (#1002 f, #1000; piece 3b-1)

Started 16:41 on 2026-12-23; hard stop 19:31. From the Mac head c0454c728 (contract 380420cf8). Full account: `documentation/12-windows-app.md`, "The questions with facts".

## Premise check
Of the five questions, Windows has three: Restore from Backup for one section, for the whole course, and Remove a downloaded assistant. No screen here shares unit plans (Stop Sharing, #824) or sets an outside assistant up (#903). Their rows are held in `NamedGapLedger.cs` (`QuestionRowLists`), which fails the day either is built.

## Guidance, read live 2026-12-23 (Microsoft, Dialog controls)
- "The 'do it' action button(s) should appear as the leftmost buttons. The safe, nondestructive action should appear as the rightmost button."
- SecondaryButton: "Appears as the middle button." CloseButton: "Appears as the rightmost button."
- "Three button dialogs should be used sparingly with clear distinctions between the secondary action and the safe/close action."
- "By default, no default button is set."

So the order is unchanged: Restore Section N, Restore Whole Course, Cancel. Russell ruled the same on 2026-11-19 for every Windows question (`vm-tools/reference/979-windows-question-dialogs.md`, end).

## Choices
- The title stays the dialog's own plain title (`DialogTitleScanTests`), so it is not the Mac's 17 points and the icon sits beside the sentence under it.
- Values are not selectable: a selectable text takes the dialog's first focus from Cancel.
- Found on the way: `AskWithNoDefault` left the focus on the go-ahead in some openings (four runs of five under load), because `Opened` can come before the dialog has loaded. Fixed in the helper, so for every question with no default (and again after the review: `DialogButtons.ShowAsync`, no focus call in `Opened`, joined only while shown); the account is in documentation 12, "The go-ahead never holds the first focus".
- One width, 560: at 540 "Restore Whole Course" was cut short.
- Pictures: `PLANTOIR_UI_CAPTURE_DIR` and `WindowPicture`, one window drawn by itself (`PrintWindow`), only when asked.

## Seen red
See the hand-back; rows in `vm-tools/guest/win-3b-1-mustfail.json`.

## The fix round after the review (18:37, 2026-12-23): written, NOT BUILT
All three VMs and the PC were taken, so nothing at bc444e3e8 has been compiled or run. Owed before a merge: the build; `QuestionDialogScanTests`, `DialogFirstFocusTests`, `QuestionRowsContractTests`, `ConfirmationFolderGuardTests`, `QuitConfirmationTests`; in a VM, five times each, `RestoreSectionDialogUiTests`, `AssistantRemoveQuestionUiTests`, `GuidanceQuestionAndTheQuitQuestionUiTests`, `UpdateOfferUiTests`, `QuestionDialogKeysUiTests`; must-fail rows 3b1-7 to 3b1-11; and `Light-restore-one-section.png` again.
