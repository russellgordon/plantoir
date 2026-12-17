# #899 Win-35 (with Win-38b first): an Undo or Redo that moves or takes away a course's folder asks about Obsidian first (Windows), 2026-12-16

Base 7e96592a1 (Win-34's head). Branch `issue/899-win-35-asks-obsidian-first`. Hard stop 22:37 (started 20:47).

## Win-38b (its own commits, first)

- Tests first 4bd8da145; fix 7c73fbb58; a reload test d50999f13.
- MEDIUM 1: `OneDriveFile.IsKeptOnlineOnly` asks in OneDrive's words only when the file is online only AND under a OneDrive root (`OneDrive`, `OneDriveConsumer`, `OneDriveCommercial`), compared with `WorkingFolder.IsTheSame` folder by folder (whole folders, case ignored). The deleter's `keptOnlineOnly` seam is unchanged. Another provider's online-only backup: parked for Russell (the review's recommendation stands), not built.
- LOW 1: "folder" put back in the two comments. LOW 2: ’ in the contract sentence and `BackupDeleteWording`; Win-38 row 19's find follows.
- Win-38 row 1 stayed green: `BackgroundFinishFolderTests.ABackupOnlyAlreadyGoneReloadsTheWindow` now holds `AlreadyGone` in the reload rule.

## Win-35: the check, the words and the sequence, in Core (`Plantoir.Core/Undo/UndoObsidianHold.cs`)

- Tests first 77bf09868 (stubs): 15 of 22 red in VM B, the 7 no-question tests green at the stub, as they must be. Head 104e86de4.
- The check: `Answer(step, direction, root, openVaults)` as the Mac's twin (moves of `courses/<name>` either way; `createTree` for an Undo only; question by action key; first op that asks answers). Course folder by `UndoListingRules.ForPlace`. Stranded: a vault equal to the place or under it, compared as Windows compares Obsidian's paths (`ObsidianFigureAddOnsOffer.SamePath`'s rule: either separator, any case, whole names). No `FolderIdentity` (the rename uses none).
- The named step from the start (u7-14c review MEDIUM 1): `AnswerForTheNamedStep(journal, namedSeq, ...)` asks nothing when the newest step is not the one named; `ClosingObsidianAsync` takes `stillTheNamedStep` and judges again after the yes, before the quit (`IsStillTheNamedStep`). A changed step quits nothing and does nothing (`HeldKind.NotTheNamedStep`).
- Words: the eight `undo.wording` keys, letter for letter, tested by key; Redo Rename Course is `CourseRenamer.ObsidianQuestion(count)`; title is `CourseRenamer.ObsidianHoldTitle`.

### The forward rename's Obsidian handling today (SidebarPane about 2957 to 3032), kept
1. Asks when Obsidian is running at all. 2. `FolderActions.QuitObsidianAndWait`. 3. Still running: refuses, nothing moved or written. 4. The rename. 5. `RegisterVault(new course path)` if Obsidian is installed. 6. No reopen.
The sequence keeps 2, 3 and 5 as its quit, still-running and repoint calls (`ObsidianCalls`; the real ones for W11 are `FolderActions.QuitObsidianAndWait`, `FolderActions.ObsidianIsRunning`, `(from, to) => { if (FolderActions.ObsidianIsInstalled) FolderActions.RegisterVault(to); }` (today's bytes), and `FolderActions.ReopenVaults`, #581's reopen, since the rename has none). The rename's own path is not changed. Order: judge again, quit, stop if still running, act, repoint only if the act worked and the folder moved, reopen (outside vaults first in order, then the folder's at their new paths; all where they were if the act failed; a taken-out folder's left out). The act's outcome is returned as it was.

## Runs (VM B)
- 77bf09868: 15 of 29 failed (UndoObsidianHoldTests, OneDriveOnlineOnlyBackupTests).
- Head: see the hand-back.

## Must-fail rows
`windows-app/notes/899-win-35-mustfail.json`, 8 rows (2 for 38b, 6 for 35), each `old` once at the head; not run by me.

## Parked (one line each)
- Words when Obsidian did not close for an Undo or Redo (the rename has "Obsidian didn’t close" with rename words; none ruled for Undo).
- Another cloud provider's online-only backup (Win-38 review, for Russell).

## Set aside
- Obsidian opened after the check said no (as the Mac's).
- A vault path written in another form (a junction or 8.3 short name): nothing asked.
- A step that both moves and takes out course folders: only the first op that asks is answered.
- A OneDrive root reached through a junction or another spelling: the file is taken as an ordinary backup and goes to the Recycle Bin path with no question.
