# Batch 1h, the Windows half (#1008, #525; #1025 is the Mac's alone)

Started 17:29 on 2026-12-23, hard stop 20:09. Branch `batch/1h-menus-alerts-win`
from `batch/1h-mac-menus-alerts` 62999470f, VM A. The how and why are in
`documentation/12-windows-app.md`, "Windows never closes Obsidian unasked".

The Mac's list (`mac-app/notes/batch-1h.md`), sorted:

- Already as the Mac's: the row's two icons are apart; a list that cannot be
  opened for reading was left alone.
- Built: 1 to 10, and the tests that change.
- Not changed, for the director: `contracts/README.md` still says Windows owes
  #1008 (nothing under `contracts/` was to be touched).

Where Windows differs, on purpose:

- The Schedule Deploy dialog now has the same title and button however it is
  opened, as the Mac's sheet has. "Change the scheduled deploy" and "Save" are
  gone.
- The rename and Edit > Undo still ADD the new folder to Obsidian's list, where
  the Mac points the old entry at it. That was so before and is not this batch's.
- `AskToQuit` asks once. `QuitAndWaitAsync` asks again after 1.5 seconds; doing
  that here could close an Obsidian that Plantoir had just opened again.

Fix round 1 (the review of 0bc00c259):

- A dialog up at the five seconds no longer loses the waiting dialog: it comes
  once that one closes, if the wait still goes on. With no window to show it in,
  the wait ends as Cancel does, so ruling 157's minute bounds any reopening.
- Every Obsidian process found in a look is held at once.
- A temporary file left beside Obsidian's list by a Plantoir ended part way is
  removed before the next write, by its exact name only.
- The write beside and swap has its own test, from the source text.

Last low (the review's Confirmation, LOW A): a window that closes ends its wait
for Obsidian as Cancel does. Written, not built.
