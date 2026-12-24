**When an update of Plantoir itself added ten seconds or more to a scheduled deploy, the section's notice says so afterwards, with a time no longer than was measured; for any other reason, or when Plantoir cannot tell, it says today's words.**

# #836 on Windows: the sentence afterwards (ruling 218.5)

Started 10:20 on 2026-12-24. Branch `issue/836-after-update-win` from `origin/int/74-fifteenth-window` (3f7350714). WRITTEN, NOT BUILT: nothing was compiled or run.

## Premise check

- **The record's third line is taken.** Windows' record is kind, places, course, section; the time is its fifth. The contract now says both.
- **Only one trail reason** said "Windows is measured first" (`get ready now pressed`), not two.
- **The 27 files** are, by reading, the compiled Python every build leaves in `.toolchain\scripts\__pycache__`, which the next copy removes: 13,095 files were compared, all there were, and 27 more changed. Not listed on disk. Each removal costs the next build a compile; reported, not changed.
- **The copy's own seconds cannot be used.** The comparing alone took about 9 s on every run, so an update that added 1 s would have passed ten. Only the work past the comparing is timed.
- No installer line is needed: the folder's index already says what the last copy put there.

## Built

- `ToolchainMirror.MirrorPass`: `AnUpdateChangedATool` (manifest against index, file by file) and `Working`; `CopyResult.SecondsForAnUpdate`, carried by `ToolchainReadiness.Status`.
- `ScheduledRun` step 5a takes it; after the wrapper, `ScheduledPublishOutcome.AddSecondsLonger` adds the line, keeping the record's date.
- `LongerScheduledDeploy.cs` (the words, the rounding); `ScheduledPublishOutcome.NoticeMessage`, used by `SectionDetailView` only. The notification keeps `Sentence`.

## Rules followed (read live, 2026-12-24)

- Windows, InfoBar: "Success: A long-running and/or background task has completed." The bar, its colour and its title are unchanged.
- HIG, Writing: "Check each word to be sure it needs to be there. If you can use fewer words, do so."

## Set aside (not built)

- A folder with no index (tools last copied by a Plantoir older than the index, or the index lost): nothing is said.
- A section open on screen as the deploy ends: the sentence joins the notice a moment later, and a screen reader may not read the addition.
- The `.toolchain` folder deleted by hand before the first run after an update: the time counts putting back every file.
- A notice dismissed in the very instant the time is added could come back once.

## Owed: a clerk's run

App build (`Plantoir`, x64), then `LongerScheduledDeployTests`, `ToolchainFingerprintTests`, `ToolchainReadinessTests`, `ScheduledRunTests`, `ScheduledPublishOutcomeTests`, `ScheduledRunAnnouncementTests`, `ScheduledPublishWatcherTests`, `ScheduledWrapperRunTests`, `CourseFolderNotOpenedTests`, `DeployWhileItsSectionDeploysTests`, `ContractTests`, `UndoWriterScanTests`, `NamedGapLedgerTests`. Must-fail rows: `vm-tools/guest/836-win-mustfail.json`. On a Mac: `LongerScheduledDeployTests`.

**A real run** (`vm-tools/guest/836-win-measure.ps1`'s faithful state, deploying to a folder): the first scheduled deploy after an update leaves a record whose fifth line is `longer N`, with N at or below the extra measured (about 13 on that VM), and the section's notice ends with the sentence; the next run's record has four lines and today's words, though files changed again. Also list the files the ordinary copy removes, to settle the 27.
