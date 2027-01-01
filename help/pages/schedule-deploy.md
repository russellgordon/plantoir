---
id: schedule-deploy
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Views/Section/ScheduleDeploySheet.swift
- mac-app/QuartzTeachers/Models/ScheduledDeploy.swift
- mac-app/QuartzTeachers/Models/ScheduledDeployLateness.swift
- mac-app/QuartzTeachers/Views/CourseSettings/ScheduledDeployLatenessPicker.swift
- mac-app/QuartzTeachers/Views/SidebarView.swift
- mac-app/QuartzTeachers/App/SubjectMenus.swift
- contracts/shared-rules.json
- contracts/app-rules.json
- mac-app/Tests/Goldens/menu-bar.txt
keywords:
- schedule
- scheduled
- scheduled deploy
- schedule a deploy
- deploy later
- deploy tomorrow morning
- overnight
- timer
- automatic deploy
- deploy on its own
- cancel scheduled deploy
- remove scheduled deploy
- change deploy time
- move a scheduled deploy
- notification
- clock
- asleep
- scheduled deploy failed
- scheduled deploy did not run
- yellow triangle
- orange triangle
- red circle
- switched off
- shut down
description: Schedule Deploy sets a section to deploy on its own at a date and time, as long as this {{machine}} is on and awake then.
descriptionOnWindows: Schedule Deploy sets a section to deploy on its own at a date and time, as long as this {{machine}} is on and awake then, and you are signed in.
---
{{mac}}
A scheduled deploy sends a section's website at a date and time you choose, without you pressing Deploy. This {{machine}} must be switched on and awake at that time.
{{/mac}}

{{windows}}
A scheduled deploy sends a section's website at a date and time you choose, without you pressing Deploy. This {{machine}} must be switched on and awake at that time, and you must be signed in.
{{/windows}}

## Before you schedule

A section that deploys to Netlify, Cloudflare Pages, or GitHub Pages must have been deployed there once by hand. The first deploy asks questions, and nobody is there to answer them at the scheduled time. See [Deploy a section](page:deploy). A section that deploys to a folder does not need this.

## Schedule the deploy

1. In the sidebar, select the section.
2. Choose {{menu:scheduleDeploy}} from the menu bar, or right-click the section in the sidebar and choose the same command. A {{sheet}} titled {{control:scheduleADeploy}} opens. The command is greyed in the menu bar when the section already has a deploy scheduled: see the part on changing the time, below.

{{mac}}
3. Set {{control:deployAt}} to the date and time. It starts at 6:30 tomorrow, and it cannot be set in the past.
4. Read the plan under the time. It names the section, where it deploys to, and when. It says that anything you write before then goes out with the deploy. It also says what this {{machine}} needs at that moment.

On a Mac, the plan says three things:

- The Mac must be switched on and awake, with its lid open if closing the lid puts it to sleep.
- A Mac running on its battery goes to sleep sooner.
- Plantoir does not wake the Mac. If it is asleep or switched off at the time, the deploy runs the next time the Mac is awake and you are logged in. That could be after the class it was for.
{{/mac}}

{{windows}}
3. Set {{control:deployAt}} to the day and the time. They start at 6:30 tomorrow morning. A time that has already passed cannot be scheduled.
4. Read the words under the time. In a small window, scroll them. They say where the section deploys to. They say that anything you write before then goes out with the deploy. They also say what this {{machine}} needs at that moment.

On a PC:

- The PC must be switched on and awake, with its lid open, and you must be signed in.
- On battery, a PC goes to sleep sooner, so keep it awake until then.
- Plantoir does not wake the PC. If the PC is off or asleep at the time, the deploy runs the next time the PC is on and you are signed in. That could be after the class it was for. If that is too late, Plantoir cancels the deploy. See the part on how late a deploy may still run, below.
{{/windows}}

{{picture:schedule-deploy-1}}
alt: The Schedule a deploy {{sheet}}, with the Deploy at date and time, the plan under it, and the Schedule button.

{{mac}}
5. Press {{control:scheduleButton}}. The first time, macOS asks whether Plantoir may send notifications. Allow them, so that Plantoir can tell you how the deploy went.
{{/mac}}

{{windows}}
5. Press {{control:scheduleButton}}.
{{/windows}}

{{mac}}
A clock appears beside the section in the sidebar. Hold the pointer over it to read when the deploy will run. The text also says that this {{machine}} must be on and awake, and that a right-click cancels.
{{/mac}}

{{windows}}
A clock appears beside the section in the sidebar. Hold the pointer over it to read when the deploy will run. The text also says that this {{machine}} must be on and awake, with you signed in, and that a right-click cancels.
{{/windows}}

{{picture:schedule-deploy-2}}
alt: The sidebar with a clock beside one section, and the text that appears when the pointer rests on it.

A section holds one scheduled deploy at a time. To take the schedule back, choose {{menu:editUndo}}.

For a course that deploys to Netlify, the {{sheet}} also carries a note about Netlify's monthly allowance. See [Set up Netlify](page:netlify).

## What happens at the time

The deploy runs whether Plantoir is open or not. It makes the website again first if the section has changed. If the website cannot be made, nothing is deployed.

A scheduled deploy asks no questions. It does not ask about classes dated later, so every published class goes out. See [Classes dated after the next class, at Deploy](page:later-classes).

Afterwards, one notification says how it went. When all is well, it names the section, says where it deployed to on its own, and says your website has the new pages.

Click the notification to open that section in Plantoir. The section's window shows the same sentence.

If the deploy did not go out, a mark shows with that sentence and beside the section in the sidebar. The mark's shape says which of two things happened:

- **A triangle with an exclamation mark: Plantoir did not start the deploy.** For example, too much time had passed since the time you set, or the course was busy. Hold the pointer over the triangle in the sidebar and it says:
  {{say:app-rules#sidebarRowMarks.words.deployNotStarted}}
- **A circle with an exclamation mark: the deploy failed.** For example, the website could not be made, or the service could not be reached. Hold the pointer over the circle in the sidebar and it says:
  {{say:app-rules#sidebarRowMarks.words.deployFailed}}

The sentence in the section's window says what happened and what to do next. If Plantoir did not start the deploy, it also says why. The mark goes when you dismiss that sentence, or when a later scheduled deploy goes out.

{{picture:schedule-deploy-3}}
alt: The notification macOS shows after a scheduled deploy, which opens the section when clicked.

## The first scheduled deploy after an update

After Plantoir is updated, the first scheduled deploy can take longer than usual.

{{mac}}
Plantoir has to get its website builder ready again for the new version. It usually does that on its own soon after the update, and you see nothing. If it has not, a grey line with a clock shows above the section's website while the section has a deploy scheduled:

{{say:shared-rules#firstScheduledDeployAfterAnUpdate.wording.before}}

The button beside it is {{say:shared-rules#firstScheduledDeployAfterAnUpdate.wording.getReadyNowButton}}. Press it, and Plantoir gets ready now, so that the deploy does not have to. While it does, the line reads {{say:shared-rules#firstScheduledDeployAfterAnUpdate.wording.gettingReady}} Preview and Deploy still work.

You can also leave the line alone. The scheduled deploy then gets the website builder ready before it deploys. Your website has the new pages a minute or two later than the time you set. While it does, the line reads:

{{say:shared-rules#firstScheduledDeployAfterAnUpdate.wording.whileItRuns}}

Deploy is greyed until the scheduled deploy has finished.
{{/mac}}

{{windows}}
Plantoir says nothing about this beforehand, or while the deploy runs.
{{/windows}}

Afterwards, if the deploy went out and took ten seconds or more longer, the sentence in the section's window says so at its end. For example:

{{say:shared-rules#firstScheduledDeployAfterAnUpdate.wording.afterwards ; time = 14 seconds}}

The notification does not say this.

## How late a deploy may still run

{{mac}}
A {{machine}} that was asleep or switched off runs the deploy the next time it is awake and you are logged in. You choose how long after the set time that is still worth doing.
{{/mac}}

{{windows}}
A {{machine}} that was off or asleep runs the deploy the next time it is on and you are signed in. You choose how long after the set time that is still worth doing.
{{/windows}}

1. Select the course, and open the {{control:deployingPart}} part of its settings.
2. Under {{control:howLateSetting}}, choose one day, three days, one week or two weeks. One week is the choice to begin with.

If more time than that has passed, Plantoir cancels the deploy, leaves the website as it was, and tells you so.

## Remove a scheduled deploy

1. Select the section and choose {{menu:removeScheduledDeploy}} from the menu bar. The command is also in the menu that opens when you right-click the section.
2. The scheduled deploy is removed. To take this back, choose {{menu:editUndo}}. Undo sets the deploy again only while its time is still ahead.

Plantoir also turns a scheduled deploy off when you remove the section or the course, or rename the course. It does the same when you roll the section over to a new address. Making a copy of a course to keep for reference leaves the course's own scheduled deploys as they are.

## Change the time of a scheduled deploy

While a section has a deploy scheduled, it cannot be given a second one. {{menu:scheduleDeploy}} is greyed in the menu bar.

1. Select the section and choose {{menu:changeDeployTime}} from the menu bar. The command is also in the menu that opens when you right-click the section. The {{control:scheduleADeploy}} {{sheet}} opens, set to the time the deploy has now.

2. Set {{control:deployAt}} to the new date and time.

3. Press {{control:scheduleButton}}. The deploy now runs at the new time, and not at the old one.

To go back to the old time, choose {{menu:editUndo}}.

{{assistant}}
The assistant can change the time in one step. Ask it to schedule a section that already has a deploy set. The new deploy takes the place of the old one. The assistant's plan says so before you accept it, and names the time of the deploy it replaces.
{{/assistant}}

## If it does not work

{{mac}}
- **A sentence takes the place of the plan, and {{control:scheduleButton}} is greyed.** The text says why the deploy cannot be scheduled. The time may have passed, or a folder may need attention. Your account or token for the service may be missing from Plantoir's settings. Or the section may never have been deployed to that place.
- **The scheduled deploy stopped, and said it needed an answer nobody was there to give.** A deploy that runs on its own cannot ask for anything. The answer it needed may be a token. Add or change the token in Plantoir's settings, then deploy. See [See, change or remove a deploy token](page:deploy-tokens).
- **No notification came.** Notifications for Plantoir are turned off in macOS. The section's window still says how the deploy went.
- **The line above the section's website says** {{say:shared-rules#firstScheduledDeployAfterAnUpdate.wording.couldNotFinish}} Check that this {{machine}} is online, then press {{say:shared-rules#firstScheduledDeployAfterAnUpdate.wording.tryAgainButton}}. The scheduled deploy still runs at its time.
- **{{menu:scheduleDeploy}} is greyed.** The section already has a deploy scheduled. To move it, choose {{menu:changeDeployTime}} and pick the new time.
- **{{menu:scheduleDeploy}} is greyed and the section has no clock beside it.** The course is kept for reference. Such a course is never deployed, and the menu that opens on a right-click does not offer the command.
{{/mac}}

{{windows}}
- **A sentence shows under the time, and {{control:scheduleButton}} is greyed.** The text says why the deploy cannot be scheduled. The time may have passed, or a folder may need attention. Your account or token for the service may be missing from Plantoir's settings. Or the section may never have been deployed to that place.
- **The scheduled deploy stopped, and said it needed an answer nobody was there to give.** A deploy that runs on its own cannot ask for anything. The answer it needed may be a token. Add or change the token in Plantoir's settings, then deploy. See [See, change or remove a deploy token](page:deploy-tokens).
- **No notification came.** Notifications for Plantoir are turned off in Windows' own settings. The section's window still says how the deploy went.
- **{{menu:scheduleDeploy}} is greyed.** The section already has a deploy scheduled. To move it, choose {{menu:changeDeployTime}} and pick the new time.
- **{{menu:scheduleDeploy}} is greyed and the section has no clock beside it.** The course is kept for reference. Such a course is never deployed, and the menu that opens on a right-click does not offer the command.
{{/windows}}
