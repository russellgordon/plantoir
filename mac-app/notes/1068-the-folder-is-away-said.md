**Invariant:** on a Mac, a command chosen while the working folder cannot be opened says that, and never says something else about the course.

# A command chosen while the working folder is away says so (#1068, ruling 225.5, packet 225-F)

The rule is `contracts/shared-rules.json` → `aCommandWhileTheFolderIsAway`, with a row in `problemMessages`. The greying is 225-E's and is not touched.

## What each command said with the folder gone, and says now

| Command | Before | True? | Now |
|---|---|---|---|
| Back Up Now | The backup could not be made | Yes | Its own |
| Preview | Cannot Preview Yet: the folder is missing a piece | Yes | Its own |
| Put Everything Back, Finish | Its own message again | Yes | Its own |
| Get Ready for the Start of the Year | The section has no first class (`noFirstClass`) | No | The message |
| Publish Pages, Hide Pages | No page to publish or hide (`menuNoHiddenPages`, `menuNoVisiblePages`) | No | The message |
| Publish Class for a Date, Re-date, Roll Over, Make Room, Add Class | No class dates, no classes, or no such course | No | The message |
| Undo Last Change, Rebuild Preview | A sentence about the course | No | The message |
| Pages Hidden from Students, Review… | Nothing, or that a preview is needed first | No | The message |
| Dismiss, on that line | Nothing, and the line came back | Silent | The message; the line stays |
| Deploy | No question about later classes, then a failure in the progress | No | The message |
| Undo, Redo | Nothing could be taken back | No | The message |
| New Course, Add Section, Copy a Page, Keep a Copy, Schedule Deploy, Set School Year, Rename, groups | The sheet opened and failed at its last button, in the system's words | Late | The message, before the sheet |
| Restore, Delete Backup, Delete Archive, Import for Reference, Remove | The system's reason | Poor | The message |
| Reload Courses | The list went, and the window asked for a folder | No | The message |
| Show in Finder, New Terminal, Open in Obsidian | Nothing | Silent | The message |
| Revise With…, Fix with…, Plan a Unit with… | Opened in no folder, or blamed the assistant's own program | No | The message |
| Make the Map (Again), a code on the map | Stopped the preview; said the page is gone | No | The message |
| Planning's Reload, Open in Browser, sharing a plan | Nothing, or a failure | No | The message |
| Unit word's Rename, a folder's Rename, How I Teach, the Preview offered in Course Settings, Set Up This Folder | A failure at the end | Late | The message |

Read from the source, not run one by one.

## What was built

- One door, `WorkspaceModel.whenTheFolderIsThere` (`Models/WorkspaceModel+TheFolderIsAway.swift`), which asks the disk at the press. `MenuRoute.run` asks it for the whole menu bar; the buttons, row menus and keys call it themselves.
- Try Again keeps the command. It goes on once the message has left the window, since most commands refuse while a sheet is up, and once the greying has seen the drive.
- A command that began with the folder there asks again before it says anything from an empty reading: the page lists, the class dates, a plan, a write that changed nothing, Get Ready and the hidden pages. The message is then over the open sheet, and Try Again keeps what was chosen.
- Deploy: when the unticked classes could not be hidden because the folder went, an empty folder read as "none is still visible" and the deploy went ahead. It stops now.
- A backup asked for in a folder that had gone made an empty folder where it was, so the next command found one there and spoke of the course again. It fails first now, with the same message (`CourseArchiver.backingUp`). Windows must be checked for the same.
- One alert, `StoppedChangeAlert`, which every one of those sheets had; the window has it too. It has a third form, OK alone.
- An assistant's own answers are not changed: only the menu's functions (`SectionVerbs`) carry it.

## HIG, read live 2026-12-25

- Feedback, Best practices: "Show people when a command can’t be carried out and help them understand why."
- Alerts, Content: "As much as possible, describe what happened, the context in which it happened, and why."
- Alerts, Buttons: "Always use “Cancel” to title a button that cancels the alert’s action." and "Always place the default button on the trailing side of a row or at the top of a stack." and "In informational alerts only, you can use “OK” for acceptance".
- Writing, Best practices: "When an error message is necessary, display it as close to the problem as possible, avoid blame, and be clear about what someone can do to fix it."

## For the owner

- On a Mac a working folder on an external drive is refused when it is chosen (#290). So the drive message is hardly ever met on a Mac; "It can’t be found." is the one a teacher will see.

## Set aside (not built)

- A folder in the Trash says "It can’t be found."; there is no drawing for it. One that Plantoir is not allowed to read goes on as today.
- The home folder itself on a drive.
- Another empty folder of the same name put where the working folder was: it opens, so it is not away.
- A dialog of another kind already open when the folder goes (New Course, Copy a Page, Schedule Deploy and the like) keeps its own failure at its last button.
- The hidden pages' line can go by itself when the window comes to the front after the folder was moved.
- The Planning tab's unit list, Back and Forward: with the owner already.

## What Windows must match (225-G)

- The rule set above, with the buttons in Windows' order, and one trail line each time ("working folder not reopened", "a command that needs it").
- `QuestionDialogScanTests.cs` needs its entry for `commandNeedsTheFolder`, and is red until then: both halves join one tree.
- Its places: `SectionVerbDialog.cs` 176, `StartOfYearDialog.cs` 34, `SectionDetailView.xaml.cs` 1373 and 1472, `SidebarPane.Menus.cs` 643, `AssistWorkspace.cs` 247, `LastWorkingFolder.cs` 44.
- The Mac's: the door and the words, `Models/WorkspaceModel+TheFolderIsAway.swift`; asking again at a plan and a write, `Models/SectionVerbs.swift` (`plan`, `perform`); Deploy's stop, `Views/Section/SectionDetailVerbs.swift` (`answerAtDeploy`).

## Help sentences owed

One place in Help: "If Plantoir says that your working folder could not be opened, it was moved, or its drive is not connected. If you moved it, choose File ▸ Open Working Folder…, then choose it again."

## Issue #1190

Closes its Mac part, the message. Windows' message is 225-G.

## To prove

`CommandWhileTheFolderIsAwayTests`; must-fail rows in `vm-tools/guest/225-f-mustfail.json`. The new tests need the new code to compile, so each was seen red through its row, not before the code was written. Read from the source and not pressed: the buttons and row menus, Deploy's stop, Publish and Hide's empty list.
