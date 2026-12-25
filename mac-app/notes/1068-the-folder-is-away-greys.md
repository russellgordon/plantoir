# The working folder's drive is gone: its commands are greyed (#1068, ruling 225.5)

**Invariant:** from the moment Plantoir sees that the working folder's drive is gone until it is back, every command that needs the folder is grey, and the ones that do not are not.

The rule is `contracts/shared-rules.json` → `subjectMenus.whileTheFolderIsAway`. The message (packets F and G) and the path bar are not touched here.

## Premise, checked in the code

- The Mac already hears a drive mount or unmount, and already looks at folders off the main actor (`DeployFolderLooks` and `LooksAgainAtDeployFolders`, #986). Nothing greyed a command by either. Both are reused: `DeployFolderLooks.workingFolderDrives` is one more instance.
- **For the owner:** on a Mac a working folder on an external drive is refused when it is chosen (`WorkingFolderReach`, contract `workingFolderReach`, #290). So on a Mac this greying is hardly ever seen, and neither is the drive sentence of 225-F. It is built as ruled, on both computers.

## What it does

- `SubjectMenuRules.enabled(for:)` ends with a filter: while `folderIsAway`, only the contract's list stays, and Preview only as Stop Preview. `MenuRoute` asks again at the press.
- A window looks when it opens a folder, when a drive comes or goes, and when it comes to the front. The answer is kept by path, so a late one says nothing about the folder the window has by then.
- The section's page, Course Settings' Open in Obsidian, the sidebar's +, All Backups, the reference groups and the hidden pages' Review… and Dismiss follow it, with their ordinary help. Row menus leave the items out.
- The hidden pages' line and the problems are not read again while the course's folder cannot be seen, so they stay.
- From the review: Set School Year… on a reference course's page, Make the Map (Again), Put Everything Back and Finish, Fix with… and a row's repair, the unit word's Rename…, How I Teach, Plan a Unit with… and what shares a plan.
- From the confirmation (C1 to C4): the Preview offered in Course Settings after a change is saved, asked again before anything is stopped; the Planning tab's Reload and Open in Browser (which keeps its ordinary help: the page is not gone); Set Up This Folder. A click on a code on the Coverage tab opens and says nothing. The map and the plans are not read while the drive is away, and are read once it is back.
- From the second confirmation (D1): Rename… on a folder in Course Settings' two lists of folders. It moves the folder, so the pencil is greyed, the right-click menu leaves it out and a double-click does nothing.
- `DeployFolderTests` posted "became key" with no window (C5): both posts have one now.
- Ruling 228.1: the Planning tab's list of units, Back and Forward too, so the five controls over a plan go grey together and come back together (`planningBar`). The plan and the unit the list names stay.
- While the drive is gone the list of courses is kept, not read again. Once it is back, a list not read meanwhile, or lost before the look, is read by itself (`theFoldersDriveWentOrCameBack`).
- Edit ▸ Undo and Redo grey by their own rule, judged again both ways (`UndoMenuReading.folderDriveChanged`). Change Deploy Time… and Remove Scheduled Deploy are greyed: each is an Undo step kept in the folder.

## HIG, read live 2026-12-24

- Menus: "Show people when a menu item is unavailable. An unavailable menu item often appears dimmed and doesn’t respond to interactions." And: "If all of a menu’s items are unavailable, the menu itself needs to remain available so people can open it and learn about the commands it contains."
- The menu bar: "If a menu bar item isn’t actionable, disable the action instead of hiding it from the menu."
- Context menus: "Hide unavailable menu items, don’t dim them."

## Set aside (not built)

- The home folder itself on a drive, or a drive mounted inside the home folder.
- The drive goes while a command's own dialog is open.
- Planning tab: chosen for the first time while the drive is away, the tab is empty until the drive is back.
- A Planning tab's list of units already open as the drive goes stays open; a unit chosen from it then is still asked for.
- Course Settings' fields, switches and lists (+ and −) stay live: a change that cannot be saved says so itself.

## To prove

`WorkingFolderDriveAwayTests`, `SubjectMenuRulesTests`, `SubjectMenusHIGTests`; must-fail rows in `vm-tools/guest/225-e-mustfail.json` and `1068-g-mac-mustfail.json`.
