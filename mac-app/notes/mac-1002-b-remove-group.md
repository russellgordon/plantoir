# Mac #1002 b: Remove Group takes the group and its courses to Archived

Started 05:30 on 2026-12-23; hard stop 07:10. Base `origin/int/57-remove-group-and-leftovers` 71c396227. Full account: `documentation/09-mac-app.md`, "Remove Group (#1002 b)".

HIG, read live 2026-12-23:
- Alerts: "Avoid displaying alerts for common, undoable actions, even when they're destructive." So neither Remove Group nor Start the Groups Again asks.
- Undo and redo: "Help people predict the results of undo and redo as much as possible." So one entry, "Undo Remove Group".
- Sidebars: "Group hierarchy with disclosure controls if your app has a lot of content." Nothing here changes the sidebar's shape.

Stopgap (H11, and the parked Redo question): `ReferenceGroupObsidianHold.greys` greys both Remove Group and Redo Remove Group while a course of the group is open in Obsidian. A ruling to ask instead replaces that one function's use.

Departures from the brief:
- Delete Archive writes nothing to the shelf's file; the stale entry is pruned by the next change. The trash door plans no other op in its step, and dropping the entry in a second step would make one action two.
- `undo-action-steps.json` records Remove Group on an EMPTY group, since the file has no form for a `removeTree` (Remove Course is not in it either).
- A zip that fails no longer leaves its partial file in Archived or Backups (`CourseArchiver.archive`).
- The tests were written after the code, then seen red with rows 1, 3, 7, 8 and 9 of the must-fail file applied together (the window test among them); rows 2, 4, 5 and 6 have not been run.

Must-fail rows: `vm-tools/guest/mac-1002-b-remove-group-mustfail.json`.
