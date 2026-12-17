# #949 E3 notes: what Edit > Undo and Redo say when they do not go ahead

Start 05:25, hand-back by 06:20. Worktree /Users/russellgordon/plantoir/wt-949-e3, branch issue/949-e3-what-edit-undo-says, base origin/day16/tree-36 (002d46e5a).
INTERIM-OK: Russell never uses an unfinished build; no interim compatibility, no switch, no "meanwhile".

What landed:
- `Plantoir.Core/Undo/EditUndoWording.cs` (the mac's `EditUndoWording`): the seven `undo.wording` keys letter for letter, the template cut at its first ". " before anything is put in (title, then message; never joined), "{computer}" filled with `MachineWord.Name` ("your PC"); `WhatToSay`, `Reason`, `RefusedLine`, `RefusedTrailLine`.
- `EditUndoMenu.Choose`: every choice that did not move the step it named writes one "undo or redo refused" line (course, section, the item's title without the bracketed course, the reason, cleared or kept); the words go back as `EditUndoChoice.Said` / `EditMenuChoice.Said`. Overtaken before the move, after the Obsidian yes, or found not the named step by the move (`UndoOutcome.NotTheNamedStep`, new): silent, one line.
- Obsidian did not close: Win-35 already said Rename Course both ways; E3 adds the trail line and the mac's parked pattern for New Course, Install Example Course, Import for Reference, Keep a Copy for Reference (`UndoObsidianHold.DidNotCloseText`, `ActionName`).
- `MainWindow.EditMenu.cs`: one ContentDialog (`editUndoRefused`) from Said's title and message, Close "OK", as the Obsidian one was.
- Ledger: `UndoWordingHeldHere`'s seven keys and `ActivityTrailEvents` "undo or redo refused" let go, `Reason899U7_25` gone.

Parked (for Russell):
- The mac's parked case copied: Undo New Course and its kin with Obsidian still open, "Plantoir did not undo <action>, because Obsidian is still open. ...", title "Obsidian didn’t close". No ruled words.
- Silent, one trail line each (as the mac): a page in use, a page not readable now, nothing could be written, content no longer kept, a step this version cannot read, a busy course not known, a plain "Undo" (Settings), the named step no longer newest.
- Copied from the mac as built: a busy list (`ListIsBusy`) still names the named step's course in editUndoStillWorking, as the mac names `judged.course` for any `anotherChangeIsUnderWay`.
- The trail line for a plain "Undo" (Settings) does not name the setting (the mac's "of the setting <key>"): Windows' judged answer carries no setting key yet.

Set aside: none.

Riders done: e1d2 review LOW 5 (must-fail row 8: E1d's put-back shape, all three guards), LOW 6 (a refused choice waits for every change in hand, on WhenTheChangesInHandEnd, then puts back; test ARefusedChoicePutsItsBoxBackAfterAnotherControlsChange, row 9), LOW 7 (the Assistant switch's line names the choice read before the await); e2a review LOW 2 (after the Obsidian yes the step's holds are looked at before Obsidian is quit; a hold begun says editUndoStillWorking; test in EditUndoSaysWhyTests, row 10).
E2b's leftover: the sidebar course row's own Rename, Add Section, Back Up Now and Keep a Copy greyed while an Undo of this copy moves any part of the course, read again on UndoHoldsChanged (UndoNothingStartsWhileUndoingTests.TheCourseRowsOwnMenuGreysWhileTheCourseIsUndone, row 11).
Not done: 1084 L4 (needs a look), e2a LOW 1 (a watcher on the activity folder), the assistant's write tools refused while its section is undone (its words are parked in E2b's notes: no ruled sentence); the look at one refusal dialog in the VM.

Tests first: b786ffb79 (the new class only; RED by build, the API not there). Classes: `vm-tools/guest/949-e3-classes.ps1`.
