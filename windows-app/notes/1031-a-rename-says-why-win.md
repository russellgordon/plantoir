**Invariant:** on Windows, a course or a club that could not be renamed is told the one true cause and its cure under its own name, and Try Again renames with the code typed, or opens the Rename dialog when there is none yet.

# A rename that was stopped says why (#1031, rulings 227.6 and 227.7, piece C, Windows)

The rule and the words are `contracts/course-management.json` → `renameCourseThatStopped`. The Mac's half is `mac-app/notes/1031-a-rename-says-why-mac.md`.

## What was built

- `Plantoir.Core/Models/CourseRenameStopped.cs`: the cause as data (another change, disk full, in use, any other) and the paragraphs for each. `CourseRenamer` throws it in place of "The course's folder could not be renamed: " and the system's words.
- **In use.** Windows says "access denied" both for want of permission and for a folder with something open in it. So without Windows' own "in use", the course's folder is looked in for an open file or an open folder (the look #826 has for Replace). Nothing found: any other cause.
- `SidebarPane.OpenRenameCourseDialog` goes round from the start on Try Again: the unit word, the other refusals and Obsidian are asked about again. The code typed is kept.
- Refused at the click for the unit word, no code is typed yet, so Try Again opens the Rename dialog, or says the same again.
- What stopped the rename is shown once Obsidian's vaults are open again.
- The other refusals keep their words and OK.
- The message is drawn by `AskToTryAgain`, which was there already: no dialog is added, so the count in `DialogTitleScanTests` does not change.

## Guidance, read live 2026-12-25

- Microsoft, Dialog controls, General guidelines: "The "do it" action button(s) should appear as the leftmost buttons." and "The safe, nondestructive action should appear as the rightmost button." (Try Again, the default, then Cancel, which is Escape's.)
- Apple HIG, Alerts, Buttons: "Always use “Cancel” to title a button that cancels the alert’s action." Content: "As much as possible, describe what happened, the context in which it happened, and why."

## Tests

`CourseRenameStoppedTests`, `RefusedForAnotherChangeTests`, `CourseRenameUnderWayTests`, `UnitWordRenameRefusesAtTheClickTests`, `UndoRenameCourseStepTests`, `FolderRenameRefusalTests`; the scans `QuestionDialogScanTests`, `DialogTitleScanTests`, `ConfirmationFolderGuardTests`. Window, for a clerk: `RenameCourseStoppedUiTests`, `RenameCourseUnderWayUiTests`.

## Set aside (not built)

- The settings file cannot be read before the move: today's sentence, with the system's words and OK (set aside by the facts of page thirteen).
- The window goes to another working folder while the rename runs, and the rename is stopped: the message still comes, and its Try Again does nothing.
- A rename left part way because a file could not be put back is said as any other cause.
