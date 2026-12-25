# #1019, S2: a question carries its name (Windows launchers)

Written by reading on 2026-12-24: NOT BUILT, no PowerShell run. The Windows copy of `mac-app/notes/1019-a-question-carries-its-name.md`; merges with it, and not before B4b.

- `LauncherEnvironment` hands every script `PLANTOIR_RUN_BY_APP=1` (the scheduled deploy's wrapper too).
- `Write-QuestionName`, one function word for word in `deploy.ps1`, `preview.ps1` and `setup.ps1`; `Assert-CanAsk` takes the question's id first and its facts last.
- **Stops with exit 3:** `courseCodeZero`, `settingsToken`, `noBackup`, and `sectionNotListed`, which only `preview.ps1` asks and the contract gives to `nobody`.
- **Named, then still asked:** the two tokens, the Account ID, a unit plan's username and password.
- Contract: `settingsToken`, `unitPlanUsername` and `unitPlanPassword` now list `deploy.ps1`, which asks all three. The Mac has nothing to copy.
- `Read-PlanCredential` calls its early guard only under `--non-interactive`: the question is named once, directly above it, rather than twice.
- The shared Python inherits the variable; nothing to change there.

## Owed
- Build, then `ScriptQuestionsContractTests`, `LauncherEnvironmentTests`, `PublishAndLauncherContractTests`, `PlanShareLauncherTests`, `LauncherRulesContractTests`, `DeployTokenLauncherContractTests`, `LauncherLeaseTests`, `ScheduledWrapperRunTests`, `ScheduledPublishOutcomeTests`, `PythonToolchainTests`.
- `windows-app/test_deploy_tokens.ps1` and `windows-app/test_launcher_rules.ps1`.
- The 9 rows of `1019-a-question-carries-its-name-mustfail.json`.
- `win-precheck` and `verify-deploy.ps1` (all three launchers changed).
