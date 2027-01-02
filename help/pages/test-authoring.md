---
id: test-authoring
checked: 2.0.0
covers:
- support/agent_guidance/skills/plantoir-test-authoring/SKILL.md
- support/agent_guidance/skills/plantoir-handouts/SKILL.md
- contracts/app-rules.json
- mac-app/Tests/Goldens/menu-bar.txt
keywords:
- unit test
- test
- tests
- exam
- quiz
- quizzes
- practice test
- solutions
- marking guide
- versions
- test files
- where is my test
- handouts folder
- materials folder
- Claude
- Codex
- GitHub Copilot
description: Ask Claude, Codex or GitHub Copilot to draft a unit test, its solutions and a marking guide, as paper kept outside the course.
---
An assistant can draft a unit test for you: the test paper, its solutions and a marking guide. It builds them from only what your class was taught, following guidance that Plantoir gives it. The test is paper. Its files are kept in a folder outside the course, so that none of them reaches a class website.

Plantoir needs no assistant, and nothing on this page is needed to use it. This page is about Claude Code, Codex and GitHub Copilot. You can install one yourself, or ask Plantoir to set it up: see [Set up an assistant's command-line tool](page:set-up-assistant). See also [Revise a course with Claude Code, Codex or GitHub Copilot](page:revise-with). For other paper, see [Make a handout with an assistant](page:handouts-with-assistant).

## Ask for the test

1. In the sidebar, select the course. Choose {{menu:courseReviseWithClaude}}, {{menu:courseReviseWithCodex}} or {{menu:courseReviseWithCopilot}}. A terminal window opens with the assistant started and connected to Plantoir. You type no command.
2. Ask for a unit test, in your own words. You can also ask for more than one version of it, a practice test, or a quiz for marks with a marking guide.
3. Check what the assistant shows you first. It asks for the day-by-day list of what was taught, or reads it from the section's class pages, and shows the list back to you. The test is built from that list.
4. Read where it keeps the files. They go in the course's materials folder, such as ICS3U Materials. It is in your working folder, beside the folder named `courses`. The assistant makes the folder when it is first needed, and says which folder it uses each time. To use another one, see [Make a handout with an assistant](page:handouts-with-assistant).
5. Read what it reports at the end. The assistant tells you where the test's folder is, what was checked and by whom, and anything still open.

## What is in the test's folder

Each test has a folder of its own, named for the test, inside the materials folder.

{{picture:test-authoring-1}}
alt: A unit test's folder in Finder, with the test paper, its solutions and the marking guide marked.

- `Version A.pdf` is the test. `Version A - Solutions.pdf` is its marking key: the solutions, with what earns each mark. A second version is `Version B`, and so on.
- `Version A - Full Solutions.pdf` is the copy for students: the test itself, filled in as a student who earns full marks would fill it in.
- `Marking Guide.pdf` is the one marking guide.
- `Marking Kit` is a folder that holds the test's marks in a fixed form, with no place for a student's name. It holds three files. `README.md` is a short note on the folder. `answers.json` lists every mark on the test, for every version. `marks-template.json` is an empty record of marks for one paper.
- `Coverage.md` is a table of what the test covers.
- `Practice Test.pdf`, `Practice Test - Solutions.pdf` and `Practice Test - Full Solutions.pdf` are there when you asked for a practice test.
- A folder named `Checks` is there when the answers can be computed.

Each PDF has beside it the file it was made from.

## Read every question and answer

The assistant says, every time, that everything it has made is a suggestion for you to review. The guidance asks that every answer be solved again by someone other than its writer. Read every question and every answer yourself all the same, before the test goes in front of students.

## Where copies may go

The assistant is asked to keep the test, its solutions and the kit out of the course. That means not in its folders, not in Media and not on a page. A file in a course folder that is not a page can reach the class website. It goes there once a page students can see links to it or shows it. An answer key kept in the course would be one link away from students.

Two kinds of copy are allowed.

- **Into a unit plan.** If the unit has a unit plan, each version's PDF may be copied into the plan's own folder. Each solutions PDF may be copied into the plan's Answer Keys folder. A plan is never part of a class website. The marking guide and the kit are not copied. See [Share a unit plan with a colleague](page:share-plan).
- **A practice test, onto the class website.** Its PDF, and only its PDF, may be copied into the course's Media folder and linked from a page. Its full solutions may go too, if you decide so. The solutions of the test itself never do, even after every student has written it.

The assistant does this work, not Plantoir. Look in the materials folder and in the course yourself to see that the files are where you expect.

## If it does not work

- **The assistant's item is greyed under Revise With.** That assistant is not set up on this {{machine}}. See [Set up an assistant's command-line tool](page:set-up-assistant).
- **The assistant asks where the materials go.** The folder it used has been renamed or moved, or is not on this {{machine}}.
- **You cannot find the test.** Ask the assistant where the test's folder is. It is in the course's materials folder, not in the course.
