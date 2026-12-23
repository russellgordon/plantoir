# Windows #986 d and f: typed values that put themselves right; removals that ask nothing

Started 03:04 on 2026-12-23; hard stop 04:54. Branch `issue/986-df-typed-values-and-removals-win`, on the Windows 986-b head 203e5115e, with only the Mac's contract commits picked. The Mac decided every case.

## d: built
- `CourseConfiguration.PutRightAtTheEndOfAnEdit`: an emptied name takes the title of its code, else the code; a domain that cannot be an address goes back to the last good one, or is emptied when the earlier one cannot be an address either. The setting's stored shape comes back when nothing moved, so nothing is written.
- `SettingsAutosave` calls it in one place, before anything is compared: Return, the field left, the page or window going, Plantoir leaving the front, and Try Again with the keyboard still in the field.
- The last good value is the file's (with what is being written made in it), or, when the last finished edit is not written yet, what that edit left. After an Undo it is what the Undo gave back.
- The page shows what was put right even in the field with the keyboard. The orange line is gone, and the example caption always shows.
- `NormalizedCustomDomain` matches the scheme without case.

## f: built
- The three questions, their words, `Consequential` and `ConfirmRemoval` are gone. A curriculum folder that is not blocked as one is asked the marks floor.
- − is greyed with nothing selected and for a row the course needs, from the protection as drawn; Delete follows it. A tick that must stay is greyed, and every row's tick is drawn again on each tick. The row's info button stays live beside it, and is the only thing that leaves the `removal blocked` line.
- A row that became needed since it was drawn: nothing happens, nothing is said, the list is drawn again.
- In the wizard, a folder taken off one list draws the other again, since its last marks folder may now be needed.

## Tests deleted, each about a removed question
- `SpecialNamesContractTests.ConfirmationSentences_MatchContract`, `CurriculumFoldersContractTests.TheWithItsMapSentenceIsTheContracts`.
- `ItemProtectionTests`: `WithTheMapOffTheCurriculumFolderMerelyAsksFirst`, `InTheWizardWithBothOffTheCurriculumFolderMerelyAsksFirst`.

## Not here
- Help's lines (`help/pages/destinations.md`, `help/pages/course-folders.md`) come with the Mac merge.
- What deploys and links do with a stored domain that cannot be an address is parked.

## Proof (VM B, 2026-12-23)
- Red: d at `e42f18799`, 9 of 187 failed; f at `27e43f90b`, 9 of 189 failed, one of them a source check of my own making, not of f. The Undo of a removal was green already: the write was one step before this piece.
- Green: `065d4f226`, 496 passed over the piece's own classes.
- Window tests: six passed at `835ebd55d` (the domain and the list tables among them), and the other three at `065d4f226`. Only tests and documentation differ between the two.
- The window tests were seen green only. The must-fail rows (`vm-tools/guest/win-986-df-mustfail.json`, 15) have not been run.
- While the course name keeps the keyboard after Return, Edit > Undo is the field's own, as before; the window test leaves the field first.
