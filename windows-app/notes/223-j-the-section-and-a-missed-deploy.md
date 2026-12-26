# Schedule a deploy names its section, and a missed deploy is said one way (rulings 223.15 and 223.16, packet 223-J), 2026-12-24

Written, not built. On 222-D's branch, `issue/554-schedule-a-deploy-in-rows` (#1179), with tree fifteen merged in: Course Settings' caption had been reworded there (#1001) since the branch was cut. **The branch still waits for the rehearsal and the trial on a PC** (`222-d-schedule-a-deploy-in-rows.md`): none of these words is used until a deploy missed by a PC that was switched off has been seen to run.

## Premise check

Every place was found again. The title and the four places were as the work file says. One test the packet does not name also held the old sentence: `ClubWordsTests.AScheduledDeploysPlanIsInTheCoursesWord`.

## What changed

- **The title** is `ScheduledDeploy.DialogTitle`: "Schedule a deploy of ICS3U Section 1". Contract: `dialogRowsOnWindows.title`. Narrator reads it for the facts as well.
- **The assistant's plan:** `WhenAsleepAtThatTime` says ruling 223.16's words, with the course's own lateness. It names no class now, so a club's is the same and it takes no noun. `CouldBeWellAfterTheClass` stays, for the contract check alone; the Mac still says it.
- **Course Settings:** contract key `settingCaptionOnWindows`. `settingCaption` is the Mac's alone, and unchanged.
- **Help,** the Windows part only: the two ruled sentences; step 4 no longer says that the words under the time name the section; "On a PC, the dialog says three things:" is "On a PC:", since the dialog now has six rows and these three facts are not its words.
- Help calls the dialog "Schedule a deploy", which is the start of its title (`ScheduledDeploy.DialogName`).

## The review's lows

- L1: a fact's label wraps, and is at most 200 epx wide. This is every question with facts; at the ordinary text size no label is that long (by estimate).
- L2: if the facts have given all they can and the dialog is still too tall, the whole of it scrolls.
- L3: the window tests now fail if the window was not made small (`WindowMinimumUiTests.IsAtItsSmallest`).
- L4: the test counts what is put in the dialog, so a paragraph made by a helper is seen.
- L5: the comment is reflowed.
- The confirmation's R5 (row 11 names a test sure to fail), R1 (a run before the shutdown is not valid) and R4 (`pc-awake.sh status` before the PC trial) are done. R2 and R3 stand: both fail safely.

## For the clerk

- Classes: ScheduledDeployTests, LongerScheduledDeployTests, SharedRuleContractTests, ScheduledDeployLatenessSettingTests, AssistantReadsSettingsAtTheCallTests, ClubWordsTests, ContractTests, QuestionDialogScanTests, DialogTitleScanTests, SameWordsAsTheMacTests, MachineWordContractTests, and those 222-D's note lists.
- Window classes: DialogsAtTheSmallestWindowUiTests, MenuBarReachUiTests, ScheduledDeployLatenessUiTests, PublishingDestinationsUiTests, WindowMinimumUiTests.
- Rows: `vm-tools/guest/223-j-mustfail.json` (1 to 8; 8 is a window test) and `222-d-mustfail.json` (rows 5 and 11 changed).
- Look once at the dialog at 200% text in the smallest window: labels wrap, no value is squeezed to a word a line, the end can be scrolled to.

## The Mac

Nothing to copy: its sheet, plan and caption keep their words. By reading, no Mac test goes red. No Mac test was run.

## For the owner

- Two more sentences still say "wakes". Help, for both computers: "If the PC wakes later than that, Plantoir cancels the deploy…". The website's Deploying page, for both: "If it was asleep, the deploy runs when it wakes". He ruled on four places and these are not among them. Proposed for Help on a PC: "If more time than that has passed, Plantoir cancels the deploy, leaves the website as it was, and tells you so."
