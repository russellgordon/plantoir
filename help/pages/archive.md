---
id: archive
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Views/SidebarView.swift
- mac-app/QuartzTeachers/Models/CourseArchiver.swift
- mac-app/QuartzTeachers/Models/ArchivedShelf.swift
- mac-app/QuartzTeachers/Models/ArchivedGroupActions.swift
- mac-app/QuartzTeachers/Models/ArchivedCourseSections.swift
- mac-app/QuartzTeachers/Models/SubjectMenuRules.swift
- mac-app/Tests/Goldens/menu-bar.txt
keywords:
- archive
- archived
- removed course
- deleted course
- removed section
- removed group
- restore a group
- bring back
- restore
- restore from archive
- undo remove
- delete archive
- delete a group
description: A removed course, section or group is moved to Archived in the sidebar, not deleted. You can put it back, keep a course for reference, or delete an archive.
---
Removing a course, a section or a group of reference courses does not delete it. Plantoir moves it to {{control:sidebarArchived}} in the sidebar, and you can put it back.

## Put it back

1. In the sidebar, find {{control:sidebarArchived}} and select the row of the course, section or group you removed. {{control:sidebarArchived}} is shown once something has been archived.

{{picture:archive-1}}
alt: The sidebar with the Archived group, and a removed course listed in it.

2. Choose {{menu:restoreFromArchive}}, or right-click the row and choose {{control:sidebarArchivedRestoreMenuItem}}.

A course goes back into {{control:sidebarCoursesAndClubsGroup}}, and a section goes back into its course. A reference course goes back into {{control:referenceCourses}}. If a reference course there already has its name, both are kept. The restored one takes the next free name. It is selected in the sidebar, and is no longer listed as archived. To take this back, choose {{menu:editUndo}}.

{{assistant}}
The archive of a course also holds a copy of the materials an assistant made for it. They are put back only when that folder is gone. See [Make a handout with an assistant](page:handouts-with-assistant).
{{/assistant}}

## A group you removed

A group you removed from {{control:referenceCourses}} is one row under {{control:sidebarArchived}}, with its courses inside it. Click the triangle beside the group to see them.

{{picture:archive-2}}
alt: Archived in the sidebar, with a removed group open to show its courses, and one course open to show its sections.

To bring back the group and every course in it, select the group's row and restore it with the steps above. The group is then selected in {{control:referenceCourses}}, with its courses in it. To take this back, choose {{menu:editUndo}} once: the group and all of those courses return to {{control:sidebarArchived}}.

To bring back one course only, select that course's row inside the group and restore it. It goes to the group its school year puts it in. The other courses stay in {{control:sidebarArchived}}.

## The sections of an archived course

Click the triangle beside an archived course to see its sections. A section there cannot be restored or deleted by itself. It comes back when you restore the course.

## Keep an archived course for reference instead

Right-click the archived course and choose {{control:sidebarRowImportForReferenceMenuItem}}. The course goes into {{control:referenceCourses}}, where you can read it and copy pages from it. See [Bring in last year's courses](page:import-for-reference).

## Delete an archive

1. Select the row of the course, section or group under {{control:sidebarArchived}}.

{{mac}}
2. Choose {{menu:courseDeleteArchive}}. Nothing is asked: the archive moves to the Trash.
3. To bring it back, choose {{menu:editUndo}} while it is still in the Trash.

On a drive with no Trash, a question asks first. Pressing {{control:sidebarNoTrashQuestionDeleteButton}} there deletes the archive for good.
{{/mac}}

{{windows}}
2. Choose {{menu:courseDeleteArchive}}. Nothing is asked, except in the two cases below: the archive moves to the Recycle Bin.
3. To bring it back, choose {{menu:editUndo}} while it is still in the Recycle Bin.

On a drive with no Recycle Bin, a question asks first. Pressing {{control:sidebarNoTrashQuestionDeleteButton}} there deletes the archive for good.

An archive that OneDrive keeps online only, with no copy on this {{machine}}, is asked about first too:

{{say:course-management#deleteArchive.oneDriveOnlineOnlyQuestion}}

For an archive that another service, such as Dropbox, keeps online only, the question says:

{{say:course-management#deleteArchive.anotherServiceOnlineOnlyQuestion}}

If you go ahead, the archive is deleted, and {{menu:editUndo}} cannot bring it back. If you cancel, it stays where it is.
{{/windows}}

Deleting a group you removed deletes every archive in it. While the group's row is selected, the command names how many archives that is. To bring back the group and all of its archives, choose {{menu:editUndo}} once. If a question asks first, it asks once for the whole group.

## What else is under Archived

Restoring a backup also puts something here. The version of the course you had before the restore moves to {{control:sidebarArchived}}. See [Back up a course and restore it](page:backups).

To go back to that version straight away, choose {{menu:editUndo}}. Later, for a course you teach, restore that version with the steps above. It comes back, and the course in {{control:sidebarCoursesAndClubsGroup}} moves to {{control:sidebarArchived}}.

## If it does not work

- **{{menu:restoreFromArchive}} is greyed.** First select the row of a course, section or group you removed. If it is still greyed, wait until a rename, a preview, a deploy, a copy or a restore of that course has finished. It waits for a running Undo or Redo too.
{{assistant}}
- **{{menu:restoreFromArchive}} is greyed for a course, and nothing is at work on it.** The drive that holds the materials an assistant made for the course may not be connected. See [Make a handout with an assistant](page:handouts-with-assistant).
{{/assistant}}
- **Restore is greyed for a group.** Plantoir is still working on one of its courses. Wait until that has finished.
- **A section inside an archived course cannot be restored.** It comes back only with its course. Select the course's row and restore the course.
- **A course you teach has the same code as the archived one.** Restore still works for a course you teach. The archived copy comes back, and the course that was in {{control:sidebarCoursesAndClubsGroup}} moves to {{control:sidebarArchived}}. Nothing is written over.
- **The archived section's number is in use in its course.** Restore still works. The archived section comes back, and the section that was there moves to {{control:sidebarArchived}}. The two have changed places.
- **Restore is greyed for a section you removed.** Its course is not in {{control:sidebarCoursesAndClubsGroup}}, so there is nothing to put the section into. Restore the course first, then the section.
- **There is no {{control:sidebarArchived}} group.** Nothing has been archived in this working folder.
