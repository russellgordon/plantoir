# 3d-1 and 3d-2: deploy accounts in Settings only (#1129, #923 to #926), Mac and contract

Started 02:43 on 2026-12-24, hard stop 06:43. Branch `batch/mac-3d-1-2` from `origin/int/67-eighth-window` 23f410987. Built from the brief `2026-12-23-pm-brief-3d.md` and the accepted drawings.

## Where the tree had moved from the brief
- `placeSection`, the three-button question sheet (`FactsQuestion.otherAction`) and the one mark (`RefusedEntry`, #1154) were already there. The mark's timing (at once, or on leaving the box) is 3d-3's.
- The app folder is `mac-app/QuartzTeachers`; line numbers in `deploy.sh` were a few off, every name held.
- `deployWithoutAnAccountID` and `wizardAccountID` in `app-rules.json` are untouched: 3d-3 takes them away with the alert.

## Decisions
- **One button.** The window's button is Save for a first token and for a change (`changeConfirm`). The accepted sentence ends "then choose Save again", which would be untrue beside "Check and Save".
- The paste stays in the box after Save, hidden, or "Save again" would have nothing to send.
- `answerShape.unchecked` is new: `sitesNotChecked` named no website, and #925's sheet needs them.
- `tokenCannotUseAccount` does not grey Deploy: no accepted banner says it.
- `problemSitesNotChecked` is gone: its question replaced it.
- T6 (#923): no trail line is written for a refusal at a deploy's paste.
- The question sheets stand over the Add Token window, as the alert they replace did. HIG, Sheets, read live 2026-12-24: "Display only one sheet at a time from the main interface." The window has to stay, because Try Again shows its progress there. HIG, Alerts: "Always place the default button on the trailing side of a row"; "up to three buttons".
- HIG, Text fields: "Always use a secure text field when your app asks for sensitive data."
- `DeployAccountNeed` is the rule for 3d-3. Nothing calls it yet; its cases are pinned.

## Not in this piece (3d-3)
The Account row, the greyed Deploy and its banners in the section, the end of "Cannot Deploy Yet", the timing of the invalid mark, and the custom address.

## Words Help still has to change (#839; not changed here)
`help/pages/deploy-tokens.md` lines 31, 47 and 80, `deploy-failed.md` line 69, `cloudflare.md` line 30: each says a deploy asks for a token, or "Not connected".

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

Ledger: the two new `machine.usedIn` rows (`deployTimeRefusals.lines.couldNotSave[1]`, `words.problemUnheard`) belong under `Reason921` with `problemCouldNotSave`.

Red on Windows until then: `MachineWordContractTests.EverySentenceTheContractWritesWithTheMachineIsSaidFilled` (two new `usedIn` rows, not in the ledger). Found by reading; nothing on Windows was run. No other Windows test reads `deployTokens`.

## Tests and what is owed
Green here: `test_deploy_tokens.py` (25; red on the old launcher), its neighbours, Help's Python tests, and the Mac classes DeployTokenTests, DeployAccountNeedTests, RefusedEntryTests, PlaceholderFieldNamesTests, AccessibilityNamesTests, ContractTextShapeTests, PublishingDestinationsTests, SharedRulesContractTests, AlertKeysTests. The five rows of `3d-deploy-accounts-mustfail.json` were broken together once and the five named tests failed. Owed: `verify-deploy.sh`; the pane looked at in light and dark (not done: opening it asks Netlify and Cloudflare about the tokens in this Mac's real keychain).
