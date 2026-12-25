---
id: handouts-with-assistant
checked: 2.0.0
covers:
- support/agent_guidance/skills/plantoir-handouts/SKILL.md
- contracts/app-rules.json
keywords:
- handout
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
5. Say where to keep the files. The first time, the assistant asks where this course's handouts should go. It should be a folder of your own outside the course, such as a folder for the course inside your Documents folder. The assistant keeps your answer with the course, and says the folder back each time it uses it.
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

## Why the files are kept outside the course

A file in a course folder that is not a page can reach the class website. It goes there once a page students can see links to it or shows it. An answer key kept in the course would be one link away from students.

So the guide has the assistant keep every source, answer key and PDF in the folder you named, outside the course. Look in that folder and in the course yourself to see that the files are where you expect.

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
- **The assistant asks again where the handouts go.** It asks again on another computer, or when the folder has been renamed.
- **A program is missing and you would sooner not add it.** Say so. The assistant is told not to switch to another kind of file without asking you.
- **You cannot find the handout.** Ask the assistant where the folder is. It is the folder you named, not the course.
