---
id: fix-with
checked: 2.0.0
covers:
- contracts/app-rules.json
- contracts/shared-rules.json
- mac-app/QuartzTeachers/Models/Assist/FixWithAssistant.swift
- mac-app/QuartzTeachers/Views/Section/ProblemsTableView.swift
- mac-app/QuartzTeachers/Models/OutsideAssistantPresence.swift
keywords:
- Fix with
- fix
- fix problems
- problem
- problems
- Problems tab
- assistant
- Claude
- Claude Code
- Codex
- GitHub Copilot
- Copilot
- tick
- Include
description: Hand the problems you ticked on a section's Problems tab to Claude, Codex or GitHub Copilot, and check that they are gone.
---
The Fix with buttons hand problems from a section's {{control:problemsTab}} tab to an outside assistant: Claude, Codex or GitHub Copilot. The assistant opens already told which problems to fix and on which pages.

[The Problems tab](page:problems) explains the tab itself. Two kinds of problem have a repair button of Plantoir's own, and every problem can be fixed by hand. No assistant is needed.

## Hand problems to an assistant

1. In the sidebar, select the section, then click {{control:problemsTab}} at the top of its window.
2. In the {{control:problemsTabColumnInclude}} column, see that the problems you want fixed are ticked. Only ticked rows are handed over.
3. Press one of the buttons at the bottom of the tab: {{control:fixWithClaudeButton}}, {{control:fixWithCodexButton}} or {{control:fixWithGitHubCopilotButton}}. A button whose program is not installed on this {{machine}} is greyed.

{{picture:fix-with-1}}
alt: The Problems tab with rows ticked, one problem explained below the table, and the Fix with buttons at the bottom.

4. Wait for the window. A terminal window opens in your working folder with the assistant started, as it does for Revise With. The opening message lists the problems.
5. Read what the assistant says it will change, and agree or say what to change. It has been told to show you this in plain words and wait.
6. Answer when the assistant asks before each change. Plantoir gives it no permissions, so it asks in its own window.
7. Let it check its work. The assistant has been told how to clear the tab when it is done. For most problems that is a preview of the section. For some it is a deploy.
8. Look at the {{control:problemsTab}} tab. A problem leaves the list when Plantoir no longer finds it.

## What the assistant has been told

The opening message reads as your own words. It names:

- the course and the section;
- whether a preview, a deploy or a check of the website found the problems;
- each ticked problem, numbered, in the tab's own words: where it is, what is wrong and what to do;
- which of Plantoir's guides to use for each kind of problem.

At most ten problems are named. When more are ticked, the message says how many more are on the tab. A problem that is already fixed on the page is left out.

For most problems the assistant is told to preview the section again. Two sorts can be cleared only by a deploy:

- **{{control:problemsTabKindFileTooLarge}}.** The assistant is told to deploy the section to Cloudflare Pages again.
- **A problem that the check of the website found.** The assistant is told to deploy the section again. Plantoir checks the website after that deploy, and the row goes if the problem has gone. See [The Problems tab](page:problems).

The assistant asks you in its window before it deploys.

## While the session is open

Plantoir holds the course, as it does for any session opened from Plantoir. [Revise a course with Claude Code, Codex or GitHub Copilot](page:revise-with) says what waits meanwhile and how to end the session.

## If it does not work

- **There are no Fix with buttons.** The course is kept for reference.
- **A button is greyed and the others are not.** That assistant was not found on this {{machine}}. Hold the pointer over the button to read why. To have Plantoir set it up, choose {{menu:reviseWithSetUpAnAssistant}}.
- **The buttons cannot be pressed.** They need at least one ticked row for a problem the section still has. A row that says the problem is fixed on the page does not count.
- **Plantoir says the course is already being revised.** A session is already open on the course. Finish that session, then press the button again.
{{windows}}
- **Codex says it cannot read or change your pages.** This happens in the session where Codex asked you to set up protection for your files. End that session, then press the button again. See [Revise a course with Claude Code, Codex or GitHub Copilot](page:revise-with).
{{/windows}}
- **An alert says the assistant did not open.** Plantoir could not start the session. If the assistant was updated or moved recently, quitting Plantoir and opening it again may be enough.
- **A row is still there afterwards.** Preview the section again. Most rows are checked only then. A row about the website needs a deploy, or {{menu:checkWebsite}} if you have deployed since.
