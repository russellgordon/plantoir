# #1019, S1: a question carries its name (Mac scripts)

- One line, `PLANTOIR_QUESTION: <id> <json>`, before every question a script asks when the app runs it. Rows: `contracts/app-rules.json` → `scriptQuestions` (14).
- **Stops with exit 3, never waits:** `courseCodeZero`, `settingsToken`, `noBackup` (and Windows' `sectionNotListed`).
- **Named, then still asked:** the nine questions the app has a sheet for today, and New Course's. Stopping them now would break a first deploy, a first shared plan and every New Course until S4, S5, S6, M4 and M5 pass the answers in; each of those moves its row to `nobody`. An address already taken (`siteNameConflict`) and the plans' lists keep waiting for good: ruled 2026-11-27 and #709.
- `ScriptRunner`'s guess is untouched until M1. No sentence was added. A course whose code ends in a zero now stops where "Input required" (with no box) used to open: its words are M1's question to the owner, and S3 (B4b) stops asking it when that course's folder exists.
- `--accounts-from-settings` still stops first, exit 1, its own two lines (`deployTokens.partWay`).

## Windows owes (S2)
1. `LauncherEnvironment`: `PLANTOIR_RUN_BY_APP` = `1` on every script it starts.
2. `deploy.ps1`, `preview.ps1`, `setup.ps1`: a `name_the_question` of their own, called in `Assert-CanAsk` with the id and facts, before every `Read-Host` (each second try included); exit 3 for a `nobody` row without `-NonInteractive` too. Ids: `courseCodeZero`, `sectionNotListed`, `netlifyToken`, `cloudflareToken`, `cloudflareAccountID`, `noBackup`.
3. The shared Python needs nothing: it prints the lines as soon as the variable is set.
4. Tests: the variable against the contract; each `.ps1` question named by a row that lists that script.

## Owed
`verify-deploy.sh` (all three launchers and `deploy.py` changed) and `win-precheck` (shared Python and the contract changed). Must-fail rows: `1019-a-question-carries-its-name-mustfail.json`.
