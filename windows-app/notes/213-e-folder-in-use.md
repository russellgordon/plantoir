**Invariant: when Replace is refused because the old course's folder is open somewhere else, the teacher reads that and what to do; for any cause Plantoir has not seen to be an open folder, nothing new is said.**

# Ruling 213.4 (#826), Windows only

Written on 2026-12-24 with no machine: **not built, not run.**

- **Words** (`replacing.wording.folderIsOpen`), shown where every refusal of Replace is shown already (New Course, Keep a Copy, Import). Nothing else on screen changes.
- **How it is known.** Only after the swap was refused as in use, and only when no file is open: `ReferenceReplacer.AFolderIsOpenIn` opens the course's folder and each folder in it for listing with no sharing (`HeldFiles.AFolderIsOpen`). A sharing violation is an open folder. It runs off the window's thread, once, and decides only the words.
- **Not by the error number.** By how Windows works (not measured here), a folder open further down is refused with access denied, the number a protected folder gives too. So a protected folder keeps `couldNotReplace`.
- **Contract.** New Windows list `replacing.openFolder` (6 cases). `openFile.cases` "no open file is found" still says `couldNotReplace` on both: nothing at all is open there. The packet proposed a different answer on Windows for that case; this keeps the protected folder out.
- **The Mac** reads neither the new list nor the new key. Its tests read `openFile.cases` and `sequence.cases`, which are unchanged.

## For the clerk
- Build: app and tests.
- Unit: `ReferenceReplacerTests`, `ReferenceNameTakenTests`.
- Window: `ReferenceNameTakenUiTests` (new: `AFolderShownInFileExplorerIsSaidAndReplaceGoesThroughOnceItIsClosed`, which opens a real File Explorer window and closes it).
- Rows: `vm-tools/guest/213-e-mustfail.json` (7). They replace rows 8 and 15 of `209-p6-mustfail.json`, whose text is gone.
- **This is also the measurement the packet asked for first.** `AReplaceRefusedForAnOpenFolderSaysSoAndGoesThroughOnceItIsClosed` (a watched folder, a Command Prompt) and the window test (File Explorer). If either says "could not be replaced. It is as it was.", report which: Windows then holds that folder in a way this look does not see. If the replace goes through instead, that holder does not refuse it.

## Set aside, not built
- The rename is refused for want of permission while a folder of the course also happens to be open: the open folder is said.
- The new course cannot be moved in while File Explorer shows the old course's own top folder: the open folder is said.
- A window or terminal inside the built website an older course keeps (`.merged_output`): not looked in, so the old sentence is said.
