**Invariant:** a Roll Over stopped by a page that is itself locked or read-only says which, and the steps that put it right; it blames another program only when the page is neither; and Undo's messages give the same steps by the same check.

# #1160: a locked or read-only page at Roll Over's last step (ruling 216)

Started 10:18 on 2026-12-24, hard stop 12:08. Base `origin/int/74-fifteenth-window` a3a850e22.

## What was built
- Contract: `assist-wording.json` `rollOverPageLocked`, `rollOverPageReadOnly`, `rollOverPageReadOnlyOnWindows`; cases in `shared-rules.json` `whenItCannotFinish.aPageLockedOrReadOnly`; six new Undo sentences (`editUndo/RedoFileLockedWithSteps`, `...FileReadOnlyWithSteps`, `...FileReadOnlyWithStepsOnWindows`); the six older ones stay as they were.
- Get Info is "File ▸ Get Info" everywhere; "Edit > Undo" keeps Undo's own form.
- Undo gives the steps only when the file itself is locked or read-only (review M1). A locked or read-only folder, a read-only disk or access denied keeps the words without steps.
- Mac: a stop at a locked page no longer leaves a hidden, locked copy of it (review M2, `UndoSwap.removeStaged`). Windows leaves none: a read-only page is refused before its copy is made, and a copy is removed by its handle, the attribute ignored.
- The Mac names the page by its title, which is what the row on the sheet shows; Windows by its file name, as its row does.
- The ruled sentence is one paragraph in place of the sheet's two. Title, Done and Try Again are unchanged.
- No shared Python writes the page, so there is no `cause:` word.

## How the cause is told
- **Mac** (`UndoRefusal.problemOfTheFileItself(at:)`, for Roll Over and Undo): locked = refused with EPERM and `isUserImmutable` is true now. Read-only = refused with EACCES or EROFS, the page cannot be written, and its folder can.
- **Windows** (`UndoSwap.IsRefusedForBeingReadOnly`, for Roll Over and Undo): refused as `CouldNotWrite` (never a sharing violation, never a full disk) and `FileAttributes.ReadOnly` is on the page now.

## Measured (scratch probe, macOS 26)
A page whose permissions alone say Read only (0444) does NOT stop Roll Over on a Mac: the page is replaced through its folder. Only an access list that denies writing and deleting stops it as read-only. The contract's third Mac case holds this.

A list denying the teacher's own name is cured by giving that name Read & Write (the test does this); one denying everyone is not (the review measured it).

## HIG, read live (Alerts)
"Be complete and specific, without being verbose"; "describe what happened, the context in which it happened, and why"; "In rare cases where you need to provide guidance on choosing a button, use a term like choose ... and refer to a button using its exact title without quotes."

## Windows: written, not built
A clerk builds the app project and runs, in `Plantoir.Tests`: `RollOverLastStepTests`, `ContractTests`, `EditUndoInUseByAProgramTests`, `UndoWordingHeldHereTests`, `RollOverRecordsTests`, `RollOverFromTheMenuTests`, `ClubNounTests`. In `Plantoir.UiTests`: `SectionVerbsUiTests` (`RollOverStoppedByAReadOnlyPageSaysHowToPutItRight` is new, `RollOverStoppedByAPageInUseNamesThePage`, `RollOverStoppedByAHeldRecordOffersTryAgain`). Rows: `vm-tools/guest/216-mustfail.json`.

## For the owner
Undo stopped by one of the teacher's OWN pages that is locked or read-only still says "“Unit 1, Day 3” could not be changed. Wait a moment, then choose Edit > Undo again." (Round 33's words). The messages given the steps are those for a file that is not the teacher's own. Should the page's message say locked or read-only, with the steps, too?

## Set aside, not built
- A locked or read-only FOLDER, a read-only disk, a page locked by another user: still "another program may be using it".
- A website or publishing record that is locked: the same.
- Mac: a page whose title differs from its file name is named by its title, so it is harder to find in the Finder.
- Mac: after a stop by an access list, the hidden second name Plantoir gave the page cannot be removed, because it carries the same access list.
