# One dialog from the press to the end: the Windows half (#992, ruling 154)

Written 2026-12-26 without a machine: not built, no test run. Branch `issue/992-b-one-sheet-win`, from the Mac's contract commit 4d6edc63f. Contract: `unitPlanning.share.oneSheet`.

**Invariant:** the Windows share dialog says and does at each step what the Mac's one sheet is ruled to, with Windows' own keys.

| Ruled | Before | Now |
| --- | --- | --- |
| Cancel and Escape on "Share without a password?" end the whole share | back to the tables | `ShareNothing`, the tables' own Cancel; Back is the middle button |
| Back finds the tables as they were left | the selection was lost | the tables' view is kept (`_tablesView`) |
| Continue when the password question follows, else Share | always Share | `PlanSharing.FilesButton` |
| One title throughout | "Sharing unit plans", then a title for each step | `PlanSharing.SheetTitle`, set in `Put` alone; a step's question is a heading under it |
| "Checking the plans…" | nothing | `StatusLines`, a share's own run only |
| A share that fails: what did not happen, why, Try Again (default), Done (Escape) | "Something went wrong", Done | `WhatDidNotHappen`, `WhyItFailed`, `MakeEnded` |
| Try Again keeps the options and the moves | no Try Again | `PlanShareTables(lists, earlier)`; the marker is put back, so the app carries the moves |
| "Move to Shared", "Move to Not Shared" | "Share", "Don't Share" | the buttons' names and the right-click menu |

## Choices

- **"Stop this share?"** is a step of this dialog too, since WinUI shows one dialog in a window. It keeps the run's title, with its question under it.
- **No network** is told from the output (`PlanShareReport.SaysCloudflareWasOutOfReach`): the launcher's check of the saved token (its sentence speaks of a section, so it was wrong for plans), a request Python could not make, a failed name lookup. An error of the upload tool with none of these is not recognized: Show details is open, as before.
- **What did not happen is left out** for every share past its point of no return, not only for `notProtectedYet`: it is not so of one left to finish either, which says "Something went wrong" as before.
- **656 wide** for the three buttons: "Share Without a Password" would not fit a third of 560. Reckoned, not measured: look at it.
- The tables are 32 lower at most, for the question's line.

Microsoft, Dialog controls, read live 2026-12-26 (learn.microsoft.com, `dialogs-and-flyouts/dialogs`): "The \"do it\" action button(s) should appear as the leftmost buttons. The safe, nondestructive action should appear as the rightmost button."; "The user presses the ESC button on the keyboard." (among what presses the Close button); "There can only be one ContentDialog open per window at a time." It also says that the title "relates directly to the button choices"; the one title is ruled, so the question is the first line under it.

## After the review of 2026-12-27

Written without a machine again: not built. The Mac branch is merged in, and the four Help sentences and four entries of `controls.json` are corrected for Windows.

- **Cancel at a share's first question** (token, username, password) closes the dialog with nothing after it. A share that has written no record has changed nothing (`PlanShareRunner.NothingWasChanged`); the putting back would have needed the token it was asking for, and failed. With an earlier share's record there, it is still put back.
- **A refusal says why** (`PlanShareReport.WhyItWasRefused`): `checkFound` (one of it too), `tooLarge`, `noPassword`, `listNotShareable`, `stillSharing`. `deploy.ps1` says the last with no machine line, so it is known by its sentence. `checkFound` opens the details, which list what to fix. `cloudflareSaidNo` is as before: its sentence points "above".
- **A line of output loses nothing**: what is typed is kept by the dialog until it is sent, and "Share without a password?" stays until it is answered.
- **A year left `sending` or `stopping`** is not said to be shared already.
- **Choices that could not be written down** end in "The unit plans were not shared.", not in silence.

"Show details" keeps its small d: a question for the owner.

## Owed elsewhere (both done by the merge and the Help patch above)

- `help/controls.json` still names `consoleSheetTitle` and the old move labels, for both platforms: the Mac's later commit.
- `help/pages/share-plan.md`, both platforms: step 6 names the button Share (it is Continue when the warning follows), and step 7 says that Cancel goes back to the tables (Back does; Cancel ends the share).

## To look at in a VM

The window tests' pictures `992-b-share-without-a-password` and `992-b-share-that-failed`, light and dark: the three buttons uncut, the mark beside a sentence that wraps.

## For the owner

- Which keys should move files between the two lists on Windows? He ruled the Mac's alone. Today Windows has none; the arrow buttons and the right-click menu do it from the keyboard.

- "Show Details", as the contract writes it, or "Show details", as the rest of the Windows app has it?

## Set aside

- A share left to finish earlier, then a new share of the same year that fails before it sends anything: the dialog says "Something went wrong" and not "were not shared again", because the earlier share's record is back. Rare; what is said is true, only less exact.
