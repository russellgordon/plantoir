---
id: reference-groups
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Views/ReferenceShelfHeading.swift
- mac-app/QuartzTeachers/Views/Wizard/ReferenceGroupNameSheet.swift
- mac-app/QuartzTeachers/Models/ReferenceGroupWording.swift
- mac-app/QuartzTeachers/Models/ReferenceGroupActions.swift
- mac-app/QuartzTeachers/App/SubjectMenus.swift
keywords:
- groups
- group
- organise
- organize
- reference courses
- new group
- move to group
- rename group
- remove group
- school year
description: Reference Courses, in the sidebar, groups its courses by school year. You can make groups of your own, move courses into them, and rename or remove them.
---
{{control:referenceCourses}}, in the sidebar, groups its courses by school year. You can also make groups of your own and move courses into them.

## How the courses are arranged

Each course kept for reference sits in the group for the school year it was taught in. A course with no year sits in a group named {{control:referenceShelfSchoolYearOther}}. [Set the school year of a reference course](page:school-year) changes a course's year.

## The menu on the heading

The {{control:referenceCourses}} heading has a button that shows three dots in a circle. A screen reader names it {{control:referenceShelfActionsButton}}. It opens a menu with two items: {{control:referenceShelfNewReferenceCourseMenuItem}} and {{control:referenceShelfNewGroupMenuItem}}.

{{picture:reference-groups-1}}
alt: The menu on the Reference Courses heading, open, with New Reference Course and New Group.

{{control:referenceShelfNewReferenceCourseMenuItem}} puts a ready-made course in {{control:referenceCourses}}. See [Bring in last year's courses](page:import-for-reference).

## Make a group

1. Open the menu on the {{control:referenceCourses}} heading and choose {{control:referenceShelfNewGroupMenuItem}}. A {{sheet}} titled {{control:referenceGroupSheetNewGroupTitle}} opens.
2. Type the group's name in the {{control:referenceGroupSheetNameField}} field.
3. Press {{control:referenceGroupSheetCreateButton}}.

A group's name can be at most 40 characters. It cannot be a school year, because each school year has a group of its own. It cannot be a name another group already has.

## Move a course into a group

1. In the sidebar, select the reference course.
2. Choose {{menu:courseMoveToGroup}}, or right-click the course and choose {{control:referenceShelfMoveToGroupMenuItem}}. A list of groups opens. The group for the course's own school year comes first, then the groups you made, from A to Z. A checkmark shows the group the course is in now.
3. Choose a group. Or choose {{control:referenceShelfNewGroupMenuItem}} at the end of the list, which makes a group and moves the course into it.

{{picture:reference-groups-2}}
alt: Reference Courses in the sidebar, with a group the teacher made, and a course inside it.

## Select a group

A group has a row of its own in the sidebar. Click the row to select it, as you select a course. Clicking the triangle beside it only opens or closes the group.

With a group selected, the window asks you to select a course or section, as when nothing is selected. The Course menu's two commands for groups act on the selected group. They are greyed while a course is selected, even a course inside the group.

## Rename a group

1. In the sidebar, select the group.
2. Choose {{menu:courseRenameGroup}}, or right-click the group and choose {{control:referenceShelfRenameGroupMenuItem}}. A {{sheet}} titled {{control:referenceGroupSheetRenameGroupTitle}} opens.

{{mac}}
Pressing Return with the group selected does the same.
{{/mac}}

{{windows}}
Pressing F2 with the group selected does the same.
{{/windows}}

3. Type the new name and press {{control:referenceGroupSheetRenameButton}}.

A group for a school year keeps the year as its name, so it cannot be renamed.

## Remove a group

In the sidebar, select the group. Choose {{menu:courseRemoveGroup}}, or right-click the group and choose {{control:referenceShelfRemoveGroupMenuItem}}. You can also press the Delete key, or the minus button under the sidebar. The group and every course in it move to {{control:sidebarArchived}}, at the bottom of the sidebar. To take this back, choose {{menu:editUndo}}: the group comes back with its courses in it. If the group had courses in it, you can also restore it later from {{control:sidebarArchived}}. See [Bring back a removed course](page:archive).

To keep a course, move it to another group first.

Only a group you made can be removed.

## If it does not work

- **{{menu:courseMoveToGroup}} is greyed.** No course kept for reference is selected. Groups are for reference courses only, and a group's own row is not a course.
- **Plantoir says you already have that course kept for reference in that group.** Two reference courses with the same code cannot share a group. Choose a different group. To put a newer copy in place of an older one, see [Replace a reference course](page:replace-reference-course).
- **{{menu:courseRemoveGroup}} is greyed, or {{control:referenceShelfRemoveGroupMenuItem}} is not in the group's own menu.** No group you made is selected, or one of the group's courses is previewing, deploying, being copied, or open in Obsidian. Select the group's own row, let that work finish, or close the course in Obsidian.
{{assistant}}
- **{{menu:courseRemoveGroup}} is greyed, and none of these is the reason.** The drive that holds the materials an assistant made for one of the courses may not be connected. See [Make a handout with an assistant](page:handouts-with-assistant).
{{/assistant}}
- **{{menu:courseRenameGroup}} is greyed.** No group is selected, or the selected group is for a school year. All three items, {{menu:courseMoveToGroup}} included, are also greyed when Plantoir cannot read how the groups are arranged: see the next point.
- **The heading's menu shows {{control:referenceShelfStartTheGroupsAgainMenuItem}}.** This item appears only when Plantoir cannot read how the groups are arranged. Choose it, and every reference course goes back to the group its school year puts it in. The groups you made are taken away. Nothing inside the courses changes. To take this back, choose {{menu:editUndo}}.
