---
id: deploy-failed
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Views/Section/SectionDetailView.swift
- mac-app/QuartzTeachers/Views/Console/TaskProgressView.swift
- contracts/app-rules.json
- contracts/shared-rules.json
- mac-app/QuartzTeachers/Models/DeployTokens/DeployTokenWording.swift
keywords:
- deploy failed
- could not deploy
- deploy did not work
- deploy stopped
- deploy greyed
- deploy disabled
- token
- access token
- token refused
- account full
- no room
- banner
- expired token
- change token
- internet
- offline
- Netlify
- Cloudflare
- GitHub
- file too large
description: What the sentence after a failed deploy means and what to do about it, and the reasons the Deploy button is greyed or not there.
---
When a deploy does not finish, the section's window says what went wrong and what to do. This page lists those sentences, and the reasons {{control:deployButton}} can be greyed.

## Read the sentence in the section's window

Plantoir turns a failure it recognises into one sentence. Find yours here.

- No internet connection:
  {{say:app-rules#failureExplanations.cases[17].expect ~ Your computer couldn't reach the}}
- Netlify asks you to wait. The time it names can differ:
  {{say:app-rules#failureExplanations.cases[12].expect ~ Netlify is limiting how often websites can be deployed right now. Try deploying again in about a minute.}}
- Plantoir could not reach Cloudflare to check the token. There is a sentence like it for Netlify and one for GitHub:
  {{say:app-rules#failureExplanations.cases[21].expect ~ Plantoir could not reach Cloudflare}}
- The service refused your saved token while the deploy was starting. The sentence says that Plantoir needs your token to deploy, and to add it in Settings. See the part on a refused token, below.
- Your Cloudflare account has no room for another website. The sentence names the section and says it was not deployed. Each section uses one website every year. On Cloudflare, delete a website you no longer need, such as one from an earlier year, then deploy again. {{menu:editUndo}} in Plantoir cannot bring a deleted website back. Do not delete one that a class still uses. The deleted website's address stops working.
- A science simulation that a page uses has not been downloaded yet. The sentence names the section, the page and the simulation. See [Science simulations](page:phet). This is one:
  {{say:app-rules#failureExplanations.cases[2].expect ~ SPH3U Section 1 was not built: this computer could not reach PhET to download a science simulation}}
- A sound that a tune on a page plays has not been downloaded yet. The sentence names the section, the page and the sound. See [Music notation students can hear](page:music-notation). This is one:
  {{say:app-rules#failureExplanations.cases[36].expect ~ AMU1O Section 1 was not built: this computer could not reach GitHub to download 2 sounds}}
- The website has not been made yet:
  {{say:app-rules#failureExplanations.cases[25].expect ~ This website hasn't been built}}
- The section has no front page:
  {{say:app-rules#failureExplanations.cases[26].expect ~ This section has no front}}
- The front page's settings cannot be read:
  {{say:app-rules#failureExplanations.cases[28].expect ~ The settings at the top of this section's front page could not be read, so there is no website to deploy. Open the front page in Obsidian, fix its settings near line 3, then deploy again.}}
- A deploy to a folder could not copy every page:
  {{say:app-rules#failureExplanations.cases[11].expect ~ Plantoir could not copy every}}

{{picture:deploy-failed-2}}
alt: A deploy that failed, in the section's window, with the sentence that says what went wrong and what to do.

When Plantoir does not recognise what went wrong, it adds no sentence of its own. The window then shows what the deploy itself reported.

## A token that was refused

A service refuses a token that has expired, was deleted, or was turned off. When that happens during a deploy, the deploy stops and Plantoir removes the token it had saved. A deploy never stops to ask you for a new one. From then on {{control:deployButton}} is greyed, and a banner above the section's website says what Plantoir needs.

1. Make a new token on the service's website.
2. Press {{control:openSettings}} on the banner. The {{control:plantoirSettingsDeployingPane}} pane of Plantoir's settings opens.
3. Add the token in that service's part. See [See, change or remove a deploy token](page:deploy-tokens).
4. Go back to the section and press {{control:deployButton}}.

These pages say where a token comes from:

- [Put your site online with Cloudflare Pages](page:cloudflare)
- [Set up Netlify](page:netlify)
- [Deploy to GitHub Pages](page:github-pages)

## A missing front page

The section's {{control:problemsTab}} tab can put a front page back for you. See [The Problems tab](page:problems).

## A folder Plantoir could not open

A {{sheet}} says the section was not deployed, and names a folder of the course that Plantoir could not open. The website was left as it was.

{{mac}}
Press {{control:folderNotOpenedShowInFinder}} in the sheet, which shows the folder in the Finder. Then do what the sheet says:

{{say:shared-rules#folderNotOpened.words.advice.mac}}
{{/mac}}

{{windows}}
Press {{control:folderNotOpenedShowInFinder}}, which shows the folder in File Explorer. Then do what Plantoir says there:

{{say:shared-rules#folderNotOpened.words.advice.windows}}
{{/windows}}

## A file too large for Cloudflare Pages

Cloudflare Pages refuses any single file bigger than 25 MB, and the section is not deployed there. The section's {{control:problemsTab}} tab names the file, in a row of the kind {{control:problemsTabKindFileTooLarge}}. Shorten or compress the file. Or deploy the section to Netlify, which allows larger files.

## Deploy is greyed

Look first for a banner above the section's website. A banner shows when something a deploy needs is missing from Plantoir's settings, and it says what:

- your Cloudflare Account ID, your token, or both;
- an Account ID that cannot be one;
- a token the service did not accept;
- a Cloudflare token that cannot deploy to your account.

Press {{control:openSettings}} on the banner and put it right in the {{control:plantoirSettingsDeployingPane}} pane. {{control:deployButton}} is available again when nothing is missing. Plantoir does not show an alert for these, and does not let a deploy start and then fail.

With no banner, hold the pointer over {{control:deployButton}}. Its help says why when the course is being previewed or deployed somewhere else on this {{machine}}. That can be another copy of Plantoir, or a scheduled deploy that is running now. {{control:deployButton}} is available again once that preview is stopped or that deploy has finished.

{{assistant}}
An assistant that is previewing or deploying the course from another app holds it in the same way. An assistant that only has a session open on the course does not.
{{/assistant}}

{{picture:deploy-failed-1}}
alt: The Deploy button greyed in the toolbar, with the help that says the course is being deployed somewhere else on this {{machine}}.

{{control:deployButton}} is also greyed:

- while the section is already being deployed;
- while a copy of the course is being saved;
- while the working folder is being got ready;
- while the course is being renamed or restored from a backup, or its word for a unit is being changed;
- when the course deploys to a folder that is missing or cannot be written to. See [Deploy to a folder for your school's web space](page:folder-deploy).

A course kept for reference has no {{control:deployButton}} button at all, and {{menu:deploy}} is greyed for it. Such a course is never deployed.

## A second deploy of the same section

A section cannot be deployed while it is still being deployed, by you or by a scheduled deploy. The same is true while its website is still being made. Plantoir refuses the second deploy before anything changes. The window says the section cannot be deployed until that has finished, and ends with the words Nothing was changed.

## If it keeps failing

If the same failure keeps coming back, see [Send a problem report](page:report).
