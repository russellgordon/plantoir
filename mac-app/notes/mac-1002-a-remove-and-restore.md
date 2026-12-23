# Mac #1002 a: removing and restoring ask nothing

Started 00:06 on 2026-12-23; hard stop 02:06. Base `origin/dev` 14e36f706. Full account: `documentation/09-mac-app.md`, "Removing and restoring ask nothing (#1002 a)".

HIG, read live 2026-12-23:
- Alerts: "Avoid displaying alerts for common, undoable actions, even when they're destructive."
- Undo and redo: "Place undo and redo commands in the Edit menu and support the standard keyboard shortcuts." So the banner points to Edit > Undo and carries no Undo button.
- Feedback: "Consider integrating status feedback into your interface." So the turned-off deploy is a banner, not an alert.
- Sidebars: read; nothing there changes this piece.

Contract: `confirmationSectionRemoved` left the file, since a section's removal is never asked about Obsidian. Windows still names it in `ScheduledDeployCancellationTests.cs` until its half.

The banner has the approved drawing's look, `UnsavedSettingsNoticeView`'s neutral one with the information circle (the review's M1; the brief had named `ScheduledPublishNoticeView`). Writer's own choice: it sits at the top of the detail column, beside the sidebar.

Stopgaps from the brief: H9 ("ICS3U Section 2") and H10 (the banner stays after Undo).
