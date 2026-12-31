---
id: share-plan
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Views/Planning/PlanShareBar.swift
- mac-app/QuartzTeachers/Views/Planning/PlanShareSheet.swift
- mac-app/QuartzTeachers/Views/Planning/PlanShareSteps.swift
- mac-app/QuartzTeachers/Views/Planning/PlanShareFilesStep.swift
- mac-app/QuartzTeachers/App/PlanShareCommands.swift
- mac-app/QuartzTeachers/Views/Console/TaskCancelButton.swift
- mac-app/QuartzTeachers/Models/StopQuestion.swift
- mac-app/QuartzTeachers/Views/Settings/StopQuestionSettingsSection.swift
- mac-app/QuartzTeachers/Models/PlanShareTables.swift
- mac-app/QuartzTeachers/Models/PlanSharing.swift
- mac-app/QuartzTeachers/Models/PlanningTab.swift
- contracts/shared-rules.json
- contracts/app-rules.json
keywords:
- share
- share plans
- unit plan
- unit plans
- colleague
- colleagues
- password
- username
- answer keys
- answer key
- stop sharing
- Planning tab
- Cloudflare
description: Share a course's unit plans with colleagues as a small website of their own, with or without a password.
---
You can share a course's unit plans with a colleague. Plantoir puts them on a small website of their own and gives you its address to send. This page says how to share the plans, how to protect them with a password, and how to stop.

Unit plans are made with an outside assistant, which Plantoir does not need. See [About the assistants (optional)](page:assistants).

## Before you start

- **The Planning tab.** The share bar is at the foot of a course's {{control:courseDetailPlanningTab}} tab. The tab shows only when Claude Code, Codex or GitHub Copilot is installed on this {{machine}}, and never for a course kept for reference. See [Plan a unit](page:plan-a-unit).
- **A Cloudflare account.** The share bar says:

{{say:shared-rules#unitPlanning.share.words.sharedThroughCloudflare}}

- **Your Cloudflare Account ID.** Choose {{menu:settings}}, open the {{control:plantoirSettingsDeployingPane}} pane and fill in {{control:plantoirSettingsCloudflareAccountID}}. [Put your site online with Cloudflare Pages](page:cloudflare) says where to find it.

If your class websites go to Netlify, the plans are still shared through Cloudflare Pages. The share bar says so, and the first time you are asked for a Cloudflare token.

## Share the plans

1. In the sidebar, select the course, then open the {{control:courseDetailPlanningTab}} tab. The share bar is at its foot.

{{picture:share-plan-1}}
alt: The share bar at the foot of the Planning tab before the plans are shared, with its two switches and the Share Unit Plans button.

2. Decide who may open the plans. Turn on {{control:sharePlanProtect}} if colleagues should type a username and a password first. Without a password, answer keys are left out unless you turn on {{control:sharePlanIncludeAnswerKeys}}. With a password, answer keys start in the Shared table. Move any you want to keep back.
3. Press {{control:sharePlanShareUnitPlans}}.

{{mac}}
4. One sheet shows the share from start to finish. When it asks {{control:sharePlanListsTitle}}, read its two tables, Shared and Not shared, each with a count. Every share shows them.
{{/mac}}

{{windows}}
4. One dialog shows the share from start to finish. When it asks {{control:sharePlanListsTitle}}, read its two tables, Shared and Not shared, each with a count. Every share shows them.
{{/windows}}

5. Move any document that is in the wrong table. Select it, then press {{control:sharePlanDontShare}} or {{control:sharePlanMoveToShared}}, or drag it to the other table.

{{mac}}
6. Press {{control:sharePlanListsShareButton}}. For a share with no password the button is {{control:sharePlanListsContinueButton}}, because a question comes next.
{{/mac}}

{{windows}}
6. Press {{control:sharePlanListsShareButton}}. For a share with no password the button is {{control:sharePlanListsContinueButton}}, because a question comes next. Pressing Enter chooses {{control:cancel}}, not this button.
{{/windows}}

{{mac}}
7. For a share with no password, read the question that follows, {{control:sharePlanWarningTitle}} Press {{control:sharePlanShareWithoutPassword}} to go on, {{control:sharePlanBack}} to look at the tables again, or {{control:cancel}} to share nothing.
8. Wait while the sheet shows the progress, one step after another. When it is done, the sheet and the share bar show the address.
{{/mac}}

{{windows}}
7. For a share with no password, read the question that follows, {{control:sharePlanWarningTitle}} Press {{control:sharePlanShareWithoutPassword}} to go on, {{control:sharePlanBack}} to look at the tables again, or {{control:cancel}} to share nothing.
8. Wait while the dialog shows the progress, one step after another. When it is done, the share bar shows the address.
{{/windows}}

9. Press {{control:sharePlanCopyLink}} and send the address to your colleague. For protected plans, send the username and the password as well.

> [!note]
> If Plantoir does not know your last name yet, it asks for it first, under {{control:sharePlanLastNameTitle}}. The name goes in the address.
>
> The first time you share protected plans, Plantoir then asks for a username and a password together. It asks under {{control:sharePlanUsernameAndPasswordTitle}}. A username is 1 to 32 letters, digits, dots, dashes or underscores. A password is 8 to 64 characters. Keep a copy of the password somewhere safe, because Plantoir does not show it again. Choose ones made for your colleagues, not the password to your own accounts.

Plantoir keeps the username and password securely on this {{machine}}. There is one pair for each course, and it stays the same from one school year to the next.

## Read the two tables

The {{sheet}} says this of its tables:

{{say:shared-rules#unitPlanning.share.openShareLists.byName}}

- Each row gives a document's name, its unit, its folder, its kind and a note.
- Anything in a unit's {{control:sharePlanAnswerKeysFolder}} folder is an answer key, and its note says so. A file kept elsewhere whose name looks like an answer key is noted as one that may be.
- To find a document, type in the {{control:sharePlanSearch}} field. The {{control:sharePlanUnitPopUp}} pop-up shows one unit or {{control:sharePlanAllUnits}}, and {{control:sharePlanAnswerKeysOnly}} shows the answer keys alone.
- The plan's own pages, pictures, stylesheets and fonts always go, and are not listed.

{{mac}}
You can use the Edit menu as well. {{control:sharePlanMoveToShared}} and {{control:sharePlanDontShare}} there move the selected documents. {{control:sharePlanMenuFind}}, in its Find submenu, goes to the search field.
{{/mac}}

## What the warning says

A share with no password can be opened by anyone who has the address. The warning says so, and adds that search engines and AI crawlers are asked not to read or keep the plans, but can ignore that. It also counts the documents shared and held back, and says when an answer key is among the shared ones.

## After the plans are shared

The share bar says how the plans are shared: with a username and password, or open to anyone with the address. It also says when they were last shared. Its buttons are:

- {{control:sharePlanShareAgain}}, which shares the plans again.
- {{control:sharePlanChangePassword}}, {{control:sharePlanAddPassword}} or {{control:sharePlanRemovePassword}}, as fits how the plans are shared now.
- {{control:sharePlanCopyLink}}, which copies the address.
- {{control:sharePlanStopSharing}}.

{{control:sharePlanAddPassword}} and {{control:sharePlanRemovePassword}} share the plans again at once, after the two tables. Once the password is removed, anyone with the address can open the plans, any shared answer keys included.

{{menu:editUndo}} does not take back a share. Use {{control:sharePlanStopSharing}}.

## Change the password

1. Press {{control:sharePlanChangePassword}} and type the new username and password when asked. Plantoir saves them.
2. Answer the question that follows:
   {{say:shared-rules#unitPlanning.share.words.newPasswordSavedTitle}}
3. Press {{control:sharePlanShareAgain}} to send the plans with the new password now. You see the two tables first, as before every share. Or press {{control:sharePlanNotNow}} to leave it for later.

Until the plans are shared again, the share bar says:

{{say:shared-rules#unitPlanning.share.words.newPasswordNotInUse}}

If you press {{control:cancel}} while Plantoir is still saving the change, nothing changes. The address and the old password stay as they were.

There is one such website for each school year. The school year changes on 1 August and is written like 2026-27. An earlier year's plans keep the password they were shared with.

## Stop a share that is still running

While the plans are being shared, {{control:cancel}} in the {{sheet}} stops the share. Near the end, once the new version is in place, {{control:cancel}} is grey and the share finishes.

If you stop a share, Plantoir puts the unit plans back as they were before it began. If it cannot reach Cloudflare, it says so and tries again every few minutes while it is open.

{{mac}}
Plantoir asks first: choose {{control:stopShare}} to stop it, or {{control:cancel}} to let it finish. The Escape key and Command-Period press {{control:cancel}} in the sheet as well. In the question they choose {{control:cancel}}, and the Return key chooses {{control:stopShare}}.

To stop shares without being asked, tick {{control:stopQuestionDontAskAgain}} in the question and choose {{control:stopShare}}. Ticking it and choosing {{control:cancel}} changes nothing. From then on, {{control:cancel}}, the Escape key and Command-Period stop a share at once. To be asked again, choose {{menu:settings}}, open the {{control:plantoirSettingsDeployingPane}} pane, and turn on {{control:asksBeforeStoppingAShare}} under {{control:stopQuestionSection}}. The question about deploys has a setting of its own there.
{{/mac}}

{{windows}}
Plantoir asks first: choose {{control:stopShare}} to stop it, or {{control:cancel}} to let it finish. The Escape key presses {{control:cancel}} in the dialog as well. In the question it chooses {{control:cancel}}, and the Enter key chooses {{control:stopShare}}.

To stop shares without being asked, tick {{control:stopQuestionDontAskAgain}} in the question and choose {{control:stopShare}}. Ticking it and choosing {{control:cancel}} changes nothing. From then on, {{control:cancel}} and the Escape key stop a share at once. To be asked again, choose {{menu:settings}}, open the {{control:plantoirSettingsDeployingPane}} pane, and turn on {{control:asksBeforeStoppingAShare}} under {{control:stopQuestionSection}}. The question about deploys has a setting of its own there.
{{/windows}}

## Stop sharing

1. Press {{control:sharePlanStopSharing}}. Plantoir asks first. The question names the school year, and gives the address when it is known.

{{mac}}
2. Press {{control:sharePlanStopSharing}} in the question, or {{control:cancel}} to go on sharing. The Return key presses neither.
{{/mac}}

{{windows}}
2. Press {{control:sharePlanStopSharing}} in the question, or {{control:cancel}} to go on sharing. The question opens with {{control:cancel}} ready, so the Enter key goes on sharing.
{{/windows}}

> [!note]
> This closes the plans of that school year only. An earlier year still being shared is listed on the share bar with its own {{control:sharePlanStopSharing}}.

3. Wait while the share bar says:
   {{say:shared-rules#unitPlanning.share.words.stoppingMessage}}

The address usually stops working within a minute. A copy that someone saved or printed is still theirs. The plans themselves are still on this {{machine}}.

Plantoir says that sharing has stopped only once it has seen the address closed. Early on, {{control:cancel}} in the {{sheet}} leaves everything as it was: the address, the password and the plans. Once the website is being taken away, {{control:cancel}} is grey and the stop finishes.

## If the plans may still be open

Sometimes Plantoir cannot confirm that an address has closed, or that a new password is in use. It then says so on the share bar, and does not say that the plans are closed or protected.

- **After Stop Sharing**, the share bar may say:

{{say:shared-rules#unitPlanning.share.words.stopUnconfirmedTitle}}

{{say:shared-rules#unitPlanning.share.words.stopUnconfirmedAdvice}}

- **After a password was added or changed**, the share bar may say:

{{say:shared-rules#unitPlanning.share.words.stillOpenTitle}}

{{say:shared-rules#unitPlanning.share.words.stillOpenAdvice}}

- **Under a protected address**, the share bar may say that Cloudflare did not accept a setting. That setting keeps the plans closed under a flood of requests. Until a later share puts it right, do not treat the password as certain.

While either of the first two notices shows, the course's row in the sidebar carries a warning symbol. Hold the pointer over it to read why. The notice and the symbol go once Plantoir has seen the address closed.

## If it does not work

- **The course has no Planning tab.** None of Claude Code, Codex and GitHub Copilot is installed on this {{machine}}, or the course is kept for reference.
- **Answer keys were left out.** The plans have no password. Protect them, or turn on {{control:sharePlanIncludeAnswerKeys}}, then share again.
- **The plans were not shared because the course is busy.** Plantoir says:

{{say:shared-rules#unitPlanning.share.words.courseBusy}}

- **A share did not finish.** Plantoir puts the unit plans back as they were, and says:

{{say:shared-rules#unitPlanning.share.words.putBackAfterStopping}}

- **The unit plans could not be put back.** The new version may still be open. Plantoir says:

{{say:shared-rules#unitPlanning.share.words.notPutBackAdvice}}

- **Stop Sharing did not work.** The address still works. Press {{control:sharePlanStopSharing}} again in a few minutes.
