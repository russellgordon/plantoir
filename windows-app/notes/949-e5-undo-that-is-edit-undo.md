# #949 E5 (Windows): "undo that" and "redo that" in the assistant window are Edit > Undo and Redo

Branch `issue/949-e5-undo-that-is-edit-undo` from E6's head e9ec14cda. Started 13:10; hard stop 15:15 (100 minutes as the brief set, plus 25 for E6's review fixes).

## What changed
- First, the review LOWs: E4's 1, 2, 3, 5, 6 (4 kept: Revert behaves the same) and E3c's 2 and 4; then E6's review (MEDIUM 1 and 2, LOW 1 to 3; see E6's notes).
- `EditMenuUndo.ChooseFromTheAssistantWindow(backward, folder, course)`: the assistant window's folder's list judged now (`EditUndoMenu.ForFolder`, same lists and Obsidian half), never the front window's or a text box's; greyed moves nothing; otherwise the menu's own `Choose` (Obsidian question, outcomes, E3's words, trail line, E6's read). The title is the menu's, drawn with the window's folder and course in front.
- `AssistToolRunner.EditUndoFromThisWindow`: read only on `LocalWindow`, for `undo_last_change`, before the menu-claim refusal (Edit > Undo has its own holds). The outside surface (`Plantoir.Mcp`) is untouched.
- `AssistAgent`: "redo that" at any time, "put it back" only when the previous turn ran `undo_last_change` (`AssistCardCommand.IsARedo`, the contract's `redoThat`), matched before the model; nothing added to `_messages`; trail line "matched in code, not sent to the model — Edit ▸ Redo". The flag is cleared at the start of every Say, Approve and Decline.
- `MainWindow.UndoFromTheAssistantWindow`: the move shown in every window on the folder (E4, course selected in that main window), then E6's offer in it; the reply from `AssistEditUndoReply`.
- `AssistWindow`: its turn's own hold (`AssistActivity.ReportWork`) is let go while its Undo runs, so a step on its own section is not greyed by the turn that asked for it.
- Replies: Round 34 number 1 and Round 37 number 2, letter for letter, in `AssistWording`; held in `ContractTests.WindowsOnlyWording` until the mac adds them: issue #1090 (CLAUDE.md rule 4). A refusal with E3's words says its message as the reply.

## Tests
`AssistUndoIsEditUndoTests` (7) and 2 in `AssistAgentTests`: seen RED at 47684838b (9 of 9 E5 tests failed), green at 681d65a61. Classes run in VM A: 182 of 182 passed (AssistUndoIsEditUndo, AssistAgent, UndoDeployOffer*, UndoEveryWindowShowsIt, EditClipboardItems, EditMenuTakenBox, EditUndoMenu*, ContractTests, AssistCardCommand, EditMenuWindow, AssistToolRunner*, AssistSurfaceContract, NamedGapLedger). The app builds (x64 Debug). Must-fail: `vm-tools/guest/949-e5-mustfail.json`, 7 rows, not run.

## Not done
- The look in the VM at the window after "undo that".
- Microsoft's guidance: nothing a teacher sees is a new control; the words are ruled. Not read live.

## Question for Russell
- Settled by Round 37 number 3 (see the review fixes below).

## Review fixes (2026-12-17, the E8 writer)
- MEDIUM 1: `UndoFromTheAssistantWindow` is greyed (the nothing line) while a dialog is open in the window, before anything is judged (`UndoThatIsGreyedWhileADialogIsOpen`).
- MEDIUM 2: the window's Undo returns `AssistEditUndoAnswer(Reply, MovedTheStep)`; the runner's `TheLastUndoMovedAStep` alone sets "put it back" as a Redo (`PutItBackGoesToTheModelAfterAnUndoThatMovedNothing`).
- LOW 1: Cancel at the Obsidian question says Round 37 number 3 (`EditUndoCancelled`, `EditRedoCancelled`, in `WindowsOnlyWording`); a step gone or greyed when judged again (overtaken, not the named step, not available, nothing to undo or redo) says the nothing line. Still blank, for piece E3d: a refusal because a file is in use (`FileIsInUse`) or cannot be told now (`CannotTellNow`).
- LOW 2: comments back above their own code. LOW 3: notes. LOW 4: `TheModelIsShownTheSameWithOrWithoutEditUndo` compares the model's messages and tools with and without the window's Undo wired in, in place of a hash. LOW 5: kept in `WindowsOnlyWording`, as the review accepts.
- Classes in VM A at 35384fb57: AssistUndoIsEditUndo, AssistAgent, ContractTests, EditUndoMenu*, AssistToolRunner*: 2022 of 2022 passed; the app builds (x64 Debug, at 3be0de388).
- Must-fail rows 8 to 11 added to `vm-tools/guest/949-e5-mustfail.json`.

## Set aside
- The assistant window's folder with no main window that can be opened (`MainWindowForBuilds` null): it says the nothing-to-undo line. No trail line shows it.
- Exception thrown by the move: the window's existing "Something went wrong there" line. Trail: none beyond the diagnostic log.
