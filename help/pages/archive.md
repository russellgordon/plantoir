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

A course goes back into {{control:sidebarCoursesAndClubsGroup}}, and a section goes back into its course. A reference course goes back into {{control:referenceCourses}}. If a reference course there already has its name, both are kept. The restored one takes the next free name. It is selected in the sidebar, and is no longer listed as archived. To take this back, choose {{menu:editUndo}}.

## Keep an archived course for reference instead

Right-click the archived course and choose {{control:sidebarRowImportForReferenceMenuItem}}. The course goes into {{control:referenceCourses}}, where you can read it and copy pages from it. See [Bring in last year's courses](page:import-for-reference).

## Delete an archive

1. Select the row under {{control:sidebarArchived}}.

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

## What else is under Archived

Restoring a backup also puts something here. The version of the course you had before the restore moves to {{control:sidebarArchived}}. See [Back up a course and restore it](page:backups).

To go back to that version straight away, choose {{menu:editUndo}}. Later, for a course you teach, restore that version with the steps above. It comes back, and the course in {{control:sidebarCoursesAndClubsGroup}} moves to {{control:sidebarArchived}}.

## If it does not work

- **{{menu:restoreFromArchive}} is greyed.** Select a row under {{control:sidebarArchived}} first, or wait until a rename, a preview, a deploy, a copy or a restore of that course has finished. It waits for a running Undo or Redo too.
- **A course you teach has the same code as the archived one.** Restore still works for a course you teach. The archived copy comes back, and the course that was in {{control:sidebarCoursesAndClubsGroup}} moves to {{control:sidebarArchived}}. Nothing is written over.
- **The archived section's number is in use in its course.** Restore still works. The archived section comes back, and the section that was there moves to {{control:sidebarArchived}}. The two have changed places.
- **Restore is greyed for an archived section.** Its course is not in {{control:sidebarCoursesAndClubsGroup}}, so there is nothing to put the section into. Restore the course first, then the section.
- **There is no {{control:sidebarArchived}} group.** Nothing has been archived in this working folder.
