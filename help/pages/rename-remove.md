---
id: rename-remove
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Views/SidebarView.swift
- mac-app/QuartzTeachers/Models/CourseRenamer.swift
- mac-app/QuartzTeachers/Models/CourseRenameStopped.swift
- contracts/course-management.json
- contracts/shared-rules.json
- mac-app/Tests/Goldens/menu-bar.txt
keywords:
- rename course
- change course code
- course code
- could not be renamed
- try again
- remove course
- delete course
- remove section
- delete section
- archive
- archived
- no longer teach
- get it back
description: Change a course's code, and remove a course or a section. Removing moves it to the Archived group in the sidebar and deletes nothing.
---
This page covers two things: changing a course's code, and removing a course or a section you no longer teach. Removing deletes nothing. What you remove moves to {{control:sidebarArchived}}, and can be brought back.

## Change a course's code

{{menu:courseRename}} changes the course's code, the short name it has in the sidebar. It does not change the course's name. The name is a field in the course's settings: see [Change a course's settings](page:course-settings).

1. In the sidebar, select the course.
2. Choose {{menu:courseRename}}. You can also right-click the course and choose {{control:sidebarRenameMenuItem}}.

{{mac}}
Pressing Return with the course selected does the same. The course's row becomes a field, with the code selected.
{{/mac}}

{{windows}}
Pressing {{key:courseRename}} with the course selected does the same. A dialog opens, titled Rename and the course's code. Its field holds the code, selected.
{{/windows}}

{{picture:rename-remove-1}}
alt: A course's row in the sidebar turned into a field, with the course's code selected for typing.

{{mac}}
3. Type the new code and press Return. To leave the code as it was, press Escape.
{{/mac}}

{{windows}}
3. Type the new code and press {{control:sidebarRenameMenuItem}}, or the Enter key. To leave the code as it was, press {{control:cancel}} or the Escape key.
{{/windows}}

To take a rename back afterwards, choose {{menu:editUndo}}.

What changes and what does not:

- The course's name, its backups and the addresses of its websites stay as they are.
- A backup made before the rename keeps the old code. Restoring it brings back a course with the old code, beside the renamed one.
- If a section of the course was set to deploy on a schedule, the rename turns that off, and an alert tells you. Schedule it again with {{menu:scheduleDeploy}} if you still want it. See [Schedule a deploy for later](page:schedule-deploy).

If the course is open in Obsidian, an alert says so. Press {{control:renameCourseCloseObsidianAndRename}}: Plantoir closes Obsidian, renames the course, and opens Obsidian again.

## Remove a course

1. In the sidebar, select the course.
2. Choose {{menu:removeCourse}}. You can also press the Delete key, or the minus button under the sidebar.

The course and all of its sections move to {{control:sidebarArchived}}, at the bottom of the sidebar. If the course is open in Obsidian, an alert first asks whether to close Obsidian and remove the course.

If a deploy was scheduled for the course, it is turned off. A banner across the top of the window says so, and stays until you dismiss it.

To take the removal back straight away, choose {{menu:editUndo}}. The scheduled deploy comes back with the course if its time has not passed. To bring the course back later, choose {{menu:restoreFromArchive}}. [Bring back a removed course](page:archive) has the steps.

## Remove a section

1. In the sidebar, select the section.
2. Choose {{menu:removeSection}}. The section moves to {{control:sidebarArchived}}.

If the section is the only one the course has, the whole course moves to {{control:sidebarArchived}}.

To take the removal back, choose {{menu:editUndo}}.

## If the course could not be renamed

Plantoir says so, and the course keeps its old code. For ICS3U, the message has this title:

{{say:shared-rules#problemMessages.messages[37].says ~ ICS3U could not be renamed ; course = ICS3U}}

Under the title is the reason, and what to do about it.

- Another change to the course is still being made:
  {{say:shared-rules#undo.wording.refusedForAnotherChange.renameCourse ; CODE = ICS3U}}
  {{say:shared-rules#undo.wording.refusedForAnotherChange.waitAMoment}}
{{mac}}
- The disk is full:
  {{say:shared-rules#undo.savesOfSeveralPages.aFullDisk.sentences.mac}}
- The course's folder is locked:
  {{say:course-management#renameCourseThatStopped.wording.locked.mac ; FOLDER = ICS3U}}
{{/mac}}
{{windows}}
- The disk is full:
  {{say:shared-rules#undo.savesOfSeveralPages.aFullDisk.sentences.windows}}
- Another program has the course's folder open, or something in it:
  {{say:course-management#renameCourseThatStopped.wording.inUse.windows ; FOLDER = ICS3U}}
{{/windows}}
- Something else stopped it:
  {{say:course-management#backups.stoppedByTheBackup.wording.anyOther}}

Follow what the message says. Then press {{control:renameTryAgain}}. Plantoir uses the code you typed, so you do not type it again. {{control:cancel}} leaves the old code.

{{windows}}
If the message came before you had typed a code, {{control:renameTryAgain}} opens the Rename dialog.
{{/windows}}

Another reason is that the working folder already has something with that code. Press {{control:ok}}, then rename the course again and type a different code.

The same message comes up for a club, with the club's name in it.

## If it does not work

- **{{menu:courseRename}} is greyed.** The course is kept for reference, or it is being previewed or deployed. Stop the preview, or wait for the deploy to finish.
- **Text under the field says the code cannot be used.** It says why. Type a different code.
- **Plantoir says the course could not be renamed.** See the part on a course that could not be renamed, above.
- **Plantoir says the course or section could not be removed, because another change is still being made.** Nothing was changed. The message ends: {{say:shared-rules#undo.wording.refusedForAnotherChange.waitAMoment}}
- **An alert says a scheduled deploy may still run.** Plantoir could not turn off a deploy that was scheduled under the old code. It may still try to deploy under that code. After the scheduled time, look at the section's website, and deploy the section yourself if you need to.
- **{{menu:removeCourse}} or {{menu:removeSection}} is greyed.** A copy of the course is being saved. Wait until it has finished. A section of a reference course cannot be removed.
{{assistant}}
- **{{menu:removeCourse}}, or {{menu:removeSection}} on a course's only section, is greyed, and no copy is being saved.** The drive that holds the materials an assistant made for the course may not be connected. See [Make a handout with an assistant](page:handouts-with-assistant).
{{/assistant}}

{{assistant}}
{{menu:courseRename}} is also greyed while Claude, Codex or GitHub Copilot is open on the course from Plantoir. Finish with the assistant first.
{{/assistant}}
