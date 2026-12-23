# #1131, Windows: Undo and Redo inside a settings box

Base `454051a70`. Tests only: no product code changed.

What a settings box shows after its own Undo or Redo is what the setting holds and what is written. Windows already held this: `FollowTypedField` follows `TextChanged`, which an Undo in the box raises too, and `FollowTheEdit` reads the box again when it is left. The window tests passed on their first run (VM B, 2026-12-23), so they are pins, not fixes.

- `CourseSettingsAutosaveUiTests`, each over Course name, School name, a section's web address and the footer: Ctrl+Z; Ctrl+Z then Ctrl+Y; Ctrl+Z back to the stored text (bytes unchanged, no step); Ctrl+Z then quit; Ctrl+Z then close one of two windows.
- `NewCourseWizardUiTests.ANameUndoneInTheBoxIsTheNameTheCourseHas`.
- Windows has no Quit command: closing the last window quits.
- Two steps of a box's own Undo are made by moving the caret left and right between them (`TypeInTwoSteps`), not by a wait. Each test sees that one Ctrl+Z takes the second part away alone.
- The footer is also written after a pause of 2 seconds. The tests do not check an Undo made after that pause.

Must-fail, on `WhatABoxShowsAfterItsOwnUndoIsWhatIsKept`:

1. `TextChanged` ignores a text no longer than the setting, and the box is not read when it is left: red ("Functionsab", not "Functionsa").
2. Only the reading when the box is left is taken out: still green. `TextChanged` alone has the text by then, so the tests do not pin that second reading.
