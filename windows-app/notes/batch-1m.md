# Batch 1m: Windows tests (#931, #1120, #770 items 1 to 3)

- **#931.** `ScheduledPublishOutcomeTests.Run` started the deploy-later wrapper with no `PLANTOIR_TRAIL_DIR`; six lines a suite went into the real trail. It hands its own folder now, and `TestTrailRedirect` sets the variable for the whole test process. The other classes that start PowerShell hand a trail, move `LOCALAPPDATA`, or run a piece that writes none.
- **#1120.** The race was in the app: a look at a marker (`File.ReadAllText`) refuses its owner's delete while it is open. `ReadMarker` shares the delete. `LookingAtAMarkerNeverStopsItsOwnerTakingItAway` deletes inside a look, through the `MarkerIsOpen` seam (null in the app).
- **#770 item 1.** The window test closes the second window once it shows its courses. Window test owed on a VM; the cause is likely, not proven.
- **#770 item 2.** There never was a 5 s limit: the wait is ten minutes, and the build ENDED at 5 s with a refusal or a fault whose text was not kept. One way to that today, found by reading: the test named `preview.ps1` with no folder, and #828's look counts a build whose folder it cannot tell, so two suites on one PC refuse each other. Three tests now name the launcher by its whole path (`NoTestStartsALauncherByItsBareName`). #828 is two days younger than the failure, so this is not proven to be what was seen on 2026-11-11.
- **#770 item 3.** Already done on `dev`: the 5 s limit is a byte compare (`ASecondPassChangesNoByteAndWritesNoLine`).

## Seen on the PC, 2026-12-23

- Red at 9c235ea06 (tests only): the three new checks failed, 101 of 104 passed, and four new lines went into the PC's real trail.
- Green at d83517a2d: 580 of 580 in the 30 classes that start a launcher, a wrapper or PowerShell, or that this batch touches. The real trail was the same length and date before and after.
- #770 item 2, two test hosts at once: before, both failed in 2 s with "MPM2D section 1 is already being built"; after, both passed (49 s each).
- The UI test project builds; `AcceleratorUnderDialogUiTests` was not run.
- #894, on a clean build at d83517a2d (`bin` and `obj` of the app, Core and the tools server deleted first), in the Debug layout and the published one alike: `support\agent_guidance\skills` carries the eight shipped skills, no folder anywhere in either is named for a held skill, and `AgentGuidance.Write` into a new folder made exactly those eight under `.claude\skills` and `.agents\skills`, with neither root file naming a held one. The published `plantoir-mcp.exe`, asked over stdio, gave 43 tools and its instructions, none with a held word (`held.words`). `test_held_skills.py`: 7 of 7. The greeting tests (`OutsideGreetingContractTests`, `UnitPlansGreetingTests`) passed. Help's outline says 102 pages.
