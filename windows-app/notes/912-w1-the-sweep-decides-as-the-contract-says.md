# #912 W1 (Windows): the sweep decides as the contract says

## Base

`origin/issue/785b-7-windows-no-backup-shows-a-size` at bd8c5bfbe, which is not in `origin/dev`; `origin/dev` 6b50bb2fd merged in first (merge commit 4ad314992). Tests-first commit bec00a5e7; product commit after it.

## Mac files copied

- `mac-app/QuartzTeachers/Models/SharedMedia/SharedMediaSweepRule.swift` 1 to 422 (types, constants 181 to 210, `decide` 214, `moment` 312, `firstSight` 333, `holdIsHonoured` 351, `honouredFrom` 382, `isYounger` 405, `keepingEverything` 411) into `Plantoir.Core/SharedMedia/SharedMediaSweepRule.cs`.
- `mac-app/QuartzTeachers/Models/SharedMedia/SharedMediaList.swift` 297 to 345 (`SharedMediaHold`'s fields only) into `Plantoir.Core/SharedMedia/SharedMediaHold.cs`. Reading and writing it are W2's.
- `mac-app/Tests/QuartzTeachersTests/SharedMediaContractTests.swift` 100 to 210 and the helpers 757 to 900 (`sharedMedia`, `checksum`, `entryPath`, `checksums`, `inputs(of:now:)`) into `Plantoir.Tests/SharedMediaSweepRuleContractTests.cs`.

## Where C# differs

- Moments: `DateTimeOffset` in UTC; ages added as `AddSeconds(-hours * 3600)`, as the mac's `addingTimeInterval`; the periods are `TimeSpan` constants.
- Ordering: `EntriesToDelete`, `ListFilesToRemove`, `LeftoversToRemove` sorted with `StringComparer.Ordinal` (the mac's `sort()`; every name in them is ASCII, so the orders agree).
- Comparison: checksums, entry paths and list names in ordinal sets and dictionaries; never culture-aware.
- `KeptEverything` is a record of a reason enum and the name it carries (the mac's enum with associated values).
- The runner takes one `[Theory]` row per case by `name` (MemberData from the contract), so a new case runs with no code change, and fails a case carrying an `expect…` key it does not read, naming the key.

## Runs

VM B (`winvm.sh --vm B`), `912-w1-classes.ps1` (builds the app, `Plantoir.UiTests` and the tests, then each class on its own). The VM's runtime needed `refetch-runtime.ps1` (#965) before the app would build.

- Tests-first bec00a5e7 (after `refetch-runtime.ps1`): `Plantoir.UiTests` build exit 0 (also 0 at the first try f8bee81e5, whose only difference was the test file's compile error); tests built; `SharedMediaSweepRuleContractTests` 40 failed of 41 (all 38 cases, `TheHonouredPeriodsAreTheContracts`, `AFirstSightInTheFutureDoesNotHoldTheNextSweep`: the stub's zero constants and `NotImplementedException`). `TheCaseCountIsThirtyEight` passes on the stub: it reads only the contract and guards the MemberData. The app build failed at f8bee81e5 on the Visual C++ runtime (#965) before the refetch.
- Product 27b4f485c: app build 0, UI test build 0; `SharedMediaSweepRuleContractTests` 41 of 41 (38 of 38 sweepCases), `NamedGapLedgerTests` 8 of 8, `ContractTests` 30 of 30, `DialogTitleScanTests` 7 of 7, `UndoWriterScanTests` 5 of 5, `UndoOpKindsContractTests` 78 of 78, `FolderRenameButtonsTests` 18 of 18.

## Must-fail rows

`vm-tools/guest/912-w1-mustfail.json`, not run by the writer. `grep -c` of each `old` in `SharedMediaSweepRule.cs`: 1, 1, 1, 1.

- R1 (`UnneededForWhenShared` 14 days to 1): `TheHonouredPeriodsAreTheContracts` red (and the fourteen-day cases of `EverySweepCaseIsDecidedAsTheContractSays`).
- R2 (the clamp in `FirstSight` removed): `AFirstSightInTheFutureDoesNotHoldTheNextSweep` red (the second sweep keeps `pending0`), and the F1 row of the theory (`expectFirstSeenHoursAgo` 0).
- R3 (`UnreadableListFiles` no longer stops the sweep): the theory's row "a list in lists/ that cannot be read stops the whole sweep" (`expectKeptEverything`) red.
- R4 (the `WriterIsRunningHere` branch dropped): the theory's row "a pending list 30 hours old whose process still runs on this computer keeps its files" red.

## For documentation 12

- W1: Windows' sweep decision is `Plantoir.Core.SharedMedia.SharedMediaSweepRule.Decide`, pure, a copy of the mac's rule; all 38 `sweepCases` run in `SharedMediaSweepRuleContractTests`, and the seven `honoured` periods are pinned.
- The 785b-1 bullet's "Windows' sweep gets the same one function" is done (`FirstSight`); nothing calls `Decide` until W7.

## Self-check

1. Tests-first commit bec00a5e7 built in VM B before push (the first try failed to compile on a name clash, fixed before any push).
2. `git grep` for disk, clock or registry in `Plantoir.Core/SharedMedia`: one hit only, the `Inputs.Now` property's declaration (`DateTimeOffset Now`), which the pattern's `.` matches; no clock is read.
3. Every `expect` key of the 38 cases is read; the theory fails a case with any other.
4. Must-fail rows ASCII, each `old` once.
5. No product file outside `Plantoir.Core/SharedMedia/` changed; no string a teacher reads added.
6. No timed wait; no interim sentence.

## Parked

None.
