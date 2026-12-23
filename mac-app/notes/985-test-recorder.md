# #985: a recorder in the test copy (ruling 149), 2026-12-23

Reasons, measurements and what it can and cannot see: `documentation/09-mac-app.md`, "The recorder (#985)".

- Mac only; no contract, no teacher-facing words, no Windows half.
- A teacher's launch: `RealWriteRecorder`, its call in `PlantoirMain`, `RealHome.realHomeForTheRecorder` and `PlantoirDefaults.savedSettings` are all inside `#if DEBUG`, so a release build holds none of it.
- `FSEventStreamScheduleWithRunLoop` is deprecated in favour of a `DispatchQueue`; the run loop is used because no GCD is written here, and it keeps the recorder on one thread with no lock.

## Fix round 1 (review of 8b54ce00a)

- **H1:** a recorded setting counts by itself (`testARecordedSettingCountsByItself`); the look is always the whole ten seconds (`testTheLookGoesOnPastTheFirstDifference`); a skip claims only what it lists (`testASkipClaimsNoMoreThanWasChecked`). AppKit's own keys have an `appkit` line, marked by the product from its one list, so the runner keeps no copy of it.
- **M1:** a last look at every setting once the end marker's event has come (`testASettingChangedWithNoNoticeIsNamedAtTheEnd`).
- **M2:** beside another Plantoir, a changed file the record does not name is never cleared; the skip says who may have written it. This test always starts a child, so such a file already gave a skip: no run that passed before skips now.
- **L1** asserted. **L2** second look (`testAFileOpenedDuringTheLastWaitIsRecorded`); what a thread does after that look is after the end. **L3**, **L4** (the message), **L8** (the skill), **L9** (waits for the process's exit) done. **L5** the settings tests use a path under `/private/tmp`. **L6** `finish()` in a teardown block. **L7** `testOnlyTheRecorderAsksForTheRealHomeUnderARedirect`.
- `RealWriteRecord.swift` moved to `Tests/Shared` and its tests to the unit suite, so they run without a screen. Still pinned by reading only: that `StateDirectoryUITests` asserts `leakedFiles`, `isWatching` and `isFinished`.

## Fix round 2 (re-review of 45b0eefc7)

- **R1:** a record with `missed` skips, never passes (`testARecordThatLostFileEventsIsNeverAPass`).
- **R2:** `testASettingChangedAndPutBackIsRecorded` pins the notice itself.
- **R3, R4, R5:** wording: what no run sees; a recorded setting "changed while the app under test ran"; what comes after the last look.
- **R6:** `testTheRecorderIsInADebugBuildOnly`.

## Fix round 3 (confirmation of df37c7114)

- **C0:** the DEBUG scan no longer spells the recorder's door whole, which `RealHomeTripwireTests` counted as a second caller. **C4:** `#endif // note` closes a condition too.
- **C1:** a record with `missed` and no `finished` skips instead of failing (`testARecordThatLostFileEventsIsNeverAPass`).
- **C2, C3:** the release step is `cut-release` 2d; the skill and the documentation say when it skips.
