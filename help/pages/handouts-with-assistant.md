---
id: handouts-with-assistant
checked: 2.0.0
covers:
- support/agent_guidance/skills/plantoir-handouts/SKILL.md
- contracts/app-rules.json
keywords:
- handout
- materials
- materials folder
- handouts
- worksheet
- worksheets
- quiz
- quizzes
- answer key
- answer keys
- answers
- solutions
- hints
- PDF
- print
- printed
- paper
- assistant
- Claude
- Codex
- GitHub Copilot
- Tectonic
- Poppler
description: Ask Claude, Codex or GitHub Copilot for a printed handout, worksheet or quiz as a PDF, with its answer key, kept outside the course.
---
An outside assistant can make paper for your class: a handout, a worksheet, a warm-up, a review sheet or a quiz, as a PDF. Its answer key is made from the same source, so the two do not drift apart. The assistant does this work, following a guide that Plantoir gives it.

Plantoir needs no assistant, and a page of a class website can be printed without one. See [A handout that prints](page:printing). This page is about Claude Code, Codex and GitHub Copilot: see [About the assistants (optional)](page:assistants).

## Ask for a handout

1. In the sidebar, select the course. Choose {{menu:courseReviseWithClaude}}, {{menu:courseReviseWithCodex}} or {{menu:courseReviseWithCopilot}}. A terminal window opens with the assistant started. See [Revise a course with Claude Code, Codex or GitHub Copilot](page:revise-with).
2. Read its first reply. The opening message asks the assistant to say, in one sentence, that it can make printed handouts, worksheets and quizzes with their answer keys.
3. Ask for what you want, in your own words. Say what it is for, and which class or unit.

{{picture:handouts-with-assistant-1}}
alt: An assistant's window with a teacher's request for a handout typed in it.

4. Say which kind you want, if it asks. The guide has the assistant offer a PDF made only for printing, or a page on the class website that prints. This page is about the first.
5. Read where it keeps the files. Each course has a folder for its materials, named for the course, such as ICS3U Materials. It is in your working folder, beside the folder named `courses`. The assistant makes the folder with the first handout, and says which folder it uses each time. To use another one, see Choose the folder for the materials, below.
6. Answer its other questions. If the course's settings hold no school name, it asks for one. It does not take a school's name from anywhere else.

## What comes back

The assistant tells you where the files are. For a handout named Name, the folder holds:

- `Name.pdf`, the copy for students;
- `Name - Answers.pdf`, the answer key, on the same layout as the students' copy;
- for a quiz or a test, `Name - Solutions.pdf` in place of the answers, with what earns each mark, and `Name - Full Solutions.pdf` to give to students;
- a hints sheet, when you asked for an exercise with hints;
- the file each PDF was made from.

{{picture:handouts-with-assistant-2}}
alt: A finished handout and its answer key side by side, on the same layout.

The guide asks the assistant to check every answer and to look at every page of each PDF before it hands over. Read every question and every answer yourself all the same, before the paper goes in front of students.

For a unit test with a marking guide, see [Write a unit test](page:test-authoring).

## Choose the folder for the materials

1. In the sidebar, select the course. Its settings open.
2. In the part named {{control:printingPart}}, find {{control:materialsFolder}}, at the end. It is there when Claude Code, Codex or GitHub Copilot is installed on this {{machine}}, or when an assistant has already made that folder. It shows where the folder is, even before the first handout is made.
{{mac}}
3. Press {{control:deployingPartChooseFolderButton}}. Pick a folder, or press New Folder and type any name you like. Then press Choose.
{{/mac}}
{{windows}}
3. Press {{control:deployingPartChooseFolderButton}}. Pick a folder, or choose New folder and type any name you like. Then press Select Folder.
{{/windows}}

New materials go to the folder you chose. The ones you already have stay where they are. Move them to the new folder yourself if you want them in the course's archives and backups. To take the change back, choose {{menu:editUndo}}. You can also tell the assistant to use another folder, and it then shows here.

{{mac}}
Some folders are grey and cannot be picked: those inside your courses, those your courses are in, and those outside your home folder.
{{/mac}}

{{windows}}
A folder inside your courses cannot be picked, and neither can one that your courses are in. Plantoir says one of these, and you pick another:

{{say:shared-rules#courseSettingsWording.materialsFolderInsideACourse}}

{{say:shared-rules#courseSettingsWording.materialsFolderHoldsTheCourses}}
{{/windows}}

A course kept for reference has {{control:materialsFolder}} too. Select the course in the sidebar: it is on the page that opens, under the course's folder.

Renaming the course leaves the folder and its name as they are. A folder inside your working folder moves with it when you move the working folder.

## Materials in archives and backups

When you remove a course, its materials folder stays where it is, and a copy goes into the course's archive. {{menu:courseBackUpNow}} puts a copy into the backup too. Both hold the copy wherever the folder is, inside your working folder or outside it. The backups Plantoir makes by itself hold no materials.

When you restore the course and the materials folder is still there, it is kept as it is. When the folder is gone, the copy is put back. The same happens when you take back the removal with {{menu:editUndo}}. Restoring one section leaves the materials alone.

If the copy cannot go back where it was, on another computer for example, it goes into a new folder in your working folder. Plantoir tells you the folder's name, and the course's {{control:materialsFolder}} row shows it.

An archive stays in {{control:sidebarArchived}} when it holds materials that are not in the folder that was kept. Plantoir says so, and so does the archive's page. To get them, rename the folder, then restore the archive again. The course's pages then come back from the archive too, and the course as it is now moves to {{control:sidebarArchived}}.

The copy holds the answer keys as well. Keep that in mind before you give an archive or a backup to anyone.

A course you import for reference from an archive comes without its materials. They stay in the archive.

## Why the files are kept outside the course

A file in a course folder that is not a page can reach the class website. It goes there once a page students can see links to it or shows it. An answer key kept in the course would be one link away from students.

So the guide has the assistant keep every source, answer key and PDF in the course's materials folder, outside the course. Look in that folder and in the course yourself to see that the files are where you expect.

## Put a handout on the class website

Only the PDF that a page hands out goes into the course. Ask the assistant to do it, and it copies that PDF into the course's Media folder and links it from the page.

- A quiz or a test goes on the website only if you want it there. Its solutions never do.
- A file that holds answers goes on the website only when you say so.
- After any change to the handout, the PDF in the course has to be copied again. The guide asks the assistant to do that, and to compare the two copies.

Then publish the page, if it is hidden, and deploy the section. See [Publishing and deploying](page:publish-and-deploy).

## The Print button can hand out the PDF

A page and a handout may carry largely the same content. The assistant may then offer, once, to make the page's Print button give students the PDF. It is a suggestion. The assistant is told never to do it unasked.

If the PDF holds answers, the assistant is told to say plainly that students who press Print get them. It then waits for your yes. An answer key by itself is never what the button offers. See [A handout that prints](page:printing).

## What this computer needs

Making the PDF takes two programs that are not part of Plantoir. One is named Tectonic, and makes the PDF. The other is named Poppler, and turns each page into a picture the assistant can look at.

The assistant checks for both before it writes anything. If one is missing, it is told to say which one and what it is for, and to offer a way to get it. It gets the program only on your yes. The first PDF needs a connection to the internet.

The assistant also asks, in its own window, before it runs a command on this {{machine}}, unless you have told it not to ask.

## If it does not work

- **The assistant's item is greyed under Revise With.** That assistant is not set up on this {{machine}}. See [Set up an assistant's command-line tool](page:set-up-assistant).
- **The assistant makes a web page or a document of another kind.** Say that you want a PDF for printing, in the house style of its handouts guide.
- **The assistant asks where the materials go.** The folder it used has been renamed or moved, or is not on this {{machine}}. A question mark shows on it in the course's settings as well, and the line under it says what to do.
- **{{menu:removeCourse}}, {{menu:courseRemoveGroup}}, {{menu:courseBackUpNow}} or Restore is greyed.** The drive that holds the course's materials may not be connected. Connect it, or select the course and choose another folder beside {{control:materialsFolder}}.
- **They are greyed, and {{control:materialsFolder}} shows a folder that has your courses in it.** Choose another folder beside {{control:materialsFolder}}, and move the materials into it.
{{mac}}
- **An alert says a file could not be read.** Check in the Finder that the file opens, then press Try Again.
{{/mac}}
{{windows}}
- **An alert says a file could not be read.** Check in File Explorer that the file opens, then press Try Again.
{{/windows}}
- **An alert says the materials could not be put back.** Make room on the disk and press Try Again. If you make another change first, the copy goes to {{control:sidebarArchived}}. Restore it from there. The course's pages then come back from the archive too, and the course as it is now moves to {{control:sidebarArchived}}.
- **A program is missing and you would sooner not add it.** Say so. The assistant is told not to switch to another kind of file without asking you.
- **You cannot find the handout.** Look beside {{control:materialsFolder}} in the course's settings. It shows the folder, and a double-click on the folder's name opens it.
