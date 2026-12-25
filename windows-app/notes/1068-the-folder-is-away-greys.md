# The working folder's drive is gone: its commands are greyed (#1068, ruling 225.5)

**Invariant:** from the moment Plantoir sees that the working folder's drive is gone until it is back, every command that needs the folder is grey, and the ones that do not are not.

Written on the Mac, **not built**. The rule is `contracts/shared-rules.json` → `subjectMenus.whileTheFolderIsAway`. The message (packets F and G) and the path bar are not touched here.

## Premise, checked in the code

- The app already hears a drive come or go (`Services/DriveChanges.cs`, used by `FolderTrail.xaml.cs`) and already looks at folders off the window's thread (`FolderLooks`, #986). Nothing greyed a command by either. Both are reused: `WorkingFolderDrive.Looks` is one more `FolderLooks`.
- `LastWorkingFolder.WhyItCannotBeReopened` already told "the drive is not connected" from "gone". Its test is now `DriveIsNotConnected`, asked by both, so a folder merely moved is never greyed.

## What it does

- `SubjectMenuRules.Enabled` ends with a filter: while `FolderIsAway`, only `NeedNoFolder` stays, and Preview only as Stop Preview. `MenuRoute` asks the same rule again at the press.
- A window looks when a drive comes or goes, when it comes to the front, and when it opens another folder. The answer is kept by folder, so a late one says nothing about the folder the window has by then.
- The section's page (Deploy, Preview unless it is Stop, Open in Obsidian, the hidden pages' Review… and Dismiss), Course Settings' Open in Obsidian, the sidebar's + and −, All Backups' buttons, and the pages of a backup, an archive and an empty folder follow it, with their ordinary help.
- Row menus leave the items out (`ReadsAgainWhileOpen`). A menu with nothing left shows its items greyed, the existing rule of `LeaveOutWhatCannotBeUsed`.
- The hidden pages' line is not read again while the course's folder is not there, so it stays. The problems' line needs nothing here: its records are under `%LOCALAPPDATA%`, and Show and Dismiss stay live.
- Edit ▸ Undo and Redo keep their own rule, judged again when the drive goes and when it is back.
- From the review: Set School Year… on a reference course's page, Make the Map (Again), Finish and Put Everything Back, Fix with… and a row's repair, the unit word's Rename…, How I Teach, Plan a Unit with… and what shares a plan, and Delete in an open All Backups.
- From the confirmation (C1 to C4): the Preview offered in Course Settings after a change is saved, asked again before anything is stopped; the Planning tab's Reload and Open in Browser (which keeps its ordinary help: the page is not gone); Set Up This Folder. A click on a code on the Coverage tab opens and says nothing. `PlanningTabView.LookAgain` reads nothing while the drive is gone.
- From the second confirmation (D1): Rename… on a folder in Course Settings' two lists of folders. It moves the folder, so the pencil is greyed, the right-click menu leaves it out, and a double-click and F2 do nothing (F2 is still spent, so it never renames the course). The rows are not drawn again when the drive goes, so the selection and the keyboard stay.
- Ruling 228.1: the Planning tab's list of units, Back and Forward too, so the five controls over a plan go grey together and come back together (`planningBar`). The plan and the unit the list names stay. A unit pressed in a list still open as the drive went changes nothing.
- While the drive is gone the list of courses is kept, not read again. Once it is back, a list not read meanwhile, or lost before the look, is read by itself (`WorkspaceViewModel.ReadTheFolderIfOwed`). The Coverage and Planning tabs and the shares are likewise not read from a folder that is not there.
- A folder that opens is never away, whatever is said of its root (a network share whose top folder cannot be looked at).

## Guidance

- Microsoft, Menus (Windows UX guidelines): "Disable menu items that don't apply to the current context, instead of removing them. Doing so makes menu bar contents stable and easier to find." Of context menus: "Remove rather than disable context menu items that don't apply to the current context."
- Apple HIG, The menu bar and Context menus: quoted in `mac-app/notes/1068-the-folder-is-away-greys.md`; the same two rules.

## Set aside (not built)

- Another drive takes the same letter: the drive is there, so nothing is greyed.
- The drive goes while a command's own dialog is open.
- Planning tab: chosen for the first time while the drive is away, the tab is empty until the drive is back.
- Course Settings' fields, switches and lists (+ and −) stay live: a change that cannot be saved says so itself.

## To prove

Ruling 228.1: `vm-tools/guest/1068-g-win-proof.json`, 6 rows, written on a Mac and not built. `vm-tools/guest/225-e-win-proof.json`, 26 rows. `FolderDriveAwayUiTests` takes a drive letter with `subst`: a virtual machine only. One step leaves the window in front, so the drive's own notice must be heard; if only that step fails, `subst` may not raise the notice: try a detached virtual disk.
