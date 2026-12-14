# #899 Win-25: a scheduled publish is an `external` value Windows can read, remove and set again

Writer: Opus, 2026-12-13, started 19:24, hard stop 20:59 (95 minutes, the prompt's). Base: Win-24's head f3210db07 (one stack). Branch `issue/899-wu4d-6s-a-scheduled-publish-as-an-external-value`.

## Step 0 (VM B, the real Task Scheduler; done before any code ran)

`vm-tools/guest/899-wu4d-6s-step0.ps1`, VM B (Windows 11, Windows PowerShell 5.1), 2026-12-13 19:35. A probe task "Plantoir step0 probe 899w25" was registered from XML of Plantoir's own shape (`TaskScheduling.TaskXml`'s settings, a 2030 start, `cmd.exe /c exit 0`), read with `schtasks /Query /TN <name> /XML` through a .NET `Process` as `TaskScheduling.Run` reads it, and:
- query 1 and query 2: identical (SHA-256 prefix 1D0DB1E01927D0C0, 1,217 characters);
- registered again with `/Create /F /XML` from query 1's text written UTF-16 (as `Schedule` writes), query 3: identical to query 1;
- `/Delete /F`, then `/Create /F /XML` from the same file, query 4: identical to query 1.

STABLE byte for byte, so the value is the whole definition, not chosen fields. What Task Scheduler gives back differs from what Plantoir registers (it is normalised once, then stable): a `RegistrationInfo/URI` is added, the user is a SID, elements are re-ordered and indented, `ExecutionTimeLimit`, `RunLevel` and the `Enabled` elements (defaults) are dropped, `IdleSettings` is added. `StartBoundary` is kept as written. The job file's path is `TaskScheduling.JobPath` (`%LOCALAPPDATA%\Plantoir\scheduled\<safe name>.job.json`). The probe was deleted at the end; `schtasks /Query /TN` for it then exits 1 (none left). Nothing was scheduled on the PC.

## The ledger

Nothing held names this family on Windows. The stack cases that set a Mac value (`rollOverTurningOffASchedule`, `{plist, script}`) stay held where they are (`Reason899W7U3b`). `UndoFormat.ExternalFamiliesThisVersionKnows` still names only `preference`: a `scheduledDeploy` op stays unreadable on Windows until the piece that records it (Win-26) adds the family there; so no journal reaches the new place yet.

## Old path, kept or dropped (listed before code)

`TaskScheduling.Schedule` today, in order: refuses with no `deploy.ps1` or no runner; reads the folder's existing task and what it replaces (the two-second list); creates the scheduled folder; copies any job to `<job>.kept`; writes the job (`File.WriteAllText`, UTF-8); writes a temporary XML (UTF-16) and runs `schtasks /Create /F /TN <name> /XML <file>`; deletes the temporary XML; on a refusal puts the job back (the kept copy, or the job deleted), forgets the list, returns the sentence; otherwise deletes `.kept`, cancels an old-named task, writes the trail line `ScheduledDeployReplaced`, forgets the list.
`TaskScheduling.Cancel`: `schtasks /Delete /F /TN <name>`, forgets the list; on a refusal returns schtasks' words, nothing else touched; otherwise deletes the wrapper `.ps1` and the job (both only when the test seam is not standing in without its own folder). No trail line.

Through the place: removing is `Cancel`'s path itself (`RemoveByName` -> `CancelByName`), KEPT whole. Setting KEEPS `Schedule`'s writes and order for a given job and definition (folder, `.kept`, job, temporary XML, `/Create /F /XML`, XML deleted, the job put back on a refusal, `.kept` deleted, the list forgotten) and DROPS what is `Schedule`'s own: the `deploy.ps1` and runner checks, the replace reading, the old-name cancel and the trail line (the action that records the step writes its own). The XML file is written from the value's exact bytes (`File.WriteAllBytes`), not re-made by `TaskXml`.

## What landed

- `UndoScheduledDeployPlaces` (`Plantoir.Core/Undo/UndoScheduledDeployPlaces.cs`): family `scheduledDeploy:<task name>`, value `{"xml": base64, "job": base64}`, `xml` the definition Task Scheduler gives as the file that registers it (UTF-16 with its byte-order mark), `job` the job file's bytes, left out when there is none. Read asks `/Query /TN /XML` now; when that fails, a fresh `/Query /FO CSV` (never `All()`'s two-second list) says not set (not listed) or cannot tell (the list unreadable). Remove: task first, then wrapper and job. Set: job (any old job kept aside), then the exact definition, the job taken back if registration is refused. A moment gone by (the job's `scheduledFor`, else the definition's first `StartBoundary`, local) is refused before anything is written; `MomentHasGoneBy` is there for the swap to leave it apart (Win-26 wires the stand-apart rule). A refusal is `false` (the door's couldNotWrite, as `preference:` refuses) with schtasks' own words in `LastRefusal`.
- `UndoAppExternalPlaces`: one place answering both families; `UndoDoor` and `UndoRecovery` take it by default instead of `UndoAppSettingsPlaces`.
- `TaskScheduling`: `DefinitionOf`, `IsListedNow`, `RegisterExactly`, `RemoveByName`, `WriteJobExactly`, `TakeTheJobBack`, `ForgetTheKeptJob`. `UndoWriterScanTests`: `TaskScheduling.cs` 16 -> 22 writing calls (the six of the place's set and remove).
- `FakeScheduler` answers `/Query /TN /XML` with the definition last registered, and records the exact bytes of each `/Create /XML` file and every call.
- Threads: nothing in the place or the calls it makes belongs to a window; a worker thread gets the same answers (a test).

## Runs (VM B; commit line checked after every sync)

- f18f073f4 (first tests-first) did not compile: `ActivityTrail` needs `using Plantoir.Core.Scripting`. Not pushed; fixed in place as f870ab407, the tests-first commit to prove red with (`--red f870ab407`).
- f870ab407, `899-wu4d-6s-classes.ps1 Own`: 10 failed, 2 passed of 12 (`AnotherFamilyIsCannotTell` and `AMomentStillToComeHasNotGoneBy` pass against the stub, as designed).
- a7f9a0c74, `All` (UndoScheduledDeployPlaceTests, TaskSchedulingTests, ScheduledDeployTests, ScheduledDeployCancellationTests, ScheduleReplacesTests, UndoOpKindsContractTests, UndoSwapTests, UndoRecoveryTests, UndoWriterScanTests, and the classes naming `IUndoExternalPlaces` or using the changed fake: UndoCheckContractTests, TaskDefinitionTests, ScheduledRunTests): 559 passed, 0 failed.

## Must-fail rows (written, not run)

`vm-tools/guest/899-wu4d-6s-mustfail.json`, 4 rows, each `old` once at the head, ASCII only, each `new` read to compile: (1) the job file removed before the task; (2) the job file kept after a refused registration; (3) a moment gone by registered again; (4) the read taken from the two-second list.

## For Win-26 (not built here)

- Add `scheduledDeploy` to `UndoFormat.ExternalFamiliesThisVersionKnows` with the action that records it.
- The contract's stand-apart rule: a `scheduledDeploy` op found changed since, or whose moment has gone by (`MomentHasGoneBy`), or that Task Scheduler refuses at Undo/Redo (the Mac's launchd refusal), is left apart, not couldNotWrite.
- Schtasks' words (`LastRefusal`) reach the sheet: `IUndoExternalPlaces.Write` returns only a bool today.

## Parked

None.

## Set aside

- A teacher name with letters outside the console's code page: `schtasks /Query /XML` read through a redirected pipe (the same as `TaskScheduling.Run` reads everything) may change those letters, so the value read would not register again as it was; measured only with an ASCII account.
- A scheduled publish edited by hand in Task Scheduler between the step and its Undo: read as changed since and left apart (the ORDER's own line).
