**Invariant:** on a Mac, a course or a club that could not be renamed is told the one true cause and its cure under its own name, and Try Again renames with the name already typed.

# A rename that was stopped says why (#1031, rulings 227.6 and 227.7, piece C, Mac)

The rule and the words are `contracts/course-management.json` → `renameCourseThatStopped`, and `contracts/shared-rules.json` → `undo.wording.refusedForAnotherChange.renameCourse` and `renameCourseWhenTheListIsBusy`. The contract is not changed here.

## Before

| What stopped it | What a teacher read |
|---|---|
| Another change | "ICS3U could not be renamed because …" under "ICS3U could not be renamed.", with OK |
| Full disk, locked folder, anything else at the folder or the Undo list | "The course's folder could not be renamed: " and the system's "couldn’t be saved" sentence, with OK |

## What was built

- `Models/CourseRenameStopped.swift`: the cause as data (another change, disk full, locked, any other), told by the system's error and by the folder as it now is, and the paragraphs for each. `CourseRenamer.make` answers with the cause; it kept only a sentence of the error before.
- Locked is said only when the system refused the move as locked AND the course's own folder is locked. A locked `courses` folder, or a locked settings file inside the course, is any other cause.
- `WorkspaceModel.tryTheRenameAgain` calls `rename` from the start with the name typed. The unit word, a preview or deploy, an assistant's session and Obsidian are all looked at again.
- A rename refused because the unit word is being renamed has the same words and buttons, and keeps the name typed.
- The other refusals (a code that cannot be used or is taken, previewing or deploying, an assistant's session, the settings file) keep their words and OK.
- After Obsidian was closed for a rename that stopped, its vaults are opened again before the message is set, so before Try Again can be pressed.
- The alert is `StoppedChangeAlert`, like every other change that stopped. It acts once the alert has gone, so Obsidian's question or the next refusal can be shown.
- `StoppedChangeAlert` now also closes when what it says is taken away with no button pressed. The rename's alert did that before, when its window went to another working folder. No other user of the alert clears its message while it is up, so nothing changes for them.

- `WorkspaceModel.lookForOpenVaults` is where a rename asks which vaults Obsidian has open, so a test can stand in for Obsidian. `CourseRenameStoppedTests.testTryAgainAsksAboutObsidianInTheWindow` sees its question come up as the first message goes.

## HIG, Alerts, read live 2026-12-25

- Buttons: "Always use the title “Cancel” for a button that cancels an alert’s action." and "Always place the default button on the trailing side of a row or at the top of a stack." (Cancel, then Try Again, the default.)
- Buttons: "In informational alerts only, you can use “OK” for acceptance". (The refusals that trying again would not help.)
- Content: "As much as possible, describe what happened, the context in which it happened, and why."

## For Windows

- Copy: the cause as data from the exception and the folder, never from its words; a full disk told at the Undo list as well as at the folder; the other refusals keep OK; Obsidian's vaults open again before the message; the same paragraphs, from the contract.
- Differs: `inUse` in place of `locked`; its own full-disk sentence; Try Again first, then Cancel.
- Differs (trap four): refused at the click for the unit word, there is no name typed yet, so Try Again opens the Rename dialog, or says so again.

## Set aside (not built)

- The settings file cannot be read or planned before the move: today's sentence, with the system's words and OK (set aside by the facts of page thirteen).
- A rename left part way because a file could not be put back is said as any other cause, a full disk included.
