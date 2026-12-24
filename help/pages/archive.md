---
id: archive
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Views/SidebarView.swift
- mac-app/QuartzTeachers/Models/CourseArchiver.swift
- mac-app/QuartzTeachers/Models/SubjectMenuRules.swift
- mac-app/Tests/Goldens/menu-bar.txt
keywords:
- archive
- archived
- removed course
- deleted course
- removed section
- bring back
- restore
- restore from archive
- undo remove
- delete archive
description: A removed course or section is moved to Archived in the sidebar, not deleted. You can put it back, keep it for reference, or move it to the Trash.
---
Removing a course or a section does not delete it. Plantoir moves it to {{control:sidebarArchived}} in the sidebar, and you can put it back.

## Put it back

1. In the sidebar, find the {{control:sidebarArchived}} group and select the row of the course or section. The group is shown once something has been archived.

{{picture:archive-1}}
alt: The sidebar with the Archived group, and a removed course listed in it.

2. Choose {{menu:restoreFromArchive}}, or right-click the row and choose {{control:sidebarArchivedRestoreMenuItem}}.

A course goes back into {{control:sidebarCoursesAndClubsGroup}}, and a section goes back into its course. It is selected in the sidebar, and is no longer listed as archived.

If a course or a section of that name is there already, it moves to {{control:sidebarArchived}} first, and the archived one takes its place. A course kept for reference comes back beside the one that has its name, with a number after its own. To take any of this back, choose Undo from the Edit menu.

## Keep an archived course for reference instead

Right-click the archived course and choose {{control:sidebarRowImportForReferenceMenuItem}}. The course goes onto the {{control:referenceCourses}} shelf, where you can read it and copy pages from it. See [Bring in last year's courses](page:import-for-reference).

## Delete an archive

1. Select the row under {{control:sidebarArchived}}.
2. Choose {{menu:courseDeleteArchive}}. Nothing is asked: the archive moves to the Trash.
3. To bring it back, choose Undo from the Edit menu while it is still in the Trash.

On a drive with no Trash, a question asks first. Pressing {{control:sidebarNoTrashQuestionDeleteButton}} there deletes the archive for good.

## What else is under Archived

Restoring a backup also puts something here. The version of the course you had before the restore moves to {{control:sidebarArchived}}. See [Back up a course and restore it](page:backups).

[Rename or remove a course](page:rename-remove) has the steps for removing.

## If it does not work

- **{{menu:restoreFromArchive}} is greyed.** Select a row under {{control:sidebarArchived}} first. If a section is selected, its course may be archived too: restore the course first, then the section. If the course is being previewed, deployed or copied, wait for that to finish.
- **There is no {{control:sidebarArchived}} group.** Nothing has been archived in this working folder.
