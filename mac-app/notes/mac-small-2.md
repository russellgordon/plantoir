# Mac small batch 2: #1133, #1019, #1014, #969

Started 02:28, 2026-12-24; hard stop 05:48.

## #1014: a right-click menu leaves out what cannot be used now

- **Rule.** The HIG's Context menus page, read live 2026-12-24: "Hide unavailable menu items, don't dim them." It is also what was accepted on prototype page four (ruling 127, drawings B). So the items are hidden, not dimmed, and the grey reason lines are gone. The menu bar still dims.
- **Where.** The course, section, reference course, backup and archive rows; All Backups' table; the Reference Courses heading; the working-folder path bar.
- **Revise With.** An assistant that must wait is left out. The whole line goes when every assistant this Mac has must wait (`SidebarView.reviseWithIsOffered`). With none set up it stays, for Set Up an Assistant….
- **Dividers.** Each group carries its own, so a menu never opens, ends or doubles on one.
- **The heading's button** opens a pull-down menu, not a right-click menu, so there New Group… still dims.
- **Left dimmed, because the contract says so by name:** Remove Group on a group's row (`referenceGroups`; no other menu holds it) and Remove on a Course Settings list's row (`neededItemsAreGreyed`, #986).
- **Tests.** `RowMenusLeaveOutTests`, on the menus the real sidebar opens.

## The others

- **#1133:** already in `dev` (`mac-app/notes/1133.md`, `RebuildingToldOnceStartedTests`).
- **#969:** already in `dev` (`BuilderTrouble.swift`, `BuilderTroubleTests`); only the guest proof is owed.
- **#1019:** not built. A field for a script's plain question was refused on 2026-11-26; the accepted design is one designed sheet per question (page four, D).
