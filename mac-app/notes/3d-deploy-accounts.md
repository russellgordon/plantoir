# 3d-1 and 3d-2: deploy accounts in Settings only (#1129, #923 to #926), Mac and contract

Started 02:43 on 2026-12-24, hard stop 06:43. Branch `batch/mac-3d-1-2` from `origin/int/67-eighth-window` 23f410987. Built from the brief `2026-12-23-pm-brief-3d.md` and the accepted drawings.

## Where the tree had moved from the brief
- `placeSection`, the three-button question sheet (`FactsQuestion.otherAction`) and the one mark (`RefusedEntry`, #1154) were already there. The mark's timing (at once, or on leaving the box) is 3d-3's.
- The app folder is `mac-app/QuartzTeachers`; line numbers in `deploy.sh` were a few off, every name held.

## Decisions
- **One button.** The window's button is Save for a first token and for a change (`changeConfirm`). The accepted sentence ends "then choose Save again", which would be untrue beside "Check and Save".
- The paste stays in the box after Save, hidden, or "Save again" would have nothing to send.
- `answerShape.unchecked` is new: `sitesNotChecked` named no website, and #925's sheet needs them.
- `tokenCannotUseAccount` greys Deploy with a banner of its own since ruling 209 (at first it did not: no accepted banner said it).
- `problemSitesNotChecked` is gone: its question replaced it.
- T6 (#923): no trail line is written for a refusal at a deploy's paste.
- HIG, Sheets, read live 2026-12-24, whole: "Display only one sheet at a time from the main interface. … If something people do within a sheet results in another sheet appearing, close the first sheet before displaying the new one. If necessary, you can display the first sheet again after people dismiss the second one." So a question about the class websites takes the paste box's place in the one sheet, and the box comes back with what was pasted (review LOW 3). HIG, Alerts: "Always place the default button on the trailing side of a row"; "up to three buttons".
- HIG, Text fields: "Always use a secure text field when your app asks for sensitive data."

## 3d-3: Course Settings, Deploy and the banners (03:01 on 2026-12-24, hard stop 07:01)
- **Where the tree had moved.** `SectionDetailView.swift` is about 450 lines shorter than the brief's numbers (alert 1121, rule 1422, `whatADeployUses` 2457). The custom address box already keeps what was typed and is marked at the right moment (#595, #1154), so only the Account ID box's timing was left. A folder that cannot be used already greyed Deploy.
- **Known without the network:** `deploy.sh --token saved` (new) asks the store alone. `DeployTokenStates` keeps the answer in memory, read when a folder opens and before and after each deploy; the Settings pane hands over its own answers.
- **No question part-way:** `--accounts-from-settings` (new), so a token refused while a deploy runs stops it with "Plantoir needs your Netlify token to deploy. Add it in Settings." instead of opening the paste window. 3d-1 had taken this as done; it was not.
- **"Cannot Deploy Yet" stays for:** a deploy folder not chosen or gone, settings that cannot be read, a course kept for reference, one being copied, renamed or restored, and one busy in another program.
- `deployWithoutAnAccountID`, `wizardAccountID` and `accountIDCanWait` are out of `app-rules.json`. Neither Create nor Save is held back by an account.
- The row, with an ID and a token not yet known: no value, because neither accepted value would be true.
- HIG, Popovers, read live: "a popover generally closes when people click or tap outside its bounds"; "If you need to warn people, use an alert instead": the ⓘ only explains.

**Set aside.** (1) A custom address that cannot be one, written by hand or by an older Plantoir: the banner says so, but `build_site.py` still bakes it into the pages as R43-65 says it should not. (2) Settings refuses the old tokens file's token ("None yet") and the store question then says it is there: Deploy is not greyed and the deploy stops with its sentence. (3) Built since, ruling 209: a refusal learned in Settings is remembered across a quit, in the app's own preferences. (4) The Save notice about a deploy set for later names a missing Account ID, not a missing token: no clause was accepted for it.

## Words Help still has to change (#839; not changed here)
`help/pages/deploy-tokens.md` lines 31, 47 and 80, `deploy-failed.md` line 69, `cloudflare.md` lines 30 and 85 (an alert for a missing Account ID), `deploy.md` line 80 (the same), `destinations.md` line 41 (the ID in Course Settings): each says a deploy asks for a token, or "Not connected". Also `netlify.md` line 62 ("the token, then your surname, then the name"), with that page's steps 2 and 3, which it follows.

## What Windows must write (3d-4, 3d-5)
Contract: `shared-rules.json` > `deployTokens` unless named.

| Contract row | Windows file and function | Test to write |
|---|---|---|
| `answerShape.unchecked`; `reachability.cases` (20), three with `oldTokensFile` | `deploy.ps1`: `--token status` and `save`; the old `tokens.json` read when the store is empty, refused meaning `notSaved` | `DeployTokenLauncherContractTests` (the #921 class) runs every case |
| `reachability.deployCases` (14), `says`, `storeRefuses` | `deploy.ps1`: `Test-TokenValid` and `Test-CloudflareToken` answer through `Get-TokenCheckAnswer` (accepted, refused, unheard); both pastes and the `tokens.json` move | the same class, with the stand-in web calls |
| `deployTimeRefusals.lines.tokenNotChecked`, `.couldNotSave` ({machine} is PC) | `deploy.ps1`, the twin of `say_token_not_saved` | every line word for word |
| `endDate.marker.cases` "cleared" | `deploy.ps1` prints it when it clears a refused Cloudflare token; the app forgets the kept date, no trail line | the marker cases |
| `words` (new keys from `addButton` to `tryAgainButton`), `placeholders.passwordStore.windows` | `Core/Models/DeployTokenWording.cs` (new, #921) | key by key |
| `shownFor.cases` (38) | the same file: status line, sheet line, question | every case |
| `deployGreyed` (6 banners, 18 cases) | `Core/Models/DeployAccountNeed.cs` (new), beside `PublishingDestinations.cs` | every case and banner |
| `trail.lines.changedUnchecked` | the pane's model (#921) | the trail lines |
| the pane: Cloudflare first, "None yet" and Add Token…, dots, no footer sentence; Remove, unreachable and not-checked questions as rows | `Views/DeployingSettingsPane.cs`, `Views/CredentialRequestPanel.cs` | the pane's UI class; then `help/controls.json` `windows` entries |

### For 3d-5, from 3d-3 and the review

| Contract row | Windows file and function | Test to write |
|---|---|---|
| `launcherMode` "saved"; `answerShape.answer` "notChecked"; status gives no line when the store did not answer | `deploy.ps1`: `Invoke-TokenCheck`, a read of Credential Manager that takes no secret | the token-mode class: nothing saved, saved, store silent, old file |
| `partWay` (flag, two lines) | `deploy.ps1`: before both pastes and the Account ID; the app's deploy arguments; `FailureExplainer.cs` | both services, token missing and token refused; nothing is asked |
| `deployGreyed.rule`: states kept | `Core/Models/DeployTokenStates.cs` (new) | what each answer leaves known |
| the one rule at every way in | `SectionDetailView.xaml.cs` (Deploy greyed, banner; the refusal dialog goes for an account), the schedule dialog, `AssistWorkspace.cs` near 1657, `ScheduledDeploy` | one test that all four say the same text |
| `accountRow` (7 cases, words) | `Views/PublishingChoiceView.cs`; `DeployingSettings.ShownWhenEmpty` goes | every case; `NewCourseDialog.cs` shows no account |
| `accountIDBox.markedCases` (7) | `Views/DeployingSettingsPane.cs` | every case |
| `customAddressNotValid` | the section's banner, after a deploy | the words; which addresses |
| `app-rules.json` > `publishingDestinations` without its two account blocks and `accountIDCanWait` | `PublishingDestinations.cs`, `NewCourseDialog.cs`, `AssistWorkspace.cs` | red until rewritten: `PublishingDestinationsContractTests`, `HeadlessCloudflareDeployTests`, `PublishingDestinationsUiTests` |
| `reachability.deployCases` 14 → 21 (`bothForms`, `oldFileKeepsIt`) | `deploy.ps1`: one read of the old file (`Read-LegacyTokenXor`, then `Read-LegacyTokenPlain`), one three-way answer; removal takes both forms | the cases |
| `placeholders.apps`: Use the New Token is plain, not red; `problemSitesNotChecked` is gone | `CredentialRequestPanel.cs` | the question's buttons |

**The one sentence that is parked** (review H1) is `deployTokens.words.sitesNotCheckedMessage` and nowhere else in the contract; on the Mac, `DeployTokenWording.sitesNotCheckedMessage`. Change those two together.

**For Windows, from the second review:** the token store is asked before the last wait for an Undo, never between the "is it free?" checks and claiming the course; the kept settings are decoded once per change, not at a redraw.

Ledger: the two new `machine.usedIn` rows (`deployTimeRefusals.lines.couldNotSave[1]`, `words.problemUnheard`) belong under `Reason921` with `problemCouldNotSave`.

Red on Windows until then: `MachineWordContractTests.EverySentenceTheContractWritesWithTheMachineIsSaidFilled` (two new `usedIn` rows, not in the ledger). Found by reading; nothing on Windows was run. No other Windows test reads `deployTokens`.

## Tests and what is owed
Green: `test_deploy_tokens.py` (30), `test_deploy_sh_questions.py`, `test_deploy_non_interactive.py`, `test_deploy_token_refusal.py`; Help's `test_tokens.py`; the Mac classes of 3d-1 and 3d-2, and PublishingDestinationsTests, CloudflareDeployTests, CloudflareAccountInSettingsTests, DeployFolderTests, MultiDestinationDeployRunnerTests, ScheduledDeployTests, ScheduledDeployAsSetNowTests, SharedRulesContractTests, ActsUseTheSavedSettingsTests, SectionRunsTests, AppRulesContractTests, ReferenceRefusalTests, LeaseWatcherTests, FailureExplainerTests, AdditionalDeployTargetsTests, ActivityTrailWiringTests. The new launcher tests were seen red on the launcher before the review's fixes (8 failures).

Owed: `verify-deploy.sh`; the Settings pane looked at (opening it asks Netlify and Cloudflare about this Mac's real tokens). The banners and the Account row were drawn off screen, in light; the row in dark too.

**Rulings 154 and 208 (2026-12-24).** The custom domain banner says "custom domain" and "Open Course Settings", and is worked out from the saved domain and the section's deploy record, so it stays until the domain is corrected or removed (another deploy took it away before, and so did a quit). The Account ID and refused-token banners are one line each. The Account row is label, info button, value, Open Settings… at the far end, and Netlify has one, with `explanationBoth` for a course on both. `sitesNotCheckedMessage` no longer promises that a deploy would stop.
