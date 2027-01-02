---
id: deploy
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Views/Section/SectionDetailView.swift
- mac-app/QuartzTeachers/Views/Console/TaskProgressView.swift
- mac-app/QuartzTeachers/Views/Console/TaskCancelButton.swift
- mac-app/QuartzTeachers/Models/StopQuestion.swift
- mac-app/QuartzTeachers/Views/Settings/StopQuestionSettingsSection.swift
- mac-app/QuartzTeachers/Views/Section/DeployDestinationLinks.swift
- mac-app/QuartzTeachers/Views/Section/WebsiteCheckViews.swift
- mac-app/QuartzTeachers/Models/WebsiteCheck/WebsiteCheckWording.swift
- mac-app/QuartzTeachers/Models/Undo/UndoDeployStep.swift
- contracts/app-rules.json
- contracts/shared-rules.json
- mac-app/Tests/Goldens/menu-bar.txt
keywords:
- deploy
- upload
- go live
- put online
- update the site
- send the site
- students cannot see
- site address
- cannot deploy yet
- undo deploy
- take back a deploy
- check website
- check the website
- website could not be checked
- does the website work
description: Deploy sends a section's whole website, with every page published for that section, to the place the course deploys to.
---
To deploy a section is to send its website to where students read it. A deploy carries every page that is published for that section at that moment.

## Steps

1. In the sidebar, select the section.
2. Press {{control:deployButton}} in the toolbar, or choose {{menu:deploy}} ({{key:deploy}}).
3. If a {{sheet}} titled {{control:laterClassesTitle}} opens, answer it. Plantoir asks only when published classes are dated after the next class. [Classes dated after the next class, at Deploy](page:later-classes) says what the ticks mean.
4. Wait while Plantoir makes the website and sends it. The section's window says what is happening. If the section's preview was running, it is stopped. To stop the deploy, press {{control:cancel}} in the window.

{{picture:deploy-2}}
alt: The section's window during a deploy, with a line that says what is happening now.

{{mac}}
Plantoir asks first, because a deploy stopped part way can leave the website partly updated: choose {{control:stopDeploy}} to stop it, or {{control:cancel}} to let it finish. The Escape key and Command-Period press {{control:cancel}} in the window as well. In the question they choose {{control:cancel}}, and the Return key chooses {{control:stopDeploy}}. While you are typing in a box, the keys belong to the box.

To stop deploys without being asked, tick {{control:stopQuestionDontAskAgain}} in the question and choose {{control:stopDeploy}}. Ticking it and choosing {{control:cancel}} changes nothing. From then on, {{control:cancel}}, the Escape key and Command-Period stop a deploy at once. To be asked again, choose {{menu:settings}}, open the {{control:plantoirSettingsDeployingPane}} pane, and turn on {{control:asksBeforeStoppingADeploy}} under {{control:stopQuestionSection}}.
{{/mac}}

{{windows}}
Plantoir asks first, because a deploy stopped part way can leave the website partly updated: choose {{control:stopDeploy}} to stop it, or {{control:cancel}} to let it finish. The Escape key presses {{control:cancel}} in the window as well. In the question it chooses {{control:cancel}}, and the Enter key chooses {{control:stopDeploy}}. While you are typing in a box, the Escape key belongs to the box.

To stop deploys without being asked, tick {{control:stopQuestionDontAskAgain}} in the question and choose {{control:stopDeploy}}. Ticking it and choosing {{control:cancel}} changes nothing. From then on, {{control:cancel}} and the Escape key stop a deploy at once. To be asked again, choose {{menu:settings}}, open the {{control:plantoirSettingsDeployingPane}} pane, and turn on {{control:asksBeforeStoppingADeploy}} under {{control:stopQuestionSection}}.
{{/windows}}

5. Read the result when the window says the deploy is done.
   - For Netlify, Cloudflare Pages, or GitHub Pages, it says that your website is live, and shows the website's address as a link.
   - For GitHub Pages, a line may show under the address. It says that a page opened shortly before the deploy may show its old version for up to 10 minutes. It does not show after a section's first deploy.
   - For a folder on this {{machine}}, it says so, and has two buttons: {{control:deployedFolderOpenInBrowser}} and {{control:showInFinder}}.
   - For a course that deploys to more than one place, it shows a link or those buttons for each.

{{picture:deploy-3}}
alt: A finished deploy in the section's window, with the website's address shown as a link.

6. Click the address to open the website and check it. For a folder, press {{control:deployedFolderOpenInBrowser}}. See [Deploy to a folder for your school's web space](page:folder-deploy).

## Before the first deploy to Cloudflare Pages, Netlify, or GitHub Pages

A deploy to Cloudflare Pages, Netlify, or GitHub Pages needs your account with that service. You set the account up once, in Plantoir's settings, and every course uses it. A deploy never stops part way to ask for it. If the service refuses the token while a deploy is starting, the deploy stops and the window says what to add.

Until the account is set up, {{control:deployButton}} is greyed. A banner above the section's website says what is missing, and its {{control:openSettings}} button opens the {{control:plantoirSettingsDeployingPane}} pane. These pages take you through it:

- [Put your site online with Cloudflare Pages](page:cloudflare)
- [Set up Netlify](page:netlify)
- [Deploy to GitHub Pages](page:github-pages)

A course that deploys to a folder on this {{machine}} needs no account.

The first deploy of a section may ask you something about the website's address before it starts. It may ask for your last name, and for Netlify it asks for the address. Cloudflare Pages names the website for you. So does GitHub Pages, which asks during the deploy, and only when your GitHub account already has a repository of that name. [Your site's address](page:site-address) says what each question means.

[Choose where a section deploys](page:destinations) explains the four places a course can deploy to.

## What a deploy sends

- **The whole website of one section.** You deploy a section, never a single page.
- **Every page published for that section.** A page you published last week and have not looked at since goes out too.
- **Nothing that is hidden in that section.**

Previewing first shows you what the deploy will send. See [Preview a section](page:preview). [Publishing and deploying](page:publish-and-deploy) explains how the two acts differ.

## After the deploy

A line may appear at the top of the section's page, counting hidden pages. It appears when pages students can now see link to pages that are still hidden. See [Publish the pages a class page links to](page:links-checklist).

To have a section deploy at a later time without you, see [Schedule a deploy for later](page:schedule-deploy).

## Plantoir checks the website

When a deploy to Cloudflare Pages, Netlify, or GitHub Pages has finished, Plantoir checks that the things on the website work. It opens pages out of sight, and only the ones that hold something that runs:

- a diagram Plantoir draws from text ([Flowcharts and other diagrams from text](page:diagrams-from-text)), or a graph students can move ([Diagrams and graphs](page:figures));
- a GeoGebra sketch or a science simulation;
- a 3D model ([3D models students can turn](page:models-3d)), or a tune with a Play button ([Music notation students can hear](page:music-notation));
- a self-check question or runnable code;
- a YouTube or Vimeo video.

On those pages it also looks for mathematics that did not show properly and for pictures that are missing. A drawn diagram and a statistical plot are pictures made with the website, so they do not cause a page to be opened. For runnable code, it makes sure that the language starts. It does not press Run. It plays each tune with no sound.

The check shows under the website's address, with the page it has reached. The deploy is already finished, so {{control:websiteCheckCancelButton}} there stops only the check. At the end a line says how many pages were checked and how many problems were found. Each problem has a row in the section's {{control:problemsTab}} tab. See [The Problems tab](page:problems).

To check the website at any other time, choose {{menu:checkWebsite}}. The check then shows at the top of the section's window, above the tabs. Press {{control:websiteCheckDoneButton}} to close the result.

A scheduled deploy may finish while Plantoir is closed. Plantoir then checks the website the next time it is open. That check shows nothing while it runs. Any problem it finds is in the {{control:problemsTab}} tab.

A folder on this {{machine}} is not checked.

## Take a deploy back

Choose {{menu:editUndo}}, which names the deploy while it is the last thing you did. The website goes back to what it showed before that deploy. Your pages in the course do not change.

- On Cloudflare Pages, Netlify, or GitHub Pages, Undo needs the internet and your token, because the website is changed at the service. When either is missing, the command is greyed and a line under it says why.
- Netlify keeps an earlier website for a limited time. After that the command is greyed, with this reason:
  {{say:shared-rules#undo.deployStep.words.undoGreyedTooOld}}
- If the website has been deployed again since, Plantoir changes nothing and says so.
- On GitHub Pages, Undo also needs the earlier website, which Plantoir keeps on this {{machine}}.
- On Cloudflare Pages, Netlify, or GitHub Pages, a first deploy that is taken back leaves one page at the same address. It says the class website is not available.
- On Cloudflare Pages, a page that Undo took away may still open at its own address for a while.
- For a folder, Undo puts the folder back as it was before the deploy, and needs no internet. If you had uploaded the folder to your web space, upload it again.

[Undo and redo](page:undo) says more, with what happens when the service does not answer.

## Banners above the section's website

A banner is a line above the website in the section's window, with a button that takes you to the place to put it right.

- **Something a deploy needs is missing.** {{control:deployButton}} is greyed until it is there. The banner names it: your Cloudflare Account ID, a token, or both. It also shows when the service did not accept your token, or when your Cloudflare token cannot deploy to your account. Press {{control:openSettings}}. See [See, change or remove a deploy token](page:deploy-tokens).
- **A Cloudflare or GitHub token is about to end.** The banner shows when the token's end date is less than 30 days away, and after that date. Deploys still work until the token ends. Press {{control:deployTokenEndOpenSettings}} and change the token.
- **The section's custom domain is not valid.** The section was deployed, and its website is at the address the service gives. Students cannot reach it at the domain. Press {{control:customAddressNotValidButton}} in the banner, then correct the domain or remove it. See [Choose where a section deploys](page:destinations).

## If it does not work

- **{{control:deployButton}} is greyed, and a banner is above the website.** Something the deploy needs from Plantoir's settings is missing or was refused. The banner says what. Press {{control:openSettings}}.
- **{{control:deployButton}} is greyed, with no banner.** The section is already being deployed, a copy of the course is being saved, or the working folder is still being made ready. It is greyed while the course is being renamed or restored from a backup, or while its word for a unit is being changed. It is also greyed when the course deploys to a folder that is missing or cannot be written to. See [Deploy to a folder for your school's web space](page:folder-deploy). Hold the pointer over the button: the button's help says when the folder cannot be used. It also says when the course is being previewed or deployed somewhere else on this {{machine}}.
- **An alert titled {{control:cannotDeployYet}} appears.** The deploy could not start, and the alert says why. One example is a deploy folder that cannot be used.
- **There is no {{control:deployButton}} button.** The course is kept for reference, and {{menu:deploy}} is greyed for it too. A course kept for reference is never deployed.
- **You pressed {{control:cancel}} on the question about later classes.** Nothing was deployed.
- **A {{sheet}} says the section was not deployed, and names a folder.** Plantoir could not open that folder of the course, so the website was left as it was. [A deploy did not work](page:deploy-failed) says how to give yourself permission to open it. Then deploy again.
- **The window says something went wrong.** It gives an explanation. See [A deploy did not work](page:deploy-failed).
- **A line counts pages that could not be checked.** That does not mean something is wrong with those pages. Often the website was slow to answer. GitHub Pages may also show the old version of a page for up to 10 minutes after a deploy. Choose {{menu:checkWebsite}} to try again.
- **Plantoir could not reach the website to check it.** It says:
  {{say:shared-rules#websiteCheck.words.websiteNotReached}}
- **{{menu:checkWebsite}} is greyed.** The section has no website on Cloudflare Pages, Netlify, or GitHub Pages yet, it is being deployed, or its website is being checked now. It is also greyed for a course kept for reference.
- **A change to the course's settings did not go out.** A deploy uses the settings as they are when it starts. Deploy again.
