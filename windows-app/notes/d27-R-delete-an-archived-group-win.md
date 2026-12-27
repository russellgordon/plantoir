# #1002, ruling 269.2: a group in Archived is deleted whole (Windows)

Written 2026-12-27, by reading. **Written, not built: nothing here has been
compiled or run.** Cut from `issue/1002-delete-archived-group-mac`, which holds
the contract (`referenceCourses.groups.archived.delete`, `deleteArchive.*Several*`);
nothing under `contracts/` is changed here.

**What is where.** `ArchiveDeleter.DeleteGroup` (the question first, then one
`deleteArchive` step), `UndoDoor.NotTakenByTheRecycleBin` (the door's own size check,
asked before anything goes), `SidebarPane.DeleteArchivedGroup` (every door runs it:
the page, the row's menu, Course > Delete Archive and so the Delete key),
`BackupDeleteWording.DeleteArchivesCommand` (the title with its number). A group of
one archive runs Delete Archive on it.

**The shelf's file is not written**, so Undo of the files alone brings the group back.

**Guidance, read live.**
- Apple, Alerts: "Avoid displaying alerts for common, undoable actions, even when
  they're destructive." Nothing is asked but what Undo cannot take back.
- Apple, Undo and redo: "Help people predict the results of undo and redo as much as
  possible." One command, one step, "Undo Delete Archive".
- Apple, Context menus: "Hide unavailable menu items, don't dim them." and "Always make
  context menu items available in the main interface, too." The menu leaves Restore out
  while it waits; both commands are on the page and in the menu bar.
- Microsoft, Dialog controls: "Ensure that your dialog has at least one button
  corresponding to a safe, nondestructive action". The question is the existing one, with Cancel.

**Tests changed because the rule changed.** `ArchivedGroupTests` and
`WorkingFolderDriveTests` (the page has a second button), `ReferenceGroupsUiTests`
(the page of a group of one now has Delete Archive).

**Owed.** The proof (`vm-tools/guest/d27-1002-group-win-proof.json`, 16 must-fail rows),
one look at the page in light and dark, a review.
