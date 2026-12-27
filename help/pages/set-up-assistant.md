---
id: set-up-assistant
checked: 2.0.0
factsChecked: 2026-12-24
covers:
- contracts/app-rules.json
- mac-app/QuartzTeachers/Views/Settings/OtherAssistantsSettingsView.swift
- mac-app/QuartzTeachers/Models/SetUp/AssistantSetUpCentre.swift
- mac-app/QuartzTeachers/Models/SetUp/AssistantSetUp.swift
- mac-app/Tests/Goldens/menu-bar.txt
- windows-app/Plantoir/Views/OtherAssistantsSettingsPane.cs
- windows-app/Plantoir.Core/Models/SetUp/AssistantSetUp.cs
keywords:
- set up
- setup
- set up an assistant
- install
- installing
- download
- Other Assistants
- assistant
- assistants
- Claude
- Claude Code
- Codex
- GitHub Copilot
- Copilot
- command line
- command-line tool
- sign in
- signed in
- account
- plan
- plans
- remove
- uninstall
- school network
- blocked
description: Have Plantoir download and set up Claude Code, Codex or GitHub Copilot's command-line tool, sign in to it, and remove it again.
---
Plantoir can set up an outside assistant for you: Claude Code, Codex or GitHub Copilot's command-line tool. It downloads the tool from its maker, checks it, and helps you sign in. Nothing is set up unless you ask.

Plantoir works fully without an assistant. Set one up only if you have an account with its maker and want to use it on your courses. [About the assistants (optional)](page:assistants) says what an outside assistant is.

## Before you start

You need an account with the assistant's maker, and the account must include the tool. Each maker decides that, not Plantoir. Their own pages say this:

- **Claude Code.** Anthropic's page says that Claude Code requires a {{fact:claudeCodeAccounts}} account. It says that the {{fact:claudeCodePlanWithout}} does not include it. See [Anthropic's set-up page](https://code.claude.com/docs/en/setup).
- **Codex.** OpenAI's page lists Codex in these ChatGPT plans: {{fact:codexPlans}}. See [OpenAI's pricing page](https://learn.chatgpt.com/docs/pricing).
- **GitHub Copilot.** GitHub's page says that {{fact:copilotCliPlans}} include the command-line tool. See [GitHub's page of plans](https://docs.github.com/en/copilot/get-started/plans). For teachers, see [Apply for GitHub's education benefits](page:github-education).

You also need a connection to the internet.

## Open the Other Assistants settings

1. Choose {{menu:settings}}.
2. Open the {{control:plantoirSettingsOtherAssistantsPane}} pane.

{{menu:reviseWithSetUpAnAssistant}} opens the same pane. So does {{menu:sectionReviseWithSetUpAnAssistant}}. The same item ends the Revise With menu that opens when you right-click a course's row or a section's row. Choosing it sets nothing up.

The pane begins with this:

{{say:app-rules#outsideAgents.setUp.wording.paneIntro}}

Under it are three groups, one for each assistant: GitHub Copilot, Claude Code and Codex. Each group has a line that says how things stand, and the buttons for what you can do next. An assistant you have never set up reads:

{{say:app-rules#outsideAgents.setUp.wording.notSetUp}}

{{picture:set-up-assistant-1}}
alt: The Other Assistants pane of Settings, with a Set Up button under each assistant that is not set up.

## Set up an assistant

1. In the assistant's group, press {{control:otherAssistantsSetUp}}. A question opens. Nothing has been downloaded yet.
2. Read the question. It names the tool and its maker, and says four things:
   - Plantoir downloads the tool from its maker.
   - The tool goes in your home folder, where it keeps itself up to date.
   - You need an account with the maker that includes the tool.
   - What the tool reads from your courses goes to the maker, under that account.

{{picture:set-up-assistant-2}}
alt: The question asked before an assistant is downloaded, with its Cancel and Download and Set Up buttons.

3. Follow the link in the question if you are not sure about your account. It opens the maker's own page about which accounts include the tool.

{{mac}}
4. Press {{control:otherAssistantsDownloadAndSetUp}}, or {{control:otherAssistantsCancel}} to set nothing up. The Return key presses {{control:otherAssistantsDownloadAndSetUp}}.
{{/mac}}

{{windows}}
4. Press {{control:otherAssistantsDownloadAndSetUp}}, or {{control:otherAssistantsCancel}} to set nothing up. The Enter key presses {{control:otherAssistantsDownloadAndSetUp}}.
{{/windows}}

5. Wait while the line says that the tool is downloading, then that Plantoir is checking who made it. You can carry on working in Plantoir meanwhile. {{control:otherAssistantsStop}} ends the set-up, and Plantoir takes away what it had added.

When the check has passed, the line says that the tool is set up. Plantoir calls a tool set up only once it has checked that the maker made it.

> [!note]
> For GitHub Copilot, the question also says this, with a link to Help's page about applying:
>
> {{say:app-rules#outsideAgents.setUp.wording.confirmEducation}}

Plantoir sets up one assistant at a time. While one is being set up, the other groups say so, and their buttons wait until it has finished.

## Sign in

Plantoir never signs in for you, and never sees your password. The sign-in is the maker's own.

1. Press {{control:otherAssistantsSignIn}} in the assistant's group. A terminal window opens, where the tool signs you in. Your web browser opens as well.
2. Sign in to your account in the browser. If the terminal window asks for anything, answer it there.
3. Wait for the terminal window to say:
   {{say:app-rules#outsideAgents.setUp.wording.signInWindowDone}}
4. Go back to Plantoir and press {{control:otherAssistantsCheckAgain}}.

The line then says that the tool is set up, and names the item under Revise With that opens it on a course.

{{picture:set-up-assistant-3}}
alt: The Other Assistants pane with one assistant set up, its line naming the Revise With item and a Remove button under it.

- For Claude Code and Codex, Plantoir asks the tool whether you are signed in, and keeps only the yes or no.
- For GitHub Copilot there is no such question to ask. Plantoir knows only that the sign-in finished.
- Plantoir does not check what your account includes. If the maker turns you away when you open the assistant, your account may not include the tool.
- If you were already signed in from an earlier time, the line says so after the set-up, and you can skip these steps.

If Plantoir cannot confirm the sign-in, the line says so. Press {{control:otherAssistantsSignInAgain}}, or {{control:otherAssistantsCheckAgain}} once you have finished in the browser.

## Use the assistant

Select a course and choose the assistant's item under Revise With. An assistant that was greyed there can now be chosen. See [Revise a course with Claude Code, Codex or GitHub Copilot](page:revise-with).

{{mac}}
Plantoir opens the tool for you, so you never type its name. If you type the name of Claude Code or GitHub Copilot in Terminal yourself, Terminal may not find it. The maker's set-up page says what to do then.
{{/mac}}

{{windows}}
Plantoir opens the tool for you, so you never type its name. If you type the name of Claude Code or GitHub Copilot in a terminal window yourself, Windows may not find it. The maker's set-up page says what to do then.
{{/windows}}

## Remove an assistant

1. In the assistant's group, press {{control:otherAssistantsRemove}}. Plantoir asks first.
2. Read the question. Plantoir takes away the copy of the tool it set up, and only that. Your sign-in and your settings for the tool are kept.

{{mac}}
3. Press {{control:otherAssistantsRemoveConfirm}}, or {{control:otherAssistantsCancel}} to keep the tool. The Return key presses neither.
{{/mac}}

{{windows}}
3. Press {{control:otherAssistantsRemoveConfirm}}, or {{control:otherAssistantsCancel}} to keep the tool. The question opens with {{control:otherAssistantsCancel}} ready, so the Enter key keeps the tool.
{{/windows}}

To use the assistant again, set it up here again. Because your sign-in was kept, you pick up where you left off.

{{mac}}
{{control:otherAssistantsRemove}} is offered only for a tool that Plantoir set up. It is not offered while any assistant is being set up.
{{/mac}}

{{windows}}
{{control:otherAssistantsRemove}} is offered only for a tool that Plantoir set up. It is greyed while any assistant is being set up.
{{/windows}}

## A tool you installed yourself

You can install any of the three yourself, as its maker describes. Plantoir finds it, and its group then reads:

{{say:app-rules#outsideAgents.setUp.wording.setUpElsewhere}}

The group has no buttons. Plantoir does not set the tool up a second time, and never removes a copy it did not set up. Sign in to it yourself, as its maker describes.

## If it does not work

A set-up that fails leaves nothing behind: Plantoir takes away what it had added. The line says what happened. Press {{control:otherAssistantsTryAgain}} to start again, or {{control:otherAssistantsShowMeHow}} to open this page.

- **Plantoir could not reach the maker.** Check that other websites open. If they do, your school's network may be blocking the maker. Ask the people who look after the network, or try on another network.
- **Plantoir could not finish the set-up.** If your school looks after this computer, it may not allow new programs. The people who look after it can tell you.
- **What was downloaded was not made by the maker.** Plantoir took it away again and set nothing up. Try again later.
- **The set-up took far too long.** Plantoir stopped it. Wait a while before you try again, or use another network.
- **The line says the set-up did not finish last time.** Plantoir was quit, or the computer stopped, part way through. Press {{control:otherAssistantsTryAgain}} to finish it.
- **You want to quit while a set-up is running.** Plantoir asks first. If you quit anyway, the set-up stops, and Plantoir tidies up the next time it opens.
- **Plantoir could not take away everything when you removed a tool.** The line says so. Press {{control:otherAssistantsRemove}} again.
- **The assistant is still greyed under Revise With.** Look at its line in the {{control:plantoirSettingsOtherAssistantsPane}} pane. Only a tool that is set up can be chosen.
- **The assistant opens, but its maker turns you away.** Your account may not include the tool. The maker's page, linked above, says which accounts do.

{{windows}}
- **The download is not the same as the one GitHub published.** This line is for GitHub Copilot. The download was probably damaged on the way. Plantoir took it away again and set nothing up. Press {{control:otherAssistantsTryAgain}}. If it happens again, use another network.
{{/windows}}
