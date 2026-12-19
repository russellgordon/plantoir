# #1071 D6b (Windows): a scheduled deploy's folder legs and its build are in its step

Started 22:31 (hard stop 00:11); stopped by the director for quota and resumed 23:39 (hard stop 00:59). Base D6a2's head 20598d57e. VM A (`wd6b`).

## Riding from the review of D6a and D6a2
- M1: `TaskScheduling.WriteWrapperScript` builds each leg's command line with `ScriptRunner.QuotedArgument` (#749's rule), so a folder saved as `E:\` or `C:\Sites\pub one\` reaches deploy.ps1 exactly as saved. Tests first ddbc94c25 (`ScheduledWrapperRunTests.AFolderLegsPathReachesTheLauncherAsItWasSaved`, three rows: trailing backslash, space, both; red on the two with a trailing backslash), fix 18c63776a.
- L1: `PublishAndLauncherContractTests.TheTwoRulesThatAreNotOutcomesAreAnsweredByTests` answers "overnight records the same way" with `UndoScheduledDeployRunStepTests.ARunsLegsAreOneDeployStepWithTheStamp` (4b2c9088e).
- L3: `ScheduledRunLegs.Read` drops a leg's replaced line when the host it names is not the job's destination type; the step then says so as for a leg with no line (`reading what the deploy replaced`). Only the host is checked: the job's destinations (`DeploysTo`) carry no Netlify site or Cloudflare project to check the line's site against. Landed with D6b's commit group.
- L2: `AFolderLegIsNotRecordedAndTheTrailSaysSo`.

## What landed (D6b)
- The run (`ScheduledRun.Execute`) makes each folder leg's kept place (`ScheduledRunLegs.NewKeptPlaces`, `UndoDeployRecord.NewKeptPlace`) and a report file beside the wrapper (`NewReportPathFor`, never in the course, not named `.preflight-changes-` so no builds-folder sweep of another process touches it), and passes both to `WriteWrapperScript`.
- The wrapper: `--keep-replaced-in` on the folder leg only (both its captured and plain lines); `--report-preflight-changes <file>` on both build lines; the build's `PLANTOIR_PREFLIGHT_CHANGES:` line handed over in the `.legs` file as `report<TAB>line`. No new write of its own.
- `ScheduledRunLegs.RecordAndRemove`: legs carry `KeptPlace` and `FolderDestination` (`DeployedFolderOffer.SectionFolder`, as the Deploy button's); the report is read once and checked against its line's SHA-256, then handed to the report overload of `UndoDeployRecord.RecordTheDeploysStep` (planned last); no leg succeeded: every kept place removed; the report file removed whatever happened.
- Wrapper text pinned by tests: `UndoScheduledDeployRunStepTests`, `ScheduledDeployReusesTheLastBuildTests` (text), `PublishAndLauncherContractTests.EveryFlagTheScheduledWrapperPassesIsOneTheLauncherAccepts` (now given a kept place and a report file, so the two new flags are checked against the launchers). Others updated for the new parameters only.
- Writer scan: `ScheduledRunLegs.cs` 1 to 2 (the report file's removal); `ScheduledRun.cs` and `TaskScheduling.cs` unchanged.
- No ledger row held the scheduled folder leg or build.

## Tests first
a501806c4 (plumbing, behaviour off): 8 of 21 red in `UndoScheduledDeployRunStepTests`: the six new D6b tests, and two D6a2 tests that failed only because the stand-in host check of that commit threw on a missing line. Head: 21 of 21.

## Set aside
- The run killed after a folder leg and before its step: an unnamed `deploy-` folder stays (the leg's `PLANTOIR_DEPLOY_REPLACED:` line with no step after it); the Round 39 number 5 piece's.
- A kept folder that cannot be removed: "removing a deploy's kept folder" … "The folder is left as it was.".
