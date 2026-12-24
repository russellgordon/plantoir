# #836: the first scheduled deploy after an update takes longer (Mac)

Started 06:12, 2026-12-24; hard stop 08:12. Base `origin/int/69-tenth-window` 6466fb53b.

## Premise
- `BuilderWarmUp`, `ScheduledRunFolderRefresh.bringUpToDate` and `scheduledRunGetsItsFolderReady` are as the brief says.
- Moved: `ready-for.txt` was written only by the app's own background run, so a preview or a deploy would not have ended the line. The launchers now write it (`note_the_builder_is_ready`, in the block the three share). `verify-deploy.sh` is owed, since `deploy.sh`, `preview.sh` and `setup.sh` changed.
- "The folder against this version" is, in the code, this Plantoir's recipe against the builder on this Mac: the run brings the folder's tools up to date before it starts, so the folder's own copy never decides.

## Rules followed
- HIG, Feedback (read 2026-12-24): status "in a passive way so that people can view it when they need it". Alerts: "Avoid using an alert merely to provide information."
- HIG, Progress indicators: "Prefer an activity indicator (spinner) to communicate the status of a background operation". The page also says "Avoid labeling a spinning progress indicator"; the ruled drawings have a sentence beside it, and the ruling wins.

## Wording that is mine
Only the time in "It took {time} longer...": "25 seconds" under a minute, whole minutes rounded down from there, nothing under ten seconds.

## Windows
Nothing to copy yet. First measure (B1w): on one VM, a scheduled deploy after the toolchain copy changed against the next one, three times each.
- Ten seconds or less: Windows says nothing. Make `firstScheduledDeployAfterAnUpdate.appliesOn` and the "get ready now pressed" entry's reason permanent, and close.
- More: add "windows" to both `appliesOn`, then build, from the contract: the decision over `cases` (Windows' `builder` fact is whether the folder's tools copy is up to date, so `gettingReadyByItself` may never occur); the eight `wording` strings; the line in SectionDetailView.xaml row 1 as InfoBars, with Get Ready Now and Try Again calling the tools copy that exists; `longer <seconds>` as the record's third line, read by ScheduledPublishOutcome; the sentence added to the succeeded readout and not to the toast; the trail event.
- Red on Windows until then: none expected. Both new entries are `appliesOn: ["mac"]`, and `ContractTests` skips a trail event that does not name Windows. Not run on Windows.

## After the review (NOT CLEAN at e828abdd9)
- H1: a run at work is read from its publish lease (line 7, `scheduled`), not its job's file.
- L1: `deploy.sh` also records the builder when the workspace was already there, after asking for it by name.
- Windows, if B1w says to build: its run must write line 7 on its publish lease and its reader take it (`bodyCases` with `expect.scheduled`; `ReadBody` already ignores the extra line).

## Set aside
- First install, never updated: offline, a deploy set without ever previewing. The line would say "because Plantoir was updated", which is not so.
- The website builder removed by hand (Colima reset) after it was recorded: the line does not appear, and the deploy takes longer unannounced.
- An older folder's launcher run at the command line records its older builder's name: a later launch may show the line until the background run finds the builder there.
