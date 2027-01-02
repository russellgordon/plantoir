---
id: github-pages
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Views/Settings/DeployingSettingsView.swift
- mac-app/QuartzTeachers/Views/Settings/DeployTokenRows.swift
- mac-app/QuartzTeachers/Views/CourseSettings/PublishingChoiceView.swift
- mac-app/QuartzTeachers/Views/Console/CredentialRequestSheet.swift
- mac-app/QuartzTeachers/Views/Console/GitHubPagesTenMinuteNote.swift
- mac-app/QuartzTeachers/Scripting/CredentialRequest.swift
- mac-app/QuartzTeachers/Scripting/GitHubTokenLink.swift
- scripts/deploy.py
- scripts/github_pages.py
- contracts/shared-rules.json
keywords:
- GitHub
- GitHub Pages
- Github
- github.io
- GitHub token
- token
- add token
- repository
- public
- who can see
- first deploy
- 10 minutes
- free
- web address
description: Deploy a course's sections to GitHub Pages, from a GitHub token to an address for your class. Who can see the website's files.
---
GitHub Pages is one of the four places a course can deploy to. This page says who can see what you deploy there, how to add your GitHub token, and what a deploy does.

You need a GitHub account, and a token that lets Plantoir deploy to it. You add the token once, in Plantoir's settings, and every course that deploys to GitHub Pages uses it. There is no Account ID to copy.

## Who can see the files

The course's settings say this of GitHub Pages:

{{say:app-rules#publishingDestinations.sentences.githubPagesCaption}}

GitHub keeps a website in what it calls a repository, which is a folder of files. Plantoir makes one repository for each section, and the repository is public. Anyone can look through its files on GitHub, as well as read the website.

Each deploy replaces everything in the repository with one fresh copy of the website. GitHub may still give out an earlier version of a file. So a page that you hid after it was deployed may still be found there.

Do not deploy to GitHub Pages anything that must not be public.

## Add your GitHub token

1. Open a working folder, if none is open.
2. Choose {{menu:settings}} and open the {{control:plantoirSettingsDeployingPane}} pane.
3. In the {{control:deployToGitHubPages}} part, the last of the three, press {{control:deployTokensAddToken}}. A {{sheet}} opens. It has five steps, a link named {{control:addGitHubTokenSheetLink}}, and a field named {{control:addGitHubTokenSheetTokenField}}.

{{picture:github-pages-1}}
alt: The {{sheet}} for adding a GitHub token, with its steps, the link to GitHub's form, the GitHub token field and the button that saves it.

4. Click the link. GitHub's form for a new token opens in your browser, mostly filled in. It has the token's name, which is Class websites, an end date, and what the token may do.
5. Fill in the one thing the link cannot. The {{sheet}} says which:
   {{say:app-rules#credentialRequests.requests[6].steps[1] ~ Under “Repository access”, choose}}
6. Make the token. GitHub shows it as a long code. Copy the code before you leave that page.
7. Paste the code into the {{control:addGitHubTokenSheetTokenField}} field. {{control:deployTokensCheckAndSave}} is greyed while the field is empty.
8. Press {{control:deployTokensCheckAndSave}}. Plantoir checks the token with GitHub. When GitHub accepts it, the token is saved securely on this {{machine}} and the {{sheet}} closes.

The pane then says that Plantoir is connected to GitHub, and when the token ends. [See, change or remove a deploy token](page:deploy-tokens) says how to change the token later.

Two things about this token are worth knowing.

- **It ends.** The end date the link fills in is usually 31 July, after the school year. A token made in June, from the 2nd on, usually ends the next June instead, and the {{sheet}} then says so. After the end date, deploys stop until you make a new token. The {{control:plantoirSettingsDeployingPane}} pane shows the date. When it is less than 30 days away, a warning also shows above the website of every section that deploys to GitHub Pages.
- **It reaches more than your class websites.** The token can also read, change or delete any other repository you own, private ones too. Keep it as private as a password.

## Choose GitHub Pages for the course

1. In the sidebar, select the course. Its settings show.
2. In the {{control:deployingPart}} part, open {{control:deployingPartDeployTo}} and choose {{control:deployToGitHubPages}}, the third in the menu. A grey line under the choice says who can see the files.
3. Read the row named {{control:deployingPartAccountRow}} under it. It says that GitHub is connected. If it says {{control:deployingPartAccountIDNotSetYet}}, press {{control:openSettings}} beside it and add your token.

{{picture:github-pages-2}}
alt: The Deploying part of a course's settings, with Deploy to set to GitHub Pages, its grey line and the Account row.

## Deploy for the first time

1. Select the section and press {{control:deployButton}}.
2. If a {{sheet}} titled {{control:lastNameSheetTitle}} opens, type your last name. Then press {{control:websiteAddressSheetDeployButton}}. Plantoir asks this once for each working folder, before the deploy starts. It uses the name in the addresses of your class websites.
3. Wait while Plantoir makes the website and sends it. Plantoir then waits for GitHub to put the new version up, which takes about a minute. When that is done, the window says that your website is live, and shows the address as a link. That address is the one to give your class.

Plantoir names the website and does not ask you about the name, with one exception. If your GitHub account already has a repository of that name, a {{sheet}} titled {{say:shared-rules#githubPages.nameTaken.sheet.title}} opens. The next name is already filled in, such as the same name ending in `-2`. Keep it or type another. Then press {{control:websiteAddressSheetUseButton}}. Plantoir never changes a repository that it did not make.

## The address

The address is your GitHub account's name in small letters, then `github.io`, then the website's name. An example is `quillfeather.github.io/mcv4u-s1-2026-quillfeather`. The name is made as it is for Cloudflare Pages: [Your site's address](page:site-address) says how.

Plantoir cannot set a domain of your own for a website on GitHub Pages.

## Later deploys

Later deploys of the section ask nothing. After each of them, this line shows under the address:

{{say:shared-rules#githubPages.words.tenMinutes}}

{{picture:github-pages-3}}
alt: A finished deploy to GitHub Pages in the section's window, with the address as a link and the line about 10 minutes under it.

A student who still sees the old version of a page can reload it later. The line does not show after a section's first deploy.

## What differs from the other services

- **A program that reads input.** On a website deployed to GitHub Pages, a box shows above the Run button, and the student types every answer into it first. See [Code students can run](page:code).
- **A file you add by hand.** A file that you add to a section's repository on GitHub is removed at the next deploy.
- **Sizes.** GitHub has two limits. Over either one, the section is not deployed there.

| What | Limit |
|---|---|
| One file | 100 MB |
| One section's website | 1 GB |

## Take a deploy back

Choose {{menu:editUndo}} while it names the deploy. For GitHub Pages, Undo needs the internet, your token, and the earlier website, which Plantoir keeps on this {{machine}}. See [Undo and redo](page:undo).

## If it does not work

- **{{control:deployButton}} is greyed.** A banner above the section's website says that Plantoir needs your GitHub token. Press {{control:openSettings}} on the banner and add it. If the banner says that GitHub didn't accept your token, the saved token no longer works. Press {{control:openSettings}}, then {{control:deployTokensChangeToken}}, and make a new token.
- **The {{sheet}} says your GitHub token can't deploy to your account.** GitHub accepted the token, but the token may not make a website, so it was not saved. All repositories was probably not chosen, or the form was filled in without Plantoir's link. Open the form with the link in the {{sheet}}, choose All repositories, make a new token and paste it.
- **The window says Plantoir needs your GitHub token, though you added one.** GitHub refused the saved token as the deploy started. The token has reached its end date, or was deleted on GitHub. Plantoir has removed it, and {{control:deployButton}} is greyed. Make a new token: in the {{control:plantoirSettingsDeployingPane}} pane, press {{control:deployTokensAddToken}}.
- **The window says GitHub did not accept your token.** GitHub refused the token later in the deploy. The likely causes are the same, and the token is still saved. In the {{control:plantoirSettingsDeployingPane}} pane, press {{control:deployTokensChangeToken}} and make a new token. Then deploy again.
- **The window says the token is not allowed to make or change the website.** All repositories was probably not chosen when the token was made, or GitHub's form was filled in without Plantoir's link. The link fills in what the token may do. In the {{control:plantoirSettingsDeployingPane}} pane, press {{control:deployTokensChangeToken}}, open the form with the link there, and choose All repositories. Then deploy again.
- **The window says the website belongs to another GitHub account.** Your token is for a different account from the one the section was deployed with. Sign in to GitHub as the account the window names, then press {{control:deployTokensChangeToken}} and make a token there. Then deploy again.
- **The window says some files, or the website, are too large.** The files over the limit are listed in a table. For a whole website that is too large, the likely cause is large files such as videos. Make them smaller, or take them out of the course. Then deploy again.
- **The window says GitHub is refusing more requests.** Many deploys were probably made close together. Wait an hour, then deploy again.
- **The window says the website was changed while the deploy was running.** Another deploy of the section probably finished first, perhaps from another computer. Deploy again to put this version up instead.
- **The window says GitHub did not take the website, or could not put it up.** GitHub may be having trouble. Wait a few minutes, then deploy again. If GitHub does not take it a second time, [report the problem](page:report).
- **The window says the section's files are on GitHub, but the website could not be put up.** GitHub may not have answered, or your token may not be allowed to do this. Deploy again. If it happens again, press {{control:deployTokensChangeToken}} and make a new token.
- **The window says GitHub did not answer.** This {{machine}} is offline, or GitHub has trouble. Check the connection and deploy again.
- **The window says GitHub has the new website but had not put it up after 12 minutes.** It may still appear by itself. Look at the address later, and deploy again if the new version is not there.
- **Something else went wrong.** See [A deploy did not work](page:deploy-failed).
