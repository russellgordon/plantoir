---
id: netlify
checked: 2.0.0
factsChecked: 2026-11-01
covers:
- mac-app/QuartzTeachers/Views/CourseSettings/PublishingChoiceView.swift
- mac-app/QuartzTeachers/Views/Settings/DeployingSettingsView.swift
- mac-app/QuartzTeachers/Views/Settings/DeployTokenRows.swift
- mac-app/QuartzTeachers/Views/Console/CredentialRequestSheet.swift
- mac-app/QuartzTeachers/Views/Section/WebsiteAddressAtDeploySheet.swift
- mac-app/QuartzTeachers/Scripting/CredentialRequest.swift
- mac-app/QuartzTeachers/Models/PublishingDestinations.swift
- scripts/deploy.py
- contracts/app-rules.json
- contracts/shared-rules.json
- documentation/07-deployment.md
keywords:
- Netlify
- netlify.app
- access token
- token
- add token
- credits
- free plan
- allowance
- paused site
- site not available
- surname
- last name
- site name
description: Deploy a course's sections to Netlify, and what to know about the monthly allowance on Netlify's free plan before you choose it.
---
Netlify is one of the three places a course can deploy to. This page says what to know before you choose it, how to add your Netlify token, and what the first deploy asks.

## Before you choose Netlify

When you choose Netlify, the course's settings show this note:

{{say:app-rules#publishingDestinations.sentences.netlifyNote}}

The figures on Netlify's free plan for such an account, as Netlify gave them on the date at the foot of this page:

- The account gets {{fact:netlifyCreditsAMonth}} credits a month, and that is a hard limit.
- One deploy of one section uses {{fact:netlifyCreditsADeploy}} credits. Each section is a website of its own, so one deploy of each of three sections uses {{fact:netlifyCreditsToDeployThreeSections}} in all.
- Visits to your websites use credits as well.
- When the credits run out, Netlify pauses every site in the account until the account's next monthly cycle begins. Visitors see a notice that the site is not available.

Publishing or hiding a page in Plantoir uses no credits, because nothing is sent until you deploy.

## Add your Netlify token

A token lets Plantoir deploy to your Netlify account. You add it once, in Plantoir's settings, and every course that deploys to Netlify uses it.

1. Open a working folder, if none is open.
2. Choose {{menu:settings}} and open the {{control:plantoirSettingsDeployingPane}} pane.
3. In the {{control:deployTokensNetlifySection}} part, press {{control:deployTokensAddToken}}. A {{sheet}} opens. It lists the steps for making an access token on Netlify's website, and has a link named {{control:connectToNetlifySheetLink}}.
4. Follow the {{sheet}}'s steps in your browser. One of them is about the token's expiry, and it matters months later. Netlify's tokens start with an expiry of 7 days. Set a date after the end of your school year, or choose no expiry if Netlify offers it. Once a token has expired, deploys stop until you change it.
5. Netlify shows the token once. Copy it, and paste it into the {{control:connectToNetlifySheetTokenField}} field.
6. Press {{control:deployTokensCheckAndSave}}. Plantoir checks the token with Netlify. When Netlify accepts it, the token is saved securely on this {{machine}} and the {{sheet}} closes.

The pane then says that Plantoir is connected to Netlify. [See, change or remove a deploy token](page:deploy-tokens) says how to look at the token later, and how to change it.

## Choose Netlify for the course

1. In the sidebar, select the course. Its settings show.
2. In the {{control:deployingPart}} part, open {{control:deployingPartDeployTo}} and choose {{control:deployToNetlify}}.
3. Read the row named {{control:deployingPartAccountRow}} under it. It says that Netlify is connected. If it says {{control:deployingPartAccountIDNotSetYet}}, press {{control:openSettings}} beside it and add your token.

## Deploy for the first time

1. Select the section and press {{control:deployButton}}.
2. A {{sheet}} asks for the website's address, before anything is built or sent. For Section 2 its title is {{say:shared-rules#websiteAddress.words.chooseTitle ; section = 2}}. If Plantoir does not have your last name yet, type it in the {{control:websiteAddressSheetLastNameField}} field. Plantoir asks for it once, and puts it in the suggested address.

{{picture:netlify-1}}
alt: The {{sheet}} at a first deploy to Netlify, with the Last name field and the Website address field.

3. Read the name in the {{control:websiteAddressSheetAddressField}} field. Keep it or change it, and press {{control:websiteAddressSheetDeployButton}}. [Your site's address](page:site-address) explains the name.
4. Wait while Plantoir makes the website and sends it. When it has finished, the window says that your website is live, and shows the address as a link. That address is the one to give your class.

If someone else on Netlify already uses the name, a {{sheet}} titled {{control:websiteAddressTakenSheetTitle}} opens during the deploy and asks for a different one. Each section has a website of its own, so the first deploy of another section asks for that section's address. After that, a section's deploys ask nothing about the address, unless its website is deleted at Netlify. A deploy never asks for your token.

## Scheduled deploys

A scheduled deploy uses the allowance like any other, and the {{sheet}} that schedules one carries a note about it. A section must be deployed to Netlify once by hand before a deploy can be scheduled. See [Schedule a deploy for later](page:schedule-deploy).

## If it does not work

- **{{control:deployButton}} is greyed.** A banner above the section's website says that Plantoir needs your Netlify token. Press {{control:openSettings}} on the banner and add it.
- **Deploys stop working months later.** The token has expired. Netlify's tokens start with an expiry of 7 days unless you change it when you make one. Netlify does not tell Plantoir when a token will end, so nothing warns you ahead. Afterwards, {{control:deployButton}} is greyed, and a banner above the section's website says that Plantoir needs your Netlify token, or that Netlify did not accept it. Make a new token, and add it in the {{control:plantoirSettingsDeployingPane}} pane of Plantoir's settings. See [See, change or remove a deploy token](page:deploy-tokens).
- **Students see a notice that the site is not available.** The month's credits may have run out. Netlify brings the sites back when the account's next monthly cycle begins.
- **The name is taken.** Add a number to the end, or your school's initials. See [Your site's address](page:site-address).
- **Something else went wrong.** See [A deploy did not work](page:deploy-failed).

If the allowance is too small for the way you deploy, Cloudflare Pages has no limit on visitors. See [Choose where a section deploys](page:destinations).
