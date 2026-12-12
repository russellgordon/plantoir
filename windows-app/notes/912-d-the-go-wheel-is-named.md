# #912 D (Windows): the Go wheel's spoken name

## Base

`origin/day12/integration-7` at 7ef5a6525 (holds #912 C and the mac's pm-2, contract key `startOfYear.wording.wheel`). Branch `issue/912-D-the-go-wheel-is-named`.

## Built

- `StartOfYearWording.Wheel` = the contract's `startOfYear.wording.wheel`, with its `ByKey` entry (`Plantoir.Core/Assist/StartOfYear.cs`).
- `StartOfYearDialog.ShowThatGoIsWorking`: `AutomationProperties.SetName(wheel, StartOfYearWording.Wheel);`, and its comment corrected (the old "given no name, parked as a question" is answered).
- The ledger row `Owed(StartOfYearSheetWording, 912, V200, Reason912WheelName, "wheel")` and its reason constant taken out of `NamedGapLedger.cs`.
- The first wheel (pm round 1, "Same words" for the wheel shown while the sheet reads the section): Windows shows none. `OfferAsync` makes the plan (`PlanStartOfYear`) before the dialog is built, and the only `ProgressRing` in `StartOfYearDialog.cs` is Go's. Nothing built for it.

## Tests first, red

Commit 8845a37b6:
1. `StartOfYearTests.EverySentenceIsTheContracts`: red on the tests-first commit because the ledger row the mac's pm-2 added is gone and `ByKey` has no `wheel`.
2. `StartOfYearSheetTests.TheGoWheelIsNamedFromTheContract` (source read; this class is now a source-scan class): red, no `SetName` in `ShowThatGoIsWorking`.
3. `StartOfYearCloseUiTests.TheWheelWhileGoRunsIsSpokenAsTheContractSays` (UI, with C's `--start-of-year-go-holds-for-tests`): reads the wheel's `Name` by containment, since WinUI puts "Busy " in front. Red.

## Runs

VM A, after the full fetch. Tests-first 8845a37b6 built (unit and UI projects); StartOfYearTests+StartOfYearSheetTests 31 of 33, the two new reds as expected. At 8f15b38b3 one run of the class list (interrupted) showed `ARefusedCopyTests.WhileGoRunsTheSheetShowsAWheelInPlaceOfItsContent` red: its `Assert.DoesNotContain("SetName", helperBody)` pins the old parked state the ruling answers. Not changed (a test found wrong: hand back). The full class list and the UI case were not completed by the hard stop.

## Must-fail rows

`vm-tools/guest/912-d-mustfail.json`, two rows (R1 the `SetName` line removed; R2 the const's words changed by one letter). ASCII; each `old` occurs once at the head. Not run here; the clerk runs them.

## HIG

- Apple HIG, VoiceOver (live, 2026-12-12): "Provide alternative labels for all key interface elements." and "VoiceOver uses alternative labels (which aren't visible onscreen) to audibly describe your app's interface." The name is spoken only; nothing is drawn.
- Apple HIG, Progress indicators (live): "Avoid labeling a spinning progress indicator." "Because a spinner typically appears when people initiate a process, a label is usually unnecessary." Followed: no visible label.
- Microsoft Learn, Basic accessibility information (live): "Either use AutomationProperties.Name to provide a name, or use the captioning technique." Followed with `AutomationProperties.Name`.

## For documentation 12

The Get Ready sheet's Go wheel is named `startOfYear.wording.wheel` through `StartOfYearWording.Wheel`, as the Rename wheel is (Narrator says "Busy" first, ruled acceptable in 19b3); Windows has no read-the-section wheel.

## Set aside

none

## Parked

none

## Self-check

1. Tests-first commit built in VM A after the full fetch, before push. 2. The words appear only in `StartOfYear.cs` (grep). 3. `git diff --stat` on `contracts/` and `mac-app/` against the base: empty. 4. Must-fail rows ASCII, each `old` once (checked by script). 5. No edge case built; none found.
