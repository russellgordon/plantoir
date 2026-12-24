# 3d-4: `deploy.ps1 --token`, and the token rules as data (#921 parts 1, 2, 3, 5; #923; #926 item 3; #924's table)

Written 2026-12-24 from 03:07; hard stop 06:27. Branch `batch/win-3d-4` from `batch/mac-3d-1-2` 1dac725fa. **WRITTEN, NOT BUILT**: no Windows machine, no PowerShell and no .NET here, so nothing below has been parsed, compiled or run. No host was asked.

## Where each part is

- Part 1, the mode: `deploy.ps1`, everything between "Deploy tokens" and `# <<< TOKEN MODE DISPATCH <<<`, above the course's own arguments. The token comes in on standard input (UTF-8) or at a hidden question; it is never an argument, never printed. An unknown argument is refused without being repeated, in case it is a token (the Mac repeats it).
- Part 2, a deploy's own paste: the paste rule, three answers instead of two, the section's own website tried before saving, `couldNotSave` said.
- Part 3, the end date: `PLANTOIR_TOKEN_ENDS:`, kept in `AppSettings.CloudflareTokenEndsOn` by a deploy in the app and by a scheduled one (`DeployTokenEndReport`).
- Part 5, the rules as data: `DeployTokenAnswer.cs`, `DeployTokenWording.cs` (every word, `shownFor`), `DeployAccountNeed.cs` (what greys Deploy), `FailureExplainer.TokenNotSavedMarker`.
- #923, #926 item 3: the old tokens file, in both its shapes, is judged by the same three answers; not heard keeps the file and stops. Remove takes both shapes out of it.

## For the clerk

New classes: `DeployTokenLauncherContractTests` (runs `windows-app/test_deploy_tokens.ps1`, about 75 launches of a copy of `deploy.ps1`; its 300 s limit is a guess, not measured), `DeployTokenWordingContractTests`, `DeployAccountNeedContractTests`.

Then: `LauncherRulesContractTests`, `ContractTests`, `ParsingTests`' classes, `MachineWordContractTests`, `PublishAndLauncherContractTests`, `LauncherLeaseTests`, `NetlifyTokenStepTests`, `DeployTakesOnePageTests`, `PublishedPagesRecordTests`, `BuildMachineLinesTests`, `ScheduledWrapperRunTests`, `ScheduledHealthFindingsTests`, `TaskSchedulingTests`, `UndoSettingsStepTests`, `CloudflareAccountInSettingsTests`, `ActivityTrailWiringTests`, `PythonToolchainTests`.

Must-fail rows: `vm-tools/guest/3d-4-win-mustfail.json`, not run. `verify-deploy.ps1` was not run and is owed before the merge.

## Contract changes wanted (none made)

1. `deployTokens.reachability.rule` names only the Mac's old marker place. Add: "On Windows the old place is `%LOCALAPPDATA%\Plantoir\builds\<id>\<COURSE>\section<N>\.netlify_site.json`, where deploy.py reads it (`file-formats.json` → `firstDeployMarkers`)."
2. `deployTokens.placeholders.apps` says Use the New Token is "drawn as destructive"; that is being corrected on the Mac, and nothing is drawn here.

The Mac branch moved to 8e27e2286 (3d-3) while this was written. **Not here, owed by 3d-5**, from that contract: `--token saved` with the answer `notChecked`, `--accounts-from-settings` with `partWay`'s two lines, `accountRow`, `accountIDBox`, `customAddressNotValid`. `DeployAccountNeed.StateFrom` needs `notChecked` with the first.

## Set aside (not built)

- A deploy an outside assistant starts (`plantoir-mcp`) does not teach the app the end date: a second program would be writing the app's settings file. The next check or deploy in the app does.
- A Cloudflare token Cloudflare calls expired or turned off, pasted at a deploy in a terminal, is saved, as on the Mac.
- An old tokens file that is not valid JSON.
- `deployCases`' unit-plans row is skipped by name: `deploy.ps1` shares no unit plans.

Half done: Windows' launcher and rules. Owed by Windows: 3d-5, the interface. The Mac owes nothing for this piece.
