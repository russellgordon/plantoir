# Windows #1002 a: removing and restoring ask nothing

Started 00:45 on 2026-12-23; hard stop 02:45. From the Mac head 1bd0ddc21. Full account: `documentation/12-windows-app.md`, "Removing and restoring ask nothing (#1002 a, the mac's)".

Checked first: Remove Course, Remove Section and Restore from Archive are each one Undo step here, and Undo sets a scheduled deploy again (`UndoRemoveCourseStepTests`, `UndoRestoreFromArchivedStepTests`). Removing a course turns its deploys off here too (#949 S2).

Guidance, read live 2026-12-23:
- InfoBar (Microsoft): "Use an InfoBar control when a user should be informed of, acknowledge, or take action on a changed application state." Warning is "A condition that might cause a problem in the future", so the band is Informational.
- Dialogs (Microsoft): nothing there asks for a confirmation of what can be undone.
- Alerts and Undo and redo (Apple): the page text could not be fetched this time; the Mac half's notes quote both.

Contract: nothing changed here. "Remove Course..." with dots is still in two rows of `shared-rules.json` (a door's name and a step's words); no Windows test reads either.
