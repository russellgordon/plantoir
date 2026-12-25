---
id: replace-reference-course
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Models/ReferenceReplaceWording.swift
- mac-app/QuartzTeachers/Models/ReferenceCourseRule.swift
- mac-app/QuartzTeachers/Views/Wizard/KeepACopyForReferenceSheet.swift
- mac-app/QuartzTeachers/Views/Wizard/ImportCoursesForReferenceSheet.swift
keywords:
- replace
- keep both
- already exists
- swap
- newer copy
- fresher copy
- second copy
- reference course
- backup
- undo
description: When a reference course of that name already exists, Plantoir asks whether to keep both or replace the old one. It backs up the old one first.
---
You bring in a course for reference, and that school year or group already has one with the same code. Plantoir asks what to do: keep both, stop, or put the new one in place of the old one.

## When Plantoir asks

The question opens when you press the button that brings the course in. This happens in three places:

- the {{sheet}} that {{menu:courseKeepACopyForReference}} opens;
- the {{sheet}} that {{menu:fileImportCoursesForReference}} opens, when it holds one course;
- {{control:newCourseOrClub}}, when the course is being made for reference.

## Steps

1. Read the question. Its title names the course and where it already is.
2. Read the facts under it:
   - {{control:replaceReferenceCourseQuestionAlreadyThereRow}}: how many sections and pages the course in {{control:referenceCourses}} has.
   - {{control:replaceReferenceCourseQuestionKeptOnRow}}: the day it was kept, when Plantoir knows it.
   - {{control:replaceReferenceCourseQuestionBackedUpAsRow}}: the name its backup will have under {{control:sidebarBackupsGroup}} in the sidebar, if you replace it.
   - {{control:replaceReferenceCourseQuestionKeepBothAddsRow}}: the name the new course will have, if you keep both.

{{picture:replace-reference-course-1}}
alt: The question asked when a reference course of that name already exists, with its facts and three buttons.

3. Choose one:
   - {{control:replaceReferenceCourseQuestionKeepBothButton}} brings the new course in beside the old one, with a number after its code. The old one is not touched.
   - {{control:replaceReferenceCourseQuestionStopButton}} makes nothing. You can choose a different school year or group instead.
   - {{control:replaceReferenceCourseQuestionReplaceButton}} puts the new course in place of the old one. Plantoir backs up the old one and checks the backup first.

To take back what you chose, choose {{menu:editUndo}}.

## Get the old one back later

Restore its backup. It is listed under {{control:sidebarBackupsGroup}} in the sidebar. See [Back up a course and restore it](page:backups).

## If it does not work

These stop only {{control:replaceReferenceCourseQuestionReplaceButton}}. You can still keep both.

- **The backup could not be made, or it is incomplete.** Nothing is replaced, and Plantoir says so.
- **The reference course is busy.** Wait until Plantoir has finished working on it, then try again.
- **The reference course is open in Obsidian.** Close the course in Obsidian, then try again.
- **A file in the reference course is open in another program.** Plantoir names the file when it can. Close the file, then try again.
- **The reference course has been moved or changed.** Nothing is replaced. Choose again.
- **The disk filled while you were importing a course.** Plantoir says: {{say:shared-rules#referenceCourses.importing.wording.diskIsFull}} It also says: {{say:shared-rules#referenceCourses.importing.wording.theOldOneIsAsItWas ; course = ICS3U}}
- **For any other reason, the course could not be replaced.** Nothing in it is changed.

{{windows}}
- **The reference course's folder is open in another window or program.** This can be a File Explorer window that shows a folder of the course. Close that window or program, then try again.
{{/windows}}
