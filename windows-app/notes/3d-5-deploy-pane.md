# 3d-5: accounts and tokens in Settings, the greyed Deploy and its banners (#1129, #921 part 4), Windows

Written 2026-12-24 from 03:55; hard stop 07:55. Branch `batch/win-3d-5` from `batch/win-3d-4` with `batch/mac-3d-1-2` 69c3bb65c merged in. **WRITTEN, NOT BUILT**: nothing here has been parsed, compiled or run. No host was asked. How it works and why: documentation 12, "Deploy accounts: Settings only, a greyed Deploy and a banner".

## Where each part is

| Contract | File | Test |
|---|---|---|
| `--token saved`, `--accounts-from-settings`, `partWay` | `deploy.ps1`; `DeployCommand.cs`, `MultiDestinationDeployRunner.cs`, `FailureExplainer.cs` | `test_deploy_tokens.ps1`; `DeployAccountWordingContractTests` |
| states kept | `DeployTokenStates.cs` | `DeployTokenPanelTests` |
| the pane | `DeployTokenPanel.cs`, `DeployTokenRows.cs`, `DeployingSettingsPane.cs` | `DeployTokenPanelTests`; the window by the clerk |
| one rule, every way in | `DeployAccountNeed.cs`, `ScheduledDeploy.cs`, `AssistWorkspace.cs`, `SectionButtons.cs`, `SectionDetailView.xaml(.cs)`, `SidebarPane.xaml.cs` | `EveryWayToDeployRefusesWithTheOneText`, `HeadlessCloudflareDeployTests` |
| `accountRow`, `accountIDBox`, `customAddressNotValid` | `DeployAccountWording.cs`, `PublishingChoiceView.cs`, `DeployingSettings.cs` | `DeployAccountWordingContractTests` |

Microsoft's pages, read live 2026-12-24: Dialogs (one ContentDialog at a time; errors inline), InfoBar (stays until the condition is put right; closed and opened again for new words), Flyout, PasswordBox.

## The clerk's list, 3d-4 and 3d-5 together

1. Build x64, then `test_deploy_tokens.ps1` through `DeployTokenLauncherContractTests` (the first run in VM A passed 300 s; the limit is 600 s now, still not measured).
2. New classes: `DeployTokenPanelTests`, `DeployAccountWordingContractTests`, `DeployTokenWordingContractTests`, `DeployAccountNeedContractTests`.
3. Changed or touched: `PublishingDestinationsContractTests`, `HeadlessCloudflareDeployTests`, `MultiDestinationDeployRunnerTests`, `CloudflareAccountInSettingsTests`, `DeployFolderTests`, `ClassesDatedLaterAtDeployTests`, `ContractTests`, `RefusedEntryTests`, `AssistantReadsSettingsAtTheCallTests`, `QuestionDialogScanTests`, `DialogTitleScanTests`, `CopyGreysPreviewAndDeployTests`, `CourseRestoreGreysTests`, `UndoNothingStartsWhileUndoingTests`, `UndoSettingsStepTests`, `ActivityTrailWiringTests`, `NamedGapLedger`'s own; and 3d-4's list in its note.
4. Must-fail: `vm-tools/guest/3d-4-win-mustfail.json`, rows 1 to 36.
5. The window, on a machine with **no saved token** (`--state-dir` does not move Credential Manager): `PublishingDestinationsUiTests`, `SettingsUiTests`. With no token saved, Settings makes no web request.
6. By eye, light and dark: the token rows, the paste window with a refused token, the Remove question, the three banners, the ⓘ flyout, Narrator on the status line.
7. How long Deploy is grey while the store is asked (two launches of PowerShell). Not measured.
8. `verify-deploy.ps1` before the merge.

## Question for the owner (contract wording; not changed)

`deployTokens.reachability.rule` names only the Mac's old marker place. After "courses/<COURSE>/.merged_output/section<N>/.netlify_site.json (top-level id is the site)" add:

"; on Windows the old place is outside the working folder, %LOCALAPPDATA%\Plantoir\builds\<id>\<COURSE>\section<N>\.netlify_site.json, and is tried only while courses/<COURSE> is there, so what a removed course left behind stops no save"

`deploy.ps1` already does this. The one red case (2026-12-24) wrote the marker without its course's folder, which on the Mac the marker's own path makes; `test_deploy_tokens.ps1` now makes it.

## After the review (W1 to W9, 2026-12-24)

Fixed: a live marker beside an old one (W1); one launch of the launcher for each service the course uses, together, and a ring in Deploy from the press (W2); Remove shows it is under way and has the last word (W3); Remove looks before it says removed (W4); the banner test waits (W5); Return on Try Again (W6); an older night's record is passed over (W7); the paste window opens in its box (W9).

For the clerk by eye, besides the list above: the ring in Deploy, on its own and with a preview showing; the paste window opened by mouse and by keyboard (the caret is in the box, Tab reaches the links, and after a refused token it is in the box again). Measure on the physical PC how long a press of Deploy waits.

## Set aside (not built)

- **W8: PowerShell module logging would record the token.** Only where an administrator has turned that policy on, reasoned and not measured, and older than this piece: `New-Object ... AuthenticationHeaderValue('Bearer', $Token)` and `Invoke-RestMethod -Headers` in `Get-CloudflareAccountId` hand the token to a cmdlet as a parameter, which the policy writes to the event log. What would close it: `[System.Net.Http.Headers.AuthenticationHeaderValue]::new('Bearer', $Token)`, and the accounts lookup through `Invoke-TokenCheck`.

- A custom address that cannot be one, written by hand, is still built into the pages.
- A token in the old tokens file that Settings refuses still reads as saved to the store question.
- An outside assistant's deploy does not teach the app the token's end date.

## Words Help still has to change (#839)

As in `mac-app/notes/3d-deploy-accounts.md`; nothing more for Windows.

## Rulings 154 and 208 (2026-12-24), written, not built

- `sitesNotCheckedMessage` says a deploy with the new token would make a new website at a new address.
- The banner says "custom domain" and its button "Open Course Settings". It is worked out from the saved domain and the section's deploy record, so another deploy or a quit no longer takes it away; `SectionDeployRun` no longer remembers it.
- "Part of it may have been missed when it was copied." is gone; the Account ID and refused-token banners are one line each, with no blank line.
- The Account row is drawn label, i, value, Open Settings… at the far end, and Netlify has one too, with its own words, and the words for both services when a course uses both.
- For the clerk by eye: the row under each service, as the first destination and as one more; the i's pop-up is wrapped, not cut off.

## Ruling 209, packet P1 (2026-12-24), written, not built

- A token that cannot use the account has a state and a banner of its own (`TokenState.CannotUseAccount`, `Kind.TokenCannotUseAccount`); changing the stored Account ID ends it.
- It and a refusal are remembered across a quit, for Netlify too: `KeptTokenStates`, in `settings.json`. `Plantoir.Mcp` reads them.
- Several websites not checked have a title with their number.
- Classes: `DeployTokenPanelTests`, `DeployAccountNeedContractTests`, `DeployAccountWordingContractTests`, `DeployTokenWordingContractTests`, `HeadlessCloudflareDeployTests`, `UndoSettingsStepTests`, `CloudflareAccountInSettingsTests`. Must-fail rows 40 to 46.
