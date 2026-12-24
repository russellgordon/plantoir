# Batch 7: text that is still moving

Branches: `batch/win-3d-5` is #1129 with #923 to #926 (deploy accounts). `issue/915-a-new-address` is #915. The review of 2026-12-24 found rulings 209.2 and 209.3 on `batch/win-3d-5`; ruling 209.24A (a title that counts the websites) was not confirmed there.

MOVING | deploy-tokens | opening, and every part of the page | A token is what lets | #1129 #924 #926 (batch/win-3d-5: Token row, Add Token…, Save, no token asked at a deploy)
MOVING | deploy-tokens | Read the status line | Plantoir remembers that a token | #1129 (ruling 209.3, now on batch/win-3d-5)
MOVING | deploy-tokens | A website that could not be checked | Sometimes the service accepts the | #925 (rulings 208, 209.1 and 209.24A: the ending about a new website, and a title that counts the websites; the branch still says "one of")
MOVING | deploy-tokens | Remove a token | Press Remove Token in that | #1129 (batch/win-3d-5: the question's new words and its row about deploys set for later)
MOVING | deploy | Before the first deploy to Cloudflare Pages or Netlify | A deploy to Cloudflare Pages | #1129 (batch/win-3d-5)
MOVING | deploy | Banners above the section's website | Something a deploy needs is | #1129 (ruling 209.2, now on batch/win-3d-5)
MOVING | deploy | Banners above the section's website | The section's custom domain is | #1129 (batch/win-3d-5, contract deployTokens.customAddressNotValid; the button's label is not ruled, so the page does not name it)
MOVING | deploy | If it does not work | Deploy is greyed, and a | #1129 (batch/win-3d-5; the Cannot Deploy Yet alert stays for a folder or settings that cannot be read)
MOVING | deploy | Take a deploy back | On Cloudflare Pages, a page | #763 (open: Cloudflare may still show a page that Undo Deploy took away; contract undo.deployStep.afterEffect)
MOVING | cloudflare | opening | Cloudflare needs two things from | #1129 (batch/win-3d-5)
MOVING | cloudflare | Add your token | In the same part of | #1129 #924 (batch/win-3d-5; ruling 209.24B: the button is Save)
MOVING | cloudflare | Check where the course deploys | Read the row named Account | #1129 (ruling 154, batch/win-3d-5)
MOVING | cloudflare | If it does not work | Deploy is greyed. A banner | #1129 (batch/win-3d-5, with ruling 209.2)
MOVING | netlify | Add your Netlify token | A token lets Plantoir deploy | #1129 #924 (batch/win-3d-5)
MOVING | netlify | Choose Netlify for the course | Read the row named Account | #1129 (ruling 154, batch/win-3d-5)
MOVING | netlify | Deploy for the first time | The questions always come in | #1129 (batch/win-3d-5: no token question at a deploy)
MOVING | netlify | If it does not work | Deploy is greyed. A banner | #1129 (batch/win-3d-5)
MOVING | destinations | The Account row | Plantoir uses one Cloudflare account | #1129 (ruling 154, batch/win-3d-5)
MOVING | destinations | If it does not work | The Account row says Not | #1129 (batch/win-3d-5)
MOVING | destinations | If it does not work | A banner above a section's | #1129 (batch/win-3d-5, contract deployTokens.customAddressNotValid)
MOVING | deploy-failed | Read the sentence in the section's window | The service refused your saved | #1129 (batch/win-3d-5, contract deployTokens.partWay)
MOVING | deploy-failed | A token that was refused | A service refuses a token | #1129 (batch/win-3d-5)
MOVING | deploy-failed | Deploy is greyed | Look first for a banner | #1129 (batch/win-3d-5, with ruling 209.2)
MOVING | schedule-deploy | If it does not work | A sentence takes the place | #1129 (batch/win-3d-5: a missing account or token refuses the schedule)
MOVING | schedule-deploy | If it does not work | The scheduled deploy did not | #1129 (batch/win-3d-5: a deploy that runs by itself stops with its own sentence)
MOVING | schedule-deploy | What happens at the time | The deploy runs whether Plantoir | #836 (a scheduled deploy's longer first run is being built; flagged, not described)
MOVING | site-address | What the name is made from | On Cloudflare Pages, a section | #915 (issue/915-a-new-address; ruling 209.6, used exactly)
MOVING | site-address | A new address for a new class | A section can be used | #915 #957 (issue/915-a-new-address; the roll-over page is batch 8's)

## Labels typed by hand, to become tokens (help/PENDING-IDS.md)

HAND-TYPED | deploy-tokens | Token | deployTokensTokenRow
HAND-TYPED | deploy-tokens | Add Token… (four places) | deployTokensAddToken
HAND-TYPED | deploy-tokens | Try Again | deployTokensTryAgain
HAND-TYPED | cloudflare | Add Token… | deployTokensAddToken
HAND-TYPED | cloudflare | Account | deployingPartAccountRow
HAND-TYPED | netlify | Add Token… | deployTokensAddToken
HAND-TYPED | netlify | Account | deployingPartAccountRow
HAND-TYPED | destinations | Account (four places) | deployingPartAccountRow

## Tokens whose label changes when batch/win-3d-5 merges (nothing to edit)

`deployTokensCheckAndSave` (Check and Save, then Save), `deployingPartAccountIDNotSetYet` (Not set yet, then Not set up), `plantoirSettingsCloudflareAccountID` (Cloudflare Account ID, then Account ID). The pages are written for the labels as they will be.

## Described, not named, until a ruling or an id

- The Account row's connected value ("Cloudflare, connected"): `deployingPartAccountConnected`.
- The button on the banner about a custom domain: `customAddressNotValidButton` (wording proposed, not ruled).
- The banners' own sentences (`deployTokens.deployGreyed.banners`), which are on the branch only and hold `{service}`.
