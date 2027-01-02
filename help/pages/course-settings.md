---
id: course-settings
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Views/CourseSettings/CourseSettingsView.swift
- mac-app/QuartzTeachers/Views/CourseSettings/CourseDetailView.swift
- mac-app/QuartzTeachers/Views/CourseSettings/SidebarVisibilityTableView.swift
- mac-app/QuartzTeachers/Views/CourseSettings/MyProgressSettingsView.swift
- mac-app/QuartzTeachers/Models/CourseSettingsWording.swift
- mac-app/QuartzTeachers/Models/SpecialNames.swift
- contracts/shared-rules.json
- mac-app/Tests/Goldens/menu-bar.txt
keywords:
- course settings
- settings
- course name
- change the name
- footer
- licence
- license
- language
- sidebar
- My progress
- success criteria headings
- curriculum connection
- curriculum connections
- hide folder
- save
- revert
- saved
description: Where a course's settings are, what each part of the form holds, and how a change is saved.
---
A course's settings are one long form. This page says how to open it, what each part holds, and when a change takes effect.

## Open the settings

1. In the sidebar, select the course itself, not one of its sections. Its settings show in the window.

{{picture:course-settings-1}}
alt: A course's settings at the top of the form, with the Course name field.

{{assistant}}
A bar with two tabs shows above the form when Claude Code, Codex or GitHub Copilot is installed on this {{machine}}. The tabs are {{control:courseDetailSettingsTab}} and {{control:courseDetailPlanningTab}}. The settings are on the first.
{{/assistant}}

## The parts of the form

The parts come in this order.

| Part | What it holds |
|---|---|
| {{control:courseSettingsOverallPart}} | {{control:courseSettingsCourseName}}, {{control:languageAndRegion}}, {{control:showPageReadTimeEstimatesToStudents}}, {{control:sidebarFoldersExpandWhenClicking}}, and {{control:unitWordField}} with its {{control:unitWordRename}} button. |
| {{control:deployingPart}} | Where the sections deploy, and {{control:howLateSetting}}. |
| {{control:courseSettingsFooterPart}} | The footer of the website's pages. |
| {{control:courseSettingsPrintingPart}} | What is printed in the corners of a handout: the school's name, the blanks to fill in, and the course's code. |
| {{control:courseSettingsContentStructurePart}} | The lists of folders and files that every section shares, and that each section has for itself. It also holds the choice of how a page's curriculum connection looks. |
| {{control:courseSettingsMarksPart}} | {{control:foldersWhoseWorkCountsForMarks}}, with a link under it to the list of folders Plantoir uses. |
| {{control:courseSettingsMyProgressPart}} | The switch {{control:myProgressInclude}}, and the list {{control:myProgressHeadings}}. |
| {{control:courseSettingsSidebarVisibilityPart}} | A table with three columns: {{control:sidebarVisibilityHideColumn}}, {{control:sidebarVisibilityExpandableColumn}} and {{control:sidebarVisibilityFolderOrFileColumn}}. Each folder or file has a row, with a tick box in the first two columns. |
| {{control:courseSettingsSectionSettingsPart}} | How each section's website looks. The {{control:sectionSettingsFor}} button chooses the section. This part also has the {{control:sectionSettingsAdvanced}} fold-down. |

{{assistant}}
At the end of {{control:courseSettingsPrintingPart}} is {{control:materialsFolder}}. It is the folder where an assistant puts the materials it makes for this course. It shows when Claude Code, Codex or GitHub Copilot is installed on this {{machine}}, or when an assistant has already made that folder. A course kept for reference shows it too. See [Make a handout with an assistant](page:handouts-with-assistant).
{{/assistant}}

A club has one more part, {{control:courseSettingsMeetingPagesPart}}, after the first. It is named {{control:courseSettingsClassPagesPart}} if the club calls a meeting a class. It shows the words chosen when the club was made, and they cannot be changed there. A club's first part also has a field for its short label. An older club whose code ends in a grade, such as ROBOT12, may not have the field. Its website always shows its code.

A course that is not a club has the same field only if its website shows a short label in place of the course's code. To show the code again, clear the field, then deploy the section. Once you leave the settings, the field does not come back.

{{picture:course-settings-2}}
alt: The Content Structure and Marks parts of a course's settings, with the lists of shared folders and the folders whose work counts for marks.

{{picture:course-settings-3}}
alt: The Sidebar Visibility table, with a row for each folder or file and tick boxes under Hide and Expandable.

These pages cover the parts in detail:

- [Choose where a section deploys](page:destinations) and [Schedule a deploy for later](page:schedule-deploy)
- [A handout that prints](page:printing)
- [Shared folders and section folders in Course Settings](page:course-folders)
- [The folders Plantoir treats specially](page:special-folders)
- [Change what units are called](page:unit-word)
- [Let students track their progress](page:my-progress)
- [Change how a section's site looks](page:section-look)

{{assistant}}
{{control:courseSettingsOverallPart}} also holds the two switches for the curriculum map, {{control:includeTheCurriculumCoverageMap}} and {{control:explainTheMapOnThePage}}. The second is greyed unless the first is on.
{{/assistant}}

## What Hide and Expandable do

The two tick boxes in the {{control:courseSettingsSidebarVisibilityPart}} table change the sidebar of the class website, and nothing else.

- **{{control:sidebarVisibilityHideColumn}}** keeps the folder or file out of the website's sidebar. Its pages are still on the website. Students can follow a link to them and can find them by searching, and a published page stays published. A tick here does not keep a page from students. To do that, hide the page: see [Publish or hide pages for a section](page:publish-pages).
- **{{control:sidebarVisibilityExpandableColumn}}** makes a folder open in the sidebar, with its pages listed under it. A folder without the tick shows as its name alone, and clicking the name opens the folder's own page.

## The My progress page and its headings

The {{control:courseSettingsMyProgressPart}} part decides whether each section's website has a page that counts the boxes a student has ticked.

- **{{control:myProgressInclude}}** is the switch for the page.
- **{{control:myProgressHeadings}}** lists the headings whose tick boxes are counted. The list is greyed while the switch is off, and its headings are kept.

Until you add a heading of your own, the list shows Plantoir's usual headings in grey.

{{mac}}
1. To add a heading, press + under the list, type the heading, and press Return.
2. To change a heading, double-click it, type the new words, and press Return. Pressing Escape leaves the heading as it was.
{{/mac}}

{{windows}}
1. To add a heading, press + under the list, type the heading, and press Enter.
2. To change a heading, double-click it, type the new words, and press Enter. Pressing Escape leaves the heading as it was.
{{/windows}}

3. To remove a heading, select it and press − under the list.

The usual headings, shown in grey, cannot be removed. When you remove the last heading of your own, they come back.

Each of these can be taken back with {{menu:editUndo}}.

[Let students track their progress](page:my-progress) says what to write on a page.

## How a page's curriculum connection looks

A page can end with a part named Curriculum connection, which lists the expectations the page addresses. The setting named {{control:curriculumConnectionsSetting}}, in {{control:courseSettingsContentStructurePart}}, has two choices:

- **{{control:curriculumConnectionsListed}}** shows the words of every expectation on the page.
- **{{control:curriculumConnectionsFolded}}** shows one line, which a reader opens to see the expectations.

A picture under each choice shows the difference. When you choose one, Plantoir changes the course's pages to match. Class pages are left as they are. A page you copy from another course takes this course's choice.

This change is not one that {{menu:editUndo}} takes back. To go back, choose the other one.

The setting changes only how this part of a page looks. The course's curriculum map counts the same expectations either way.

## Change the course's name

Type the new name in the {{control:courseSettingsCourseName}} field. The name is not the code. To change the code, see [Rename or remove a course](page:rename-remove).

## How changes are saved

Each change is saved as you make it. What you type in a field is saved when you leave the field. To take a change back, choose {{menu:editUndo}}.

A change reaches students at each section's next deploy.

Renaming a folder and renaming the unit word each happen when you press the button in their own {{sheet}}.

## If it does not work

- **A preview does not show a change you made.** A preview keeps the settings it started with. If a preview of the course is open when you change a setting, a notice appears with a {{control:courseSettingsPreviewAgain}} button:
  {{say:shared-rules#specialNames.settingsSavedWhilePreviewing.message}}
- **A deploy went out without a change you made.** A deploy uses the settings as they are when it starts. Deploy the section again.
- **You changed a setting while the course was being deployed.** That deploy uses the settings from before the change:
  {{say:shared-rules#specialNames.settingsSavedWhilePublishing.message}}
- **An alert says a setting could not be changed.** A change, or a rename of a folder no section has yet, stopped part way and Plantoir could not finish it. Choose {{control:settingNotChangedPutItBack}} to return to what the alert names. {{control:settingNotChangedNotNow}} leaves it, and Plantoir settles it the next time it opens.
- **An alert says the curriculum connections were not changed.** Its title is the one for the choice you made:
  {{say:shared-rules#curriculumRules.connectionForms.courseChange.message.titles.folded}}
  {{say:shared-rules#curriculumRules.connectionForms.courseChange.message.titles.listed}}
  Plantoir changes every page or none. If one page cannot be changed, no page is, and the setting goes back to the choice you had. The alert says so, then says what stopped the change, and names the page if one page did. Another program may have the page open, or the page may be locked. Put that right, then choose Try Again in the alert. A page or a folder that could not be read is named this way:
  {{say:shared-rules#curriculumRules.connectionForms.courseChange.message.wording.pageCouldNotBeRead ; page = Testing Conductivity}}
  {{say:shared-rules#curriculumRules.connectionForms.courseChange.message.wording.folderCouldNotBeOpened ; folder = Labs}}
- **A heading in the {{control:myProgressHeadings}} list is marked.** The heading is already in the list, and a sentence under the list says so. The list is saved as it was before you typed. Type a different heading, or press Escape.
- **A folder you removed here, and made again in Obsidian, is not on the site.** Anything removed in these settings stays off the site until you add it back here. Other new folders and files made in Obsidian are added to the site at the next preview.
