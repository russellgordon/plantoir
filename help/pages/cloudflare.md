---
id: cloudflare
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Views/Settings/DeployingSettingsView.swift
- mac-app/QuartzTeachers/Views/Settings/DeployTokenRows.swift
- mac-app/QuartzTeachers/Views/CourseSettings/PublishingChoiceView.swift
- mac-app/QuartzTeachers/Views/Console/CredentialRequestSheet.swift
- mac-app/QuartzTeachers/Scripting/CredentialRequest.swift
- mac-app/QuartzTeachers/Models/PublishingDestinations.swift
- mac-app/QuartzTeachers/Views/Console/TaskProgressView.swift
- scripts/deploy.py
- contracts/app-rules.json
keywords:
- Cloudflare
- Cloudflare Pages
- Cloudfare
- pages.dev
- account ID
- API token
- token
- put online
- go live
- first deploy
- add token
- not set up
- free
- web address
description: Put a section's website on the web with Cloudflare Pages, from a new Cloudflare account to an address you can give your class.
---
Cloudflare Pages is a service that keeps a section's website on the web. A new course deploys there unless you choose another place. The course's settings say of it:

{{say:app-rules#publishingDestinations.sentences.cloudflareCaption}}
 This page goes from no Cloudflare account to a website with an address.

Cloudflare needs two things from you. Your Account ID says which account your websites go into. A token lets Plantoir deploy to that account. You add both once, in Plantoir's settings, and every course that deploys to Cloudflare Pages uses them.

## Copy your Account ID from Cloudflare

1. Make an account on Cloudflare's website, and sign in to [the Cloudflare dashboard](https://dash.cloudflare.com).
2. Find the Account ID and copy it. Plantoir gives the way:
   {{say:app-rules#credentialRequests.requests[3].steps[1] ~ Choose “Workers & Pages” from}}
   {{say:app-rules#credentialRequests.requests[3].steps[2] ~ Find “Account ID” on the}}

The ID is also the long run of letters and digits in your browser's address bar, after `dash.cloudflare.com/`.

## Save the Account ID in Plantoir

1. Open a working folder, if none is open.
2. Choose {{menu:settings}} and open the {{control:plantoirSettingsDeployingPane}} pane.
3. In the {{control:deployToCloudflarePages}} part, paste the ID into the {{control:plantoirSettingsCloudflareAccountID}} field. An ID is 32 letters and digits, and a line under the field says so when what you pasted cannot be one.

{{picture:cloudflare-1}}
alt: The Deploying pane of Plantoir's settings, with the Account ID field, the Where do I find this? button and the Token row.

{{mac}}
The {{control:plantoirSettingsWhereDoIFindThis}} button opens a sheet titled {{control:accountIDHelpSheetTitle}}. It repeats the steps above, and has a field of its own and a {{control:accountIDHelpSheetUseThisID}} button.
{{/mac}}

{{windows}}
{{control:plantoirSettingsWhereDoIFindThis}}, under the field, folds down to show how to find the ID.
{{/windows}}

## Add your token

1. In the same part of the pane, press {{control:deployTokensAddToken}}. A {{sheet}} opens. It lists the steps for making a token on Cloudflare's website, and has a link named {{control:connectToCloudflareSheetLink}}.
2. Follow the {{sheet}}'s steps in your browser. Two of them decide whether the token works:
   {{say:app-rules#credentialRequests.requests[1].steps[3] ~ Give it one permission, chosen}}
   {{say:app-rules#credentialRequests.requests[1].steps[4] ~ Under “Account Resources”, choose “Include”}}
3. Cloudflare shows the token once. Copy it, and paste it into the {{control:connectToCloudflareSheetTokenField}} field.
4. Press {{control:deployTokensCheckAndSave}}. Plantoir checks the token with Cloudflare, against the Account ID you saved. When Cloudflare accepts it, the token is saved securely on this {{machine}} and the {{sheet}} closes.

{{picture:cloudflare-3}}
alt: The {{sheet}} for adding a Cloudflare token, with its steps, the Cloudflare token field and the button that saves it.

The pane then says that Plantoir is connected to Cloudflare. [See, change or remove a deploy token](page:deploy-tokens) says how to look at the token later, and how to change it.

## Check where the course deploys

1. In the sidebar, select the course. Its settings show.
2. In the {{control:deployingPart}} part, look at {{control:deployingPartDeployTo}}. A new course already says {{control:deployToCloudflarePages}}. If yours does not, choose it.
3. Read the row named {{control:deployingPartAccountRow}} under it. It says that Cloudflare is connected. If it says {{control:deployingPartAccountIDNotSetYet}}, press {{control:openSettings}} beside it and finish the two parts above.

{{picture:cloudflare-2}}
alt: The Deploying part of a course's settings, with Deploy to set to Cloudflare Pages and the Account row under it.

## Deploy the section

1. Select the section and press {{control:deployButton}}.
2. If a {{sheet}} titled {{control:lastNameSheetTitle}} opens, type your last name and press {{control:websiteAddressSheetDeployButton}}. Plantoir uses it to name the website, and asks before the deploy starts. Cloudflare Pages does not ask you for a name for the website: Plantoir names it. [Your site's address](page:site-address) says how.
3. Wait while Plantoir makes the website and sends it. When it has finished, the window says that your website is live, and shows the address as a link.

{{picture:cloudflare-4}}
alt: A finished deploy in the section's window, saying the website is live and showing its address as a link.

4. Click the address to open the website and check it. That address is the one to give your class.

{{picture:cloudflare-5}}
alt: The class website open in a browser, at an address that ends in pages.dev.

Later deploys of this section ask nothing about the address. [Deploy a section](page:deploy) describes an ordinary deploy.

## If it does not work

- **{{control:deployButton}} is greyed.** A banner above the section's website says what Plantoir needs: your Account ID, your token, or both. Press {{control:openSettings}} on the banner, add what is missing, and go back to the section.
- **The banner says the Account ID is not right.** What is saved cannot be an Account ID. Copy it from Cloudflare again and paste it in the {{control:plantoirSettingsDeployingPane}} pane.
- **The banner says Cloudflare did not accept your token.** The token may have expired or been turned off. Make a new one and change it in the {{control:plantoirSettingsDeployingPane}} pane.
- **The banner says Plantoir needs your Cloudflare token, though you added one.** Cloudflare refused the token during a deploy, and Plantoir removed it. Make a new one and add it in the {{control:plantoirSettingsDeployingPane}} pane.
- **The banner says your token cannot deploy to your account.** The token lacks the permission, or names another account than the Account ID does. Make a token as the {{sheet}}'s steps say, and change it in the pane.
- **The token stops working months later.** A token made with an end date expires on that date. Plantoir shows the date in the {{control:plantoirSettingsDeployingPane}} pane of its settings. It also shows a warning above the section's website when the date is less than 30 days away, and after it. Make a new token, with an end date after the end of your school year or with none, and change it in that pane. See [See, change or remove a deploy token](page:deploy-tokens).
- **One file is too large.** Cloudflare has a limit on the size of any one file:
  {{say:app-rules#publishingDestinations.sentences.cloudflareSizeNote}}
- **Something else went wrong.** See [A deploy did not work](page:deploy-failed).
