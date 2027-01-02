---
id: backups
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Views/AllBackupsView.swift
- mac-app/QuartzTeachers/Views/SidebarView.swift
- mac-app/QuartzTeachers/Models/CourseArchiver.swift
- mac-app/QuartzTeachers/Models/OneSectionRestore.swift
- mac-app/QuartzTeachers/Views/Settings/BackupsSettingsView.swift
- mac-app/QuartzTeachers/Views/Helpers/FactsQuestionSheet.swift
- contracts/course-management.json
- mac-app/Tests/Goldens/menu-bar.txt
keywords:
- backup
- backups
- back up
- back up now
- restore
- restore from backup
- restore one section
- restore a section
- one section
- undo everything
- go back
- delete backup
- all backups
- backup limit
- limit
- backups removed
- oldest backups
description: A backup is a copy of a whole course saved at one moment. You can make one, see the ones Plantoir made, restore one, and delete the ones you no longer need.
---
A backup is a copy of a whole course, saved at one moment. You can make one whenever you like, and Plantoir makes some by itself. Restoring a backup puts the course back as it was at that moment. Some backups can put back one section alone.

## Back up a course

1. In the sidebar, select the course, or one of its sections.
2. Choose {{menu:courseBackUpNow}}, or right-click the course and choose {{control:sidebarCourseBackUpNowMenuItem}}.

The backup is listed under {{control:sidebarBackupsGroup}} in the sidebar, and that group opens. A backup holds the whole course, with its Media folder. You can back up a course while its preview is running.

{{assistant}}
The backup also holds a copy of the materials an assistant made for the course. The backups Plantoir makes by itself do not. The materials count toward the space that backups may use. When you restore the backup, they are put back only when that folder is gone. See [Make a handout with an assistant](page:handouts-with-assistant).
{{/assistant}}

Making a backup changes nothing in the course, so {{menu:editUndo}} does not list it. To be rid of a backup, delete it.

## The backups Plantoir makes by itself

Plantoir saves a copy of a course by itself before certain changes:

- before every change made from the Section or Classes menu, such as publishing pages or re-dating classes;
- before it gets a section ready for the start of the year;
- before it renames what the course calls a unit;
- before a page is copied into the course with Copy a Page;
- before a reference course is replaced.

{{assistant}}
Plantoir also saves a copy before an assistant changes a course.
{{/assistant}}

A backup saved before one of the last four reads as made by you, and is kept as your own backups are.

To take a course to another computer or working folder, make a backup with {{menu:courseBackUpNow}}.

## See your backups

The {{control:sidebarBackupsGroup}} group appears in the sidebar once there is a backup. Its first row is {{control:sidebarAllBackupsRow}}, and each backup has a row of its own below. Hold the pointer over a backup's row to read when it was made and why.

Select a backup's row to see the same facts in the window, with how long the backup is kept. Buttons under them restore the backup or delete it.

Select {{control:sidebarAllBackupsRow}} to see every backup in a table:

- {{control:allBackupsColumnCourse}}: the course the backup is of.
- {{control:allBackupsColumnMade}}: when it was made.
- {{control:allBackupsColumnMadeBy}}: {{control:allBackupsMadeByYou}}, or the Section or Classes menu, whichever made it, with the number of the section.
- {{control:allBackupsColumnKept}}: {{control:allBackupsKeptUntilYouDeleteIt}}, or {{control:allBackupsKeptUntilReplaced}}.

{{picture:backups-1}}
alt: All Backups, a table of every backup with the course, when it was made and who made it.

{{assistant}}
A backup made before an assistant changed a course reads as made by the assistant, with the number of the section.
{{/assistant}}

## What Plantoir keeps

- Plantoir never deletes a backup you made. {{control:allBackupsColumnKept}} reads {{control:allBackupsKeptUntilYouDeleteIt}} for these.
- Of the backups the Section and Classes menus made, Plantoir keeps the five most recent for each course, between the two menus. Older ones are deleted for good. To keep a version for longer, choose {{menu:courseBackUpNow}}.

{{assistant}}
Of the backups made for an assistant, Plantoir also keeps the five most recent for each course, counted apart. It never deletes one that an open conversation with an assistant could still restore from.
{{/assistant}}

{{mac}}
Backups also have a limit you choose. Past it, Plantoir may move the oldest backups it made by itself to the Trash, so fewer than five may be left. The last part of this page is about that limit.
{{/mac}}

{{windows}}
Backups also have a limit you choose. Past it, Plantoir may move the oldest backups it made by itself to the Recycle Bin, so fewer than five may be left. The last part of this page is about that limit.
{{/windows}}

## Restore a backup

1. Under {{control:sidebarBackupsGroup}} in the sidebar, select the backup's row.
2. Choose {{menu:courseRestoreFromBackup}}, or right-click the row and choose {{control:sidebarRowRestoreMenuItem}}. A question opens.
3. Read the question. It gives the date and time the backup was made, and says the course goes back to how it was then. Anything added since is not in the backup.

{{picture:backups-2}}
alt: The question asked before a backup is restored, with the date and time of the backup and a Restore button.

4. Press {{control:sidebarRestoreQuestionRestoreButton}}.

{{mac}}
No button in the question is the default, so pressing Return does nothing. Pressing Escape cancels.
{{/mac}}

{{windows}}
The question opens with {{control:cancel}} ready, so pressing Enter cancels. Pressing Escape cancels too.
{{/windows}}

Nothing is lost. The version you had moves to {{control:sidebarArchived}} in the sidebar, and the backup is kept.

To take the restore back, choose {{menu:editUndo}}. Later, for a course you teach, you can restore the version in {{control:sidebarArchived}} instead. It comes back, and the course in {{control:sidebarCoursesAndClubsGroup}} moves to {{control:sidebarArchived}}. [Bring back a removed course](page:archive) has the steps.

A backup made before you renamed the course comes back as a second course, under the code it had then. This happens when no course in the sidebar has that code. The question then says so in a row of its own, in place of saying that the course goes back. The renamed course stays as it is. To take the second course away again, choose {{menu:editUndo}}.

## Restore one section

A backup that Plantoir made before a change to one section can put back that section alone. This matters when you have worked on your other sections since. Restoring the whole course would take that work back too.

For such a backup the question has three buttons. One cancels. The other two are:

- **{{control:sidebarRestoreQuestionRestoreWholeCourseButton}}** puts every section back, as the steps above do.
- **{{control:sidebarRestoreQuestionRestoreSectionButton}}**, where {N} is the number of the section. It puts back that section's pages, its settings on the pages every section shares, its class dates and its record of what was published. It leaves your other sections alone.

{{mac}}
None of the three is the default. Pressing Return does nothing, so you choose by pressing a button. Pressing Escape cancels.
{{/mac}}

{{windows}}
The question opens with the button that cancels ready, so pressing Enter or Escape cancels. To restore, you choose by pressing one of the other two buttons.
{{/windows}}

Either way, the course as it is now moves to {{control:sidebarArchived}} first, and the backup is kept. To take either restore back, choose {{menu:editUndo}}.

After one section is restored, an alert says the section is back and gives the backup's date and time. It may add one of these:

- A shared page made since the backup is now hidden from that section. The backup has no such page, so that section's students could not see it then.
- A shared page kept the setting it has now, because Plantoir could not change the settings at the top of it.
- A shared page could not be saved, so it was left as it is. Its setting for that section may not be what the backup had.
- The section still goes to the website address it has now. A restore never changes where students read a section.

The website students read does not change until the section is next deployed.

The question offers one section only when all of these are true:

- Plantoir made the backup before a change to one section. A backup you made with {{menu:courseBackUpNow}} is of the whole course, and is restored whole.
- The backup holds that section's folder.
- The course still has that section.
- The course is not kept for reference.
- No rename is left unfinished in the course. This is a rename of what the course calls a unit, or of a folder, that stopped part way. Some pages then carry the new names and some the old, and the section can only come back with the whole course.
- The course names its class pages and its folders as it did when the backup was made. The naming differs after a finished change to what units are called, or after a folder was renamed or removed. The section can then only come back with the whole course.

{{assistant}}
A backup made before an assistant changed one section offers that section in the same way.
{{/assistant}}

## Delete a backup

1. Select the backup's row. In {{control:sidebarAllBackupsRow}} you can select several rows.
2. Choose {{menu:courseDeleteBackup}}, right-click the row and choose {{control:sidebarRowDeleteBackupMenuItem}}, or press the Delete key. In {{control:sidebarAllBackupsRow}}, a button beside the table does the same, and its name says how many backups it will delete.

{{mac}}
3. Nothing is asked: each backup moves to the Trash. To bring them back, choose {{menu:editUndo}} while they are still in the Trash. Several deleted together come back together.

On a drive with no Trash, a question asks first. Pressing {{control:sidebarNoTrashQuestionDeleteButton}} there deletes the backup for good. With several backups selected on such a drive, nothing is deleted, and an alert names each one. Delete them there one at a time.
{{/mac}}

{{windows}}
3. Nothing is asked, except in the two cases below: each backup moves to the Recycle Bin. To bring them back, choose {{menu:editUndo}} while they are still in the Recycle Bin. Several deleted together come back together.

On a drive with no Recycle Bin, a question asks first. Pressing {{control:sidebarNoTrashQuestionDeleteButton}} there deletes the backup for good. With several backups selected, a backup on such a drive is not deleted. An alert names it and says what to do.

A backup that OneDrive keeps online only, with no copy on this {{machine}}, is asked about first too:

{{say:course-management#deleteBackup.oneDriveOnlineOnlyQuestion.message}}

For a backup that another service, such as Dropbox, keeps online only, the question says:

{{say:course-management#deleteBackup.anotherServiceOnlineOnlyQuestion.message}}

If you go ahead, the backup is deleted, and {{menu:editUndo}} cannot bring it back. If you cancel, it stays where it is.

With several backups selected, Plantoir asks once, before anything is deleted, and says how many of them are kept online only. If you go ahead, every selected backup is deleted. {{menu:editUndo}} then brings back the ones that went to the Recycle Bin, and not the ones kept online only. If you cancel, none is deleted.
{{/windows}}

## The limit on backups

You choose one limit, and it applies to every working folder. Each folder's backups are counted on their own, all of its courses together.

1. Choose {{menu:settings}}.
2. Select {{control:plantoirSettingsBackupsPane}}. The pane says what your backups use now. With more than one working folder open, it names the folder it is counting, which is the one in front.
3. Choose a limit from the menu, or choose to have no limit.

{{control:backupsPaneShowAllBackups}} in the same pane takes you to {{control:sidebarAllBackupsRow}}, where you can delete the backups you no longer need.

What happens at the limit:

{{mac}}
- After Plantoir saves a backup by itself, it checks the limit. If the backups are over it, Plantoir moves the oldest ones it made by itself to the Trash, until the rest fit.
- Plantoir never removes a backup you made. {{say:course-management#backups.spaceLimit.alert.second}}
- It never removes the newest backup in the working folder, or one that {{menu:editUndo}} still needs.
- If your own backups alone pass the limit, nothing is removed. The pane then says that the backups kept until you delete them are over the limit. Delete some, or choose a higher limit.
- A backup removed this way is not listed by {{menu:editUndo}}. While it is still in the Trash, you can put it back from there. Do it soon: later, some of its pictures may be missing.
{{/mac}}

{{windows}}
- After Plantoir saves a backup by itself, it checks the limit. If the backups are over it, Plantoir moves the oldest ones it made by itself to the Recycle Bin, until the rest fit.
- Plantoir never removes a backup you made. {{say:course-management#backups.spaceLimit.alert.second}}
- It never removes the newest backup in the working folder, or one that {{menu:editUndo}} still needs.
- If your own backups alone pass the limit, nothing is removed. The pane then says that the backups kept until you delete them are over the limit. Delete some, or choose a higher limit.
- A backup removed this way is not listed by {{menu:editUndo}}. While it is still in the Recycle Bin, you can put it back from there. Do it soon: later, some of its pictures may be missing.
{{/windows}}

The first time your backups come close to the limit, an alert says so:

{{say:course-management#backups.spaceLimit.alert.title}}

The alert says what your backups use and what the limit is. Press {{control:backupsLimitAlertOpenSettings}} to look at the limit, or {{control:backupsLimitAlertNotNow}} to carry on. The alert is shown once only. Plantoir removes nothing until you have answered it.

## If it does not work

- **{{menu:courseBackUpNow}} is greyed.** A copy of that course is already being saved. Wait until it has finished.
{{assistant}}
- **{{menu:courseBackUpNow}} is greyed, and no copy is being saved.** The drive that holds the materials an assistant made for the course may not be connected. See [Make a handout with an assistant](page:handouts-with-assistant).
{{/assistant}}
- **{{menu:courseRestoreFromBackup}} or {{menu:courseDeleteBackup}} is greyed.** Select a backup's row in the sidebar first.
- **{{menu:courseRestoreFromBackup}} is greyed with a backup's row selected.** Wait until the copy or rename under way in that course has finished.
{{assistant}}
- **{{menu:courseRestoreFromBackup}} is greyed with a backup's row selected, and nothing is at work on the course.** The drive that holds the materials an assistant made for the course may not be connected. See [Make a handout with an assistant](page:handouts-with-assistant).
{{/assistant}}
- **An alert says the course was left as it was.** The restore could not start or finish, and nothing in the course changed. The alert gives the reason, such as a locked file or too little free space. Put that right, then restore again.
- **An alert says the course was restored, but some pictures are missing.** It lists them. Wait until the working folder has finished syncing, then restore the same backup again. Or copy those pictures into Media yourself.
- **An alert says Plantoir could not finish tidying up after an earlier restore.** The course was not restored, and nothing was changed. A program that syncs your files may have some of them open. Wait a moment, then press {{control:restoreNotTidiedTryAgain}}.
- **An alert says a restore did not finish.** The course was left as it was. The backup is still under {{control:sidebarBackupsGroup}}, and you can restore it again.
- **The question has no button for one section.** The backup is of the whole course, or the course has changed in one of the ways listed under Restore one section. Restore the whole course, or leave things as they are.
- **You pressed the button for one section and an alert says it cannot be put back on its own.** The course changed after the question opened. Nothing was changed and nothing was moved to {{control:sidebarArchived}}. The whole course can still be restored.
- **An alert says the section is being changed right now.** Restore the section once that has finished.
- **An alert says the section was left as it was.** The restore could not finish, and the alert gives the reason. Nothing in the section changed.
- **An alert says the restore stopped part way.** The section may hold some files from the backup and some as they were. Nothing was deleted. The alert names the folder that holds the files set aside, and the course as it was is in {{control:sidebarArchived}}.
- **An alert says the backup could not be saved.** The alert says: {{say:course-management#backups.sharedMedia.wording.backupCouldNotBeSaved}}
