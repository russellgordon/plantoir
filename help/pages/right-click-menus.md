---
id: right-click-menus
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Views/SidebarView.swift
- mac-app/QuartzTeachers/Views/AllBackupsView.swift
- contracts/shared-rules.json
- mac-app/Tests/Goldens/menu-bar.txt
keywords:
- right-click
- right click
- control-click
- context menu
- shortcut menu
- sidebar menu
- row menu
- menu on a course
- menu on a section
- missing menu item
- item missing
- greyed
description: Right-click a row in the sidebar for a menu of what you can do with that course, section, backup or archive.
---
Right-click a row in the sidebar to open a menu for that row. The menu holds what you can do with that one course, section, group, backup or archive.

{{mac}}
Holding the Control key as you click does the same as a right-click.
{{/mac}}

{{windows}}
To open a menu of the menu bar from the keyboard, press the Alt key and let it go. A letter shows under each menu's name. Press that letter to open the menu, then press the letter beside the item you want. A greyed item has no letter.

If you last clicked in the preview, no letters show.
{{/windows}}

## Steps

1. Right-click a row in the sidebar. A menu opens beside the pointer.
2. Choose an item.

## An item that is missing

A row's menu is about that one row, at that moment. The menu bar's menus always hold every item, and grey the ones that cannot be used now.

A row's menu works the other way. An item that cannot be used now is left out. It is not greyed, and the menu gives no reason. So when an item you expect is not in a row's menu, it is waiting for something.

Common reasons an item cannot be used:

- The course is being previewed or deployed.
- A copy of the course is being saved.
- {{menu:editUndo}} is still putting part of the course back.
- A folder of the course is being renamed.
- The course is kept for reference. Its pages cannot be changed, so the items that change pages are never in its menu.

The item can be used again when that has finished.

## A course you teach

{{picture:right-click-menus-1}}
alt: The menu that opens on a course's row in the sidebar, with Back Up Now among its items.

Each item below is named by its place in the menu bar. The row's menu shows the last part of the name.

{{mac}}
- {{menu:courseOpenInObsidian}} opens the course in Obsidian. It needs Obsidian installed. See [Write a class page in Obsidian](page:write-in-obsidian).
- {{menu:courseKeepACopyForReference}} cannot be used while the course is being previewed or deployed.
- {{menu:courseRename}} turns the row into a field for a new course code. See [Rename or remove a course](page:rename-remove).
- {{menu:addSection}}. See [Add a section](page:add-section).
- {{menu:courseCopyAPageFromThisCourse}}. See [Copy a page from another course](page:copy-a-page).
- {{menu:courseBackUpNow}}. See [Back up a course and restore it](page:backups).
- {{menu:removeCourse}} is last. It moves the course to {{control:sidebarArchived}} and deletes nothing.
{{/mac}}

{{windows}}
- {{menu:courseOpenInObsidian}} opens the course in Obsidian. It needs Obsidian installed. See [Write a class page in Obsidian](page:write-in-obsidian).
- {{menu:courseKeepACopyForReference}} cannot be used while the course is being previewed or deployed.
- {{menu:courseRename}} opens a dialog for a new course code. See [Rename or remove a course](page:rename-remove).
- {{menu:addSection}}. See [Add a section](page:add-section).
- {{menu:courseCopyAPageFromThisCourse}}. See [Copy a page from another course](page:copy-a-page).
- {{menu:courseBackUpNow}}. See [Back up a course and restore it](page:backups).
- {{menu:removeCourse}} is last. It moves the course to {{control:sidebarArchived}} and deletes nothing.
{{/windows}}

{{menu:courseRename}} and {{menu:addSection}} cannot be used while the course is being previewed or deployed. {{menu:courseBackUpNow}} and {{menu:removeCourse}} cannot be used while a copy of the course is being saved.

{{mac}}
The menu also holds {{menu:courseShowInFinder}} and {{menu:courseNewTerminalAtFolder}}, which open the course's folder. These two are always there.
{{/mac}}

{{windows}}
The menu also holds {{menu:courseShowInFinder}} and {{menu:courseNewTerminalAtFolder}}, which open the course's folder. These two are always there.
{{/windows}}

{{assistant}}
The menu also holds {{menu:courseReviseWith}}, which lists the assistants set up on this {{machine}}. It ends with {{menu:reviseWithSetUpAnAssistant}}, and holds only that item when none is set up. {{menu:courseReviseWith}} is not in the menu while Claude, Codex or GitHub Copilot is open on the course from Plantoir. It is also missing while the assistant that runs on this {{machine}} has its window open on the course. It comes back when that session is finished or that window is closed. {{menu:courseRename}} and {{menu:addSection}} cannot be used while Claude, Codex or GitHub Copilot is open on the course from Plantoir. On a PC, they also cannot be used while the assistant that runs on this {{machine}} has its window open on the course. See [Revise a course with Claude Code, Codex or GitHub Copilot](page:revise-with).
{{/assistant}}

## A section

{{picture:right-click-menus-2}}
alt: The menu that opens on a section's row in the sidebar, with Publish Pages among its items.

- {{menu:sectionOpenInObsidian}} needs Obsidian installed.
- {{menu:sectionOpenInBrowser}} and {{menu:stopShowingDeployedFolder}} are shown only when they apply. See [Open a section's site in your browser](page:open-in-browser).
- {{menu:publishPages}} and {{menu:hidePages}}. See [Publish or hide pages for a section](page:publish-pages).
- {{menu:publishClassForDate}}. See [Publish the class for a date](page:publish-class-for-date).
- {{menu:addClass}}. See [Add a class](page:add-next-class).
- {{menu:scheduleDeploy}}, when the section has no deploy scheduled. When it has one, the menu holds {{menu:changeDeployTime}} and {{menu:removeScheduledDeploy}} in its place. See [Schedule a deploy for later](page:schedule-deploy).
- {{menu:getReadyForStartOfYear}}. See [Get ready for the start of the year](page:start-of-year).
- {{menu:publishPagesThatLinksLeadTo}} is shown only when Plantoir has a list of hidden pages that links lead to. See [Publish the pages a class page links to](page:links-checklist).
- {{menu:removeSection}} is last. It moves the section to {{control:sidebarArchived}}.

The four items for publishing pages and adding a class cannot be used while the section or its course is busy. A deploy of the section is one such time. {{menu:removeSection}} cannot be used while a copy of the course is being saved.

In a club, the items that name a class name a meeting.

Some commands are in the menu bar only. {{menu:preview}} and {{menu:deploy}} are two of them.

{{mac}}
The menu also holds {{menu:sectionShowInFinder}} and {{menu:sectionNewTerminalAtFolder}}, which open the section's folder.
{{/mac}}

{{windows}}
The menu also holds {{menu:sectionShowInFinder}} and {{menu:sectionNewTerminalAtFolder}}, which open the section's folder.
{{/windows}}

{{assistant}}
The menu also holds {{menu:sectionReviseWith}}. As well as the assistants in a course's menu, it can list the assistant that runs on this {{machine}}.
{{/assistant}}

## A course kept for reference

A reference course cannot be changed, so its menu is shorter:

- {{menu:courseOpenInObsidian}}, when Obsidian is installed.
- {{menu:courseSetSchoolYear}}. See [Set the school year of a reference course](page:school-year).
- {{menu:courseMoveToGroup}}. See [Organise Reference Courses](page:reference-groups).
- {{menu:courseCopyAPageFromThisCourse}}.
- {{menu:courseBackUpNow}}.
- {{menu:removeCourse}}.

{{mac}}
The menu also holds {{menu:courseShowInFinder}} and {{menu:courseNewTerminalAtFolder}}, which open the course's folder.
{{/mac}}

{{windows}}
The menu also holds {{menu:courseShowInFinder}} and {{menu:courseNewTerminalAtFolder}}, which open the course's folder.
{{/windows}}

A section of a reference course offers {{menu:sectionOpenInObsidian}} and no command that changes it.

A group you made has a menu too, for renaming and removing it. A group for a school year has none, because neither can be done to it. A right-click on a group's row acts on that group. The Course menu holds the same two commands, and there they act on the group that is selected. See [Organise Reference Courses](page:reference-groups).

## A backup or an archive

- A backup's row offers {{control:sidebarRowRestoreMenuItem}}, {{control:sidebarRowImportForReferenceMenuItem}} and {{control:sidebarRowDeleteBackupMenuItem}}. See [Back up a course and restore it](page:backups).
- The row of an archived course or section offers {{control:sidebarArchivedRestoreMenuItem}} and an item that deletes the archive. The menu bar names that item {{menu:courseDeleteArchive}}. An archived course also offers {{control:sidebarRowImportForReferenceMenuItem}}. An archived section does not. See [Bring back a removed course](page:archive).
- The row of a group under {{control:sidebarArchived}} offers {{control:sidebarArchivedRestoreMenuItem}}, which brings back the group and every course in it. It also offers an item that deletes every archive in the group, and names how many that is.
- A section inside an archived course has no menu. It comes back only with its course.

The item that restores cannot be used while a folder of its course is being renamed or a copy of that course is being saved. An archived row's also waits while that course is being previewed, deployed or restored, and while an Undo or a Redo is running. A section you removed has none while its course is not in {{control:sidebarCoursesAndClubsGroup}}.

{{assistant}}
An archived row's item waits as well while Claude Code, Codex or GitHub Copilot, opened through Plantoir, is revising that course.
{{/assistant}}

For a group under {{control:sidebarArchived}}, {{control:sidebarArchivedRestoreMenuItem}} waits until every course in it can be restored.

While it waits, the item is not in the group's menu.

{{mac}}
The menu of a backup, and of an archived course or section, also holds {{control:showInFinder}}. It shows the backup or the archive in the Finder.
{{/mac}}

{{windows}}
The menu of a backup, and of an archived course or section, also holds {{control:showInFinder}}. It shows the backup or the archive in File Explorer.
{{/windows}}

## If it does not work

- **An item is not in the row's menu.** It cannot be used at the moment. It is in the menu bar too, greyed until it can be used.
- **The menu bar's item is greyed too.** Select the row first. The menu bar acts on the row that is selected, and greys what does not fit it.
