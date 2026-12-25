---
id: unit-word
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Views/CourseSettings/UnitWordRenameSheet.swift
- mac-app/QuartzTeachers/Models/UnitWordRenameWording.swift
- mac-app/QuartzTeachers/Views/CourseSettings/CourseSettingsView.swift
- contracts/shared-rules.json
- contracts/class-planning.json
- contracts/course-management.json
keywords:
- unit
- units
- unit word
- module
- modules
- thread
- threads
- rename unit
- rename units
- what units are called
- class page names
description: Change the word a course uses for a unit, such as Module or Thread. Plantoir renames every class page and the links to them.
---
Class pages are named with the course's word for a unit, as in Unit 1, Day 1. If your school says Module or Thread, you can change the word, and Plantoir renames the class pages to match.

## Steps

1. In the sidebar, select the course. Its settings show.

{{mac}}
2. In the first part of the form, the row {{control:unitWordField}} shows the word the course uses now. Press the {{control:unitWordRename}} button beside it. A {{sheet}} opens, with the present word in its title.
{{/mac}}

{{windows}}
2. In the first part of the form, the row {{control:unitWordField}} shows the word the course uses now. Press the {{control:unitWordRename}} button beside it. Plantoir looks over the pages first, which can take a moment. A {{sheet}} opens, with the present word in its title.
{{/windows}}

3. Type the new word. The grey word in an empty field is only a prompt, and an empty field is refused. To go back to Unit, type Unit.

{{mac}}
4. Wait a moment while Plantoir looks over the pages. The {{sheet}} then shows how many class pages would be renamed, and in which sections. It also shows an example of a new name, how many links would be changed to match, and what is not changed. If no class page uses the old word, only the course's settings change.
{{/mac}}

{{windows}}
4. The {{sheet}} shows how many class pages would be renamed, and in which sections. It also shows an example of a new name, how many links would be changed to match, and what is not changed. If no class page uses the old word, only the course's settings change.
{{/windows}}

{{picture:unit-word-1}}
alt: The {{sheet}} that renames the unit word, saying how many class pages and links would change, with the Rename button.

5. Press {{control:unitWordRenameSheetRenameButton}}. Plantoir saves a backup of the whole course first, then renames the pages.

When it has finished, Plantoir says what the word is now, and how many pages and links it changed.

## What is renamed and what is not

- **Every numbered class page, in every section.** With the word Module, Unit 1, Day 1 becomes Module 1, Day 1, and so on.
- **Links to those pages.** They follow the new names, including links that show other words.
- **New class pages.** They are named with the new word from now on.
- **Not the other pages.** A page such as Field Trip or Unit 2 Test, and each section's front page, keep their names.
- **Not your sentences.** A sentence that mentions a unit by its number stays as you wrote it.

## What students see

Students see no change until a section is next deployed. Plantoir reminds you when the rename is done:

{{say:shared-rules#specialNames.renameUnitWord.donePublish}}

## Change it back

Choose {{menu:editUndo}}. The menu item names the rename, and choosing it puts the class pages, the links and the word back as they were. See [Undo and redo](page:undo).

You can also rename the word again, back to what it was.

The backup Plantoir saved first is a last resort. It is listed with the course's other backups: see [Back up a course and restore it](page:backups).

Taking the rename back does not change a website already deployed. If you deployed a section after the rename, take back the deploy first, or deploy the section again.

## If it does not work

- **{{control:unitWordRename}} is greyed.** The course numbers its pages one after another, as a club does. Its word was chosen when it was made and cannot be renamed.
- **The course is being previewed or deployed.** Stop that first, then rename.
- **A page is in the way.** A section already has a page with one of the new names, and nothing is renamed. Move or rename that page first.
- **A page could not be read.** Nothing is renamed. Wait until the working folder has finished syncing, and try again.
- **The backup could not be made.** Nothing is renamed. Plantoir names the course that could not be backed up and says what to do, which is usually this:
  {{say:course-management#backups.stoppedByTheBackup.wording.anyOther}}

{{mac}}
- **The disk is full:**
  {{say:shared-rules#specialNames.renameUnitWord.problems.aFullDisk.title.mac}}
  {{say:shared-rules#specialNames.renameUnitWord.problems.aFullDisk.sentence}}
{{/mac}}

{{windows}}
- **The backup could not be made because a file is in use.** The message names the file if it is one you can see, and the program using it when Windows can tell:
  {{say:course-management#backups.stoppedByTheBackup.wording.closeThatFile}}
- **The disk is full:**
  {{say:shared-rules#specialNames.renameUnitWord.problems.aFullDisk.title.windows}}
  {{say:shared-rules#specialNames.renameUnitWord.problems.aFullDisk.sentence}}
- **A page is in use.** Another program has it open. The page is named as File Explorer shows it, so a section's front page is index:
  {{say:shared-rules#specialNames.renameUnitWord.problems.aPageInUse.title ; page = Unit 1, Day 3}}
  {{say:course-management#backups.stoppedByTheBackup.wording.closeThatFile}}
{{/windows}}

When the message has a Try Again button, pressing it renames with the word you typed. If you press Cancel in that message, the {{sheet}} is there again with your word still in it.

- **The rename stopped part way.** Plantoir recognises this. Open the {{sheet}} again, type the same new word, and press {{control:unitWordRenameSheetRenameButton}} to finish.
- **The word is refused.** A word with a digit or a comma in it cannot be used. Neither can an empty field, or the word the course already uses.
