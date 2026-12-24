---
id: rename-remove
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Views/SidebarView.swift
- mac-app/QuartzTeachers/Models/CourseRenamer.swift
- mac-app/Tests/Goldens/menu-bar.txt
keywords:
- rename course
- change course code
- course code
- remove course
- delete course
- remove section
- delete section
- archive
- archived
- no longer teach
- get it back
description: Change a course's code with Course ▸ Rename, and remove a course or a section, which moves it to Archived without deleting anything.
---
This page covers two things: changing a course's code, and removing a course or a section you no longer teach. Removing deletes nothing. What you remove moves to Archived, and can be brought back.

## Change a course's code

{{menu:courseRename}} changes the course's code, the short name it has in the sidebar. It does not change the course's name. The name is a field in the course's settings: see [Change a course's settings](page:course-settings).

1. In the sidebar, select the course.
2. Choose {{menu:courseRename}}, or press Return. You can also right-click the course and choose {{control:sidebarRenameMenuItem}}. The course's row becomes a field, with the code selected.

{{picture:rename-remove-1}}
alt: A course's row in the sidebar turned into a field, with the course's code selected for typing.

3. Type the new code and press Return. To leave the code as it was, press Escape.

To take a rename back afterwards, choose {{menu:editUndo}}.

What changes and what does not:

- The course's name, its backups and the addresses of its websites stay as they are.
- If a section of the course was set to deploy on a schedule, the rename turns that off, and an alert tells you. Schedule it again with {{menu:scheduleDeploy}} if you still want it. See [Schedule a deploy for later](page:schedule-deploy).
- If the course is open in Obsidian, an alert says so. Press {{control:renameCourseCloseObsidianAndRename}}: Plantoir closes Obsidian, renames the course, and opens Obsidian again.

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

## If it does not work

- **{{menu:courseRename}} is greyed.** The course is kept for reference, or it is being previewed or deployed. Stop the preview, or wait for the deploy to finish.
- **Text under the field says the code cannot be used.** It says why. Type a different code.
- **An alert titled {{control:renameCourseCouldNotRename}} appears.** It gives the reason. One reason is that the working folder already has something with that code.
- **An alert says the course or section could not be renamed or removed, because another change is still being made.** Nothing was changed. The alert ends: {{say:shared-rules#undo.wording.refusedForAnotherChange.waitAMoment}}
- **An alert says a scheduled deploy may still run.** Plantoir could not turn off a deploy that was scheduled under the old code. It may still try to deploy under that code.

{{assistant}}
{{menu:courseRename}} is also greyed while Claude, Codex or GitHub Copilot is open on the course from Plantoir. Finish with the assistant first.
{{/assistant}}
