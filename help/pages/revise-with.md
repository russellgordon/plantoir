---
id: revise-with
checked: 2.0.0
covers:
- contracts/app-rules.json
- contracts/shared-rules.json
- contracts/assist-wording.json
- mac-app/QuartzTeachers/App/SubjectMenus.swift
- mac-app/QuartzTeachers/Models/SubjectMenuRules.swift
- mac-app/QuartzTeachers/Models/OutsideAssistantPresence.swift
- mac-app/QuartzTeachers/Models/Assist/ClaudeCodeLauncher.swift
- mac-app/QuartzTeachers/Models/Assist/CodexLauncher.swift
- mac-app/QuartzTeachers/Models/Assist/CopilotLauncher.swift
- mac-app/QuartzTeachers/Views/SidebarView.swift
- mac-app/QuartzTeachers/Models/AgentGuidance.swift
- mac-app/Tests/Goldens/menu-bar.txt
keywords:
- Revise With
- revise
- assistant
- Claude
- Claude Code
- Codex
- GitHub Copilot
- Copilot
- terminal
- session
- finish the session
- busy
- greyed
- already being revised
- trust folder
- sign in
- Add a section to
description: Open Claude, Codex or GitHub Copilot on a course from the Revise With menu, and what the course cannot do while that session is open.
---
Revise With opens an outside assistant on a course: Claude, Codex or GitHub Copilot. The assistant starts in a terminal window, already told which course you are working on. You type to it there. Plantoir needs no assistant, and everything in the rest of Help is done without one.

You sign in to the assistant yourself, with your own account, and you can install it yourself. [About the assistants (optional)](page:assistants) says what an outside assistant is.

Plantoir can also set the assistant up for you: choose {{menu:reviseWithSetUpAnAssistant}}, and see [Set up an assistant's command-line tool](page:set-up-assistant).

## Open the assistant on a course

1. In the sidebar, select the course.
2. Choose {{menu:courseReviseWithClaude}} from the menu bar. For another assistant, choose {{menu:courseReviseWithCodex}} or {{menu:courseReviseWithCopilot}} instead. Each item can be chosen only when that program is installed on this {{machine}}. Otherwise it is greyed in the menu bar, and left out of the menu that opens when you right-click a row.

{{picture:revise-with-1}}
alt: The Course menu with Revise With open and the item for Claude marked.

3. Wait for the window. A terminal window opens in your working folder. The assistant is started and connected to Plantoir, and an opening message has been sent. You type no command.

{{mac}}
The window is a Terminal window, or an iTerm window when iTerm is already running.
{{/mac}}

{{mac}}
4. Answer the assistant's own questions, if it has any. The first time it starts in a folder, Claude Code or GitHub Copilot asks whether to trust the folder. If you are signed out, the assistant asks you to sign in. Plantoir answers neither for you.
{{/mac}}

{{windows}}
4. Answer the assistant's own questions, if it has any. The first time it starts in a folder, Claude Code or GitHub Copilot asks whether to trust the folder. The first time you use Codex on this {{machine}}, it asks you to set up protection for your files. Answer it, then end the session and open Codex again. It cannot change your pages until you do. If you are signed out, the assistant asks you to sign in. Plantoir answers none of these for you.
{{/windows}}

5. Read the assistant's first reply, then type what you want changed, in your own words.
6. Read the plan it shows you, and agree or say what to change.
7. End the session when you are done. Type `/exit`, or close the window.

With a section selected, use the Section menu instead. Its items are {{menu:sectionReviseWithClaude}}, {{menu:sectionReviseWithCodex}} and {{menu:sectionReviseWithCopilot}}. They open the same session, on that section's course. The same items are under Revise With in the menu that opens when you right-click a course's row or a section's row.

## What the assistant has been told

The opening message is the same for all three assistants. You see it in the window as your own words. It tells the assistant:

- that you are a teacher working on this course in Plantoir;
- to change the words on a page by editing the page's file, and to back up the course before its first edit;
- to use Plantoir's own actions for the backup and for everything else to do with the course;
- to start by listing the course's sections;
- to read your How I Teach page and keep to it;
- to read Plantoir's guide to writing pages before it writes on one;
- to show you its plan in plain words, and wait for you to agree, before it changes anything;
- to say in its first reply that it can make printed handouts, worksheets and quizzes, each with its answer key;
- when you keep earlier copies of the course for reference, that they can be read and built on, but are never changed or deployed;
- to say in its first reply that it can help plan a unit, or to remind you which units already have a plan.

## What the assistant asks you

Plantoir gives the assistant no permissions. The assistant asks you in its window before each change it makes through Plantoir, and before it deploys a section. You can tell it not to ask again. If you have told your assistant it need not ask, it will not.

## Tell it how you teach

Each course can have a page named How I Teach, your own account of how you teach it. The assistant is asked to read it first. See [The How I Teach page](page:how-i-teach).

{{picture:revise-with-2}}
alt: A course's How I Teach page open in Obsidian, at the top of the course.

## While the session is open

Plantoir holds the course while a session opened from Plantoir is open on it. Meanwhile:

- **In the menu bar, every item under Revise With that opens an assistant is greyed for that course.** The items can be used again once you finish the session.
- **In the menu bar, {{menu:courseRename}} and {{menu:addSection}} are greyed** until you finish the session.
- **The menu on a row leaves these items out.** A row's own menu holds only what can be used now, and gives no reason. See [The menus on a sidebar row](page:right-click-menus).
- **While the assistant deploys a section, {{menu:rebuildPreview}} is greyed for that section until the deploy has finished.**
- **{{menu:courseRestoreFromBackup}} is not greyed, but waits.** When you choose it, Plantoir says that a session of the named assistant is working on the course. It asks you to finish that session first.
- **A backup the session made is kept.** It cannot be deleted until the session ends.

Everything else goes ahead as usual: a preview, a deploy, a scheduled deploy, removing a section or the course, and quitting Plantoir.

The course is free again once you end the session. Plantoir notices when you bring it to the front.

## Take a change back

{{menu:editUndo}} does not take back what an outside assistant changed. Ask the assistant to undo its last change. For anything older, restore the backup Plantoir saved before the session's first change. See [Back up a course and restore it](page:backups).

## Look at the changes before you deploy

Choose {{menu:rebuildPreview}} to see the section's website with the assistant's changes. A preview that was already open does not pick up the changes by itself. Deploy the section only when you are satisfied. See [Preview a section](page:preview) and [Deploy a section](page:deploy).

## The question about a file in your working folder

Plantoir keeps guidance for assistants in your working folder: two files at its top, named `AGENTS.md` and `CLAUDE.md`, and its guides for writing pages. It writes them when it gets the working folder ready, not when you choose Revise With.

If you already have a file of your own by one of those names, Plantoir asks before it touches it. A {{sheet}} asks whether to add a section to the file, and says that your own text stays as it is.

- {{control:agentGuidanceSheetShowWhatWouldBeAdded}} folds down the section Plantoir would add at the end of the file.
- {{control:agentGuidanceSheetAddButton}} puts the section in the file.
- {{control:agentGuidanceSheetNotNowButton}} leaves the file alone.

## If it does not work

- **The assistant you want is greyed, or missing from the right-click menu.** That program was not found on this {{machine}}. Install it yourself, or see [Set up an assistant's command-line tool](page:set-up-assistant). Plantoir looks again each time you come back to it from another app. A program installed a moment ago can be chosen without quitting Plantoir.
- **The items are greyed.** A session is already open on the course, or the course is kept for reference, which no assistant is opened on. They are also greyed while the assistant that runs on this {{machine}} has its window open on the course. Close that window first. In the Course menu the items are also greyed while a section's row is selected: use the Section menu.
- **The item for the Local AI Assistant is greyed in the Course menu.** It always is. See [The local assistant](page:local-assistant).
- **Plantoir says the course is already being revised.** A session is open on it. Finish that session, then start again.
{{windows}}
- **Codex says it cannot read or change your pages.** This happens in the session where Codex asked you to set up protection for your files. End that session and choose {{menu:courseReviseWithCodex}} again. Then ask for the change again.
{{/windows}}
- **An alert titled {{control:outsideAssistantClaudeDidNotOpenTitle}} appears.** Plantoir could not start the session. If the assistant was updated or moved recently, quitting Plantoir and opening it again may be enough. The alerts for the other two are titled {{control:outsideAssistantCodexDidNotOpenTitle}} and {{control:outsideAssistantGitHubCopilotDidNotOpenTitle}}.
