---
id: deploy-tokens
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Views/Settings/DeployingSettingsView.swift
- mac-app/QuartzTeachers/Views/Settings/DeployTokenRows.swift
- mac-app/QuartzTeachers/Models/DeployTokens/DeployTokenPanel.swift
- mac-app/QuartzTeachers/Models/DeployTokens/DeployTokenWording.swift
- contracts/shared-rules.json
- contracts/app-rules.json
keywords:
- token
- tokens
- deploy token
- access token
- API token
- add token
- change token
- new token
- remove token
- expired token
- token expired
- end date
- expiry
- Netlify
- Cloudflare
- Cloudfare
- GitHub
- GitHub token
- connected
- not set up
- check again
description: Add the token that lets Plantoir deploy to your Netlify, Cloudflare, or GitHub account, see whether it still works, change it, or remove it.
---
A token is what lets Plantoir deploy to your Netlify, Cloudflare, or GitHub account. You add it once, in Plantoir's settings, and it is saved on this {{machine}}. This page says how to add a token, how to see whether it still works, and how to change or remove it.

## See your tokens

1. Open a working folder, if none is open. Plantoir checks a token from an open working folder.
2. Choose {{menu:settings}} and open the {{control:plantoirSettingsDeployingPane}} pane.

{{picture:deploy-tokens-1}}
alt: The Deploying pane of Plantoir's settings, where the Cloudflare Pages, Netlify, and GitHub Pages parts each have a Token row and a status line.

The pane has three parts: {{control:deployToCloudflarePages}}, {{control:deployTokensNetlifySection}}, and {{control:deployToGitHubPages}}. Each has a row named {{control:deployTokensTokenRow}}.

- **With no token saved**, the row says none is there yet, and the part has one button, {{control:deployTokensAddToken}}.
- **With a token saved**, the row shows dots in place of the token. The part has two buttons, {{control:deployTokensRemoveToken}} and {{control:deployTokensChangeToken}}. A status line under them says whether the token works.

Plantoir never shows a saved token.

## Add a token

1. Make a token on the service's website. [Put your site online with Cloudflare Pages](page:cloudflare) and [Set up Netlify](page:netlify) say how. For GitHub, the link in the {{sheet}} of the next step opens the form for you: see [Deploy to GitHub Pages](page:github-pages).
2. In the {{control:plantoirSettingsDeployingPane}} pane, press {{control:deployTokensAddToken}} in that service's part. A {{sheet}} opens with the steps for making a token, and a field.
3. Paste the token into the field, and press {{control:deployTokensCheckAndSave}}. Plantoir checks the token with the service. The {{sheet}}'s Cancel button is greyed while it checks.
4. When the token is accepted, it is saved and the {{sheet}} closes. The status line says the service is connected.

When the token is not saved, the reason shows under the field. Correct what the reason names, and press {{control:deployTokensCheckAndSave}} again.

For Cloudflare Pages, paste your Account ID into the field above the token first. Plantoir checks a Cloudflare token against that account.

## Read the status line

Plantoir checks each saved token when the pane opens. To check one again, press {{control:deployTokensCheckAgain}} at the end of its status line. The line says one of these things:

- **Connected.** The token is saved and the service accepts it.
- **Connected, with an end date.** Cloudflare and GitHub tell Plantoir when a token ends, so the line gives the date. When that date is less than 30 days away, the line is marked as a warning and asks you to make a new token. Netlify gives no end date, so nothing can warn ahead for a Netlify token.
- **The token is no longer accepted.** It was refused, has expired, or was turned off at the service. Change the token.
- **The token cannot deploy to the Cloudflare account above.** The token belongs to another account, or lacks the permission it needs.
- **The token could not be checked.** Plantoir could not reach the service. The token is still saved. Press {{control:deployTokensCheckAgain}} when this {{machine}} is online.

A check never changes or removes a token.

Plantoir remembers that a token was refused until you change it, or until the service accepts it again. Quitting Plantoir does not clear that.

## Change a token

1. Make a new token on the service's website. For GitHub, the link in the {{sheet}} of the next step opens the form for you.
2. In the {{control:plantoirSettingsDeployingPane}} pane, press {{control:deployTokensChangeToken}} in that service's part. The same {{sheet}} opens.
3. Paste the new token into the field, and press {{control:deployTokensCheckAndSave}}. Plantoir checks the token with the service. It then checks it against every class website this working folder has deployed.
4. When the token is accepted, it is saved and the {{sheet}} closes.

When the new token is not saved, your old token stays as it was.

## A token that cannot reach your class websites

A token belongs to one account. A token from a different account is a good token, but it cannot reach the websites your sections were deployed to with the old one. On Cloudflare Pages or Netlify, a deploy with it would make a new website at a new address. The links your students have would stop working. On GitHub Pages, a deploy with it stops, and makes no new website.

So Plantoir asks before it saves such a token. The question's title says how many of your class websites the token cannot reach. Under it, the question lists those websites, says what would happen to students' links, and gives the likely cause. For Cloudflare Pages and Netlify, it says the links would stop working. For GitHub Pages, it says they will keep working, and it names the GitHub account to sign in to for a token that works.

{{picture:deploy-tokens-2}}
alt: The question asked when a new token cannot reach some class websites, with the websites listed and a button for each choice.

{{mac}}
- **{{control:deployTokensKeepMyOldToken}}** changes nothing, and your old token stays. Pressing Escape chooses it too. Pressing Return chooses neither button.
- **{{control:deployTokensUseTheNewToken}}** saves the new token anyway. Choose it only when you mean those sections to go to new websites, for example because the old ones were deleted on purpose.
{{/mac}}

{{windows}}
- **{{control:deployTokensKeepMyOldToken}}** changes nothing, and your old token stays. Pressing Escape chooses it too. The question opens with this button ready, so pressing Enter or the Space bar chooses it as well.
- **{{control:deployTokensUseTheNewToken}}** saves the new token anyway. Choose it only when you mean those sections to go to new websites, for example because the old ones were deleted on purpose.
{{/windows}}

On GitHub Pages, {{control:deployTokensUseTheNewToken}} does not move a section to a new website. A section already deployed there cannot be deployed with a token from another account.

## A website that could not be checked

Sometimes the service accepts the new token, but does not answer when Plantoir asks about one of your class websites. Plantoir then cannot tell whether the token reaches that website, and it asks what to do. The question's title says how many websites could not be checked, and the question lists them. It says that the service accepted the token. It also says what the next deploy would do with a token from a different account. For Cloudflare Pages and Netlify, it would make a new website at a new address. For GitHub Pages, it would stop, and nothing would be deployed.

{{mac}}
- {{control:deployTokensTryAgain}} checks the same token again. Pressing Return chooses it.
- **{{control:deployTokensUseTheNewToken}}** saves the token without the check. Choose it when you know the token is from the same account as before.
- **{{control:deployTokensKeepMyOldToken}}** changes nothing.
{{/mac}}

{{windows}}
- {{control:deployTokensTryAgain}} checks the same token again. Pressing Enter chooses it.
- **{{control:deployTokensUseTheNewToken}}** saves the token without the check. Choose it when you know the token is from the same account as before.
- **{{control:deployTokensKeepMyOldToken}}** changes nothing.
{{/windows}}

## Remove a token

1. Press {{control:deployTokensRemoveToken}} in that service's part. A question opens. It says that deploys to that service stop until you add a new token, and that deploys set for later will not run.
2. Press {{control:deployTokensRemoveConfirm}}.

{{control:deployButton}} is then greyed for every section that deploys to that service, until you add a token. See [Deploy a section](page:deploy).

Removing a token here does not delete it at the service. To stop a token working everywhere, delete it on the service's website too.

## The warning before a token ends

A warning shows when the end date of a Cloudflare or GitHub token is less than 30 days away, and after that date. It is above the website of every section that deploys to that service. Netlify gives no end date, so there is no warning for a Netlify token. The warning has an {{control:deployTokenEndOpenSettings}} button, which opens the {{control:plantoirSettingsDeployingPane}} pane.

Make a new token at the service, with an end date after the end of your school year, and change it here. A Cloudflare token can also have no end date. The warning goes once the new token is saved.

## If it does not work

- **{{control:deployTokensAddToken}} is greyed, and the status line says to open a working folder.** No window with a working folder is open. Open one, then press {{control:deployTokensCheckAgain}}.
- **The reason under the field says what was pasted has a space, a line break, or a character no token has.** More than the token was copied, or it was copied from a document that changed it. Copy the token again from the service's own page.
- **Cloudflare did not accept the token.** Check that the token has the permission the {{sheet}}'s steps name, and that the {{control:plantoirSettingsCloudflareAccountID}} above is your own.
- **The reason says the Account ID is not a whole ID.** Correct the {{control:plantoirSettingsCloudflareAccountID}} first. See [Put your site online with Cloudflare Pages](page:cloudflare).
- **The reason says the token could not be saved on this {{machine}}.** The service accepted the token, but the place where this {{machine}} keeps passwords may be locked. Restart the {{machine}}, then add the token again.
- **{{control:deployButton}} is greyed after a token was refused.** A banner above the section's website says why. See [A deploy did not work](page:deploy-failed).
