# #899 Win-30: a scheduled publish's definition is read by a route that loses no letter

Started 23:10, 2026-12-15; hard stop 00:50 (100 minutes). Base 1909dd73c (Win-29's head; holds fd3f463ec, checked).

## Step 0 (VM, Proof-only class `TaskDefinitionThroughComProof`, run at c20eb8acb)

VM B, 23:20, test host as `russellgordon`, a normal user, not elevated (administrator role false), OEM code page 437. The programs sit in folders under the test's temp root (`...\Users\<name>\AppData\Local\Programs\Plantoir\Plantoir.exe`), not real accounts. Each task registered from a UTF-16 file as `TaskScheduling.Schedule` does (`RegisterExactly`), then read back; letters above 127 are written as escapes.

1. Polish `\u0141ukasz W\u00f3jcik`: schtasks' pipe gives `...\Lukasz W\u00f3jcik\...` (the barred L lost); COM gives `...\\u0141ukasz W\u00f3jcik\...`, exact. Chinese `\u738b\u82b3`: the pipe gives `...\??\...`; COM gives `\u738b\u82b3`, exact. ASCII `Ordinary`: both exact.
2. COM's text is NOT the registered file's text letter for letter, for any of the three: Task Scheduler keeps its own form of the definition (it adds `<RegistrationInfo><URI>\Plantoir deploy ...</URI>` and re-indents: 1089 letters registered, 1268 from COM, 32 CR LF line ends against the file's 13). schtasks' pipe differs from the file the same way. What step 0's stop rule asks holds: COM's second read equals its first, letter for letter, all three; no letter is lost (the `<Command>` path is exact). First line `<?xml version="1.0" encoding="UTF-16"?>` in the file, in COM's text and in the pipe's text; COM's text and the pipe's start with no byte-order mark character.
3. ASCII task, COM against what Win-25 stores today (the pipe's text, before `AsAFile`): they differ only in line ends. The pipe's text is 32 letters longer, one per line end, the first difference at the first line end (the pipe has CR where COM has LF): the pipe gives CR CR LF, COM gives CR LF. So every line end of a stored ASCII value loses one CR byte pair from today. The stored value is still written as Win-25 writes it (`AsAFile`: the UTF-16 byte-order mark, then the text). Own test: `AnAsciiTaskIsHeldAsComGivesItAndSetsBackByteForByte` (no CR CR LF, a second read the same, removed and set again from the value, read back byte for byte). Nothing an earlier dev build recorded is read back (no migration).
4. COM from the test host's own threads: MTA (xUnit's) and STA threads give the same text as the first read. A task that is not there: `FileNotFoundException 0x80070002`, so the read falls to schtasks, which then answers not listed (not set), as today. The Task Scheduler service could not be stopped to measure: `sc stop Schedule` as this user is `OpenService FAILED 5: Access is denied` (Windows 11 does not let the service be stopped). Not measured from the WinUI app's own process; the test host is a .NET 9 process of the same user with no elevation. Any COM failure is caught and falls to schtasks.

Not changed here: `Exists`, the list read and `IsListedNow` stay on schtasks. Task names are only ASCII (`NamePrefix`, the course code, the folder identifier), so a lost letter there does not matter.

The measuring class was deleted on 2026-12-16 (in history at 13d4735bb): it ran with every whole suite, registered real tasks, and failed on the PC, which has no `C:\dev`.

## Premise check at the base

- `DefinitionOf` (TaskScheduling.cs, about 1182): schtasks `/Query /TN /XML` through `RunApart` decoded in the OEM code page (`ConsoleCodePage()`, `GetOEMCP`). `DefinitionCanBeTrusted` is called by the caller, not inside it.
- One caller: `UndoScheduledDeployPlaces.Read` (`git grep -n "DefinitionOf(" -- windows-app/Plantoir.Core`).
- No test class names `DefinitionOf` or `DefinitionCanBeTrusted`; Win-25's definition tests are in `UndoScheduledDeployPlaceTests` (the place's real class name).

## Old path, kept (rule 1)

In order, today: (1) the prefix guard (`NameOf` in the place), (2) schtasks `/Query /TN /XML`, (3) the OEM code page, (4) the decode (`DefinitionEncoding`), (5) the trust check (U+FFFD, then `<Command>` file there). All five kept. The COM read goes in front of (2), behind the prefix guard (a second `NamePrefix` check inside `DefinitionOf`, so no other name is ever asked of COM). The trust check now runs only on the schtasks text (`Lossless` false).

## What changed

- `TaskScheduling.DefinitionOf` returns `(Given, Text, Lossless)`. A Plantoir task is read through `Schedule.Service` late bound (`Connect()`, `GetFolder("\\")`, `GetTask(name).Xml`); every COM object released. Any COM failure (no interface, the service not answering, no such task) is null and falls to schtasks; schtasks failing too is not given, and the place answers as before (not listed: not set; else cannot tell).
- `ComDefinitionForTests` seam. While a schtasks stand-in (`SchtasksForTests`, `SchtasksApartForTests`) is set and the seam is not, COM is not asked: a fake scheduler stands for the whole of Task Scheduler, so every fake-scheduler class reads as before.
- `Exists`, the list read (`/Query /FO CSV`) and `IsListedNow` stay on schtasks (not changed here).
- Bytes (rule 4): the stored value is COM's text written as Win-25 writes it (`AsAFile`: UTF-16 with its byte-order mark). ASCII difference against the schtasks text: see step 0, item 3.

## Rider

`UndoLeftApartTests.APageChangedSinceBesideATaskRefusesTheWholeUndoWithNoFolderMove` (scribe shape, a page op and a scheduled op, no folder move; own commit 296cd1e14). Row 4 of `vm-tools/guest/899-win-28-mustfail.json` re-aimed at it. Old test kept.

## Runs

- 23:24, VM B at 37def2455, all 107 classes (20 own: the brief's six with `UndoScheduledDeployPlaceTests`, `CourseSettingsHeldFileTests`, `ScheduledDeployCancellationTests`, every class that uses `FakeScheduler` or a schtasks stand-in; plus the ledger and every source-scan class): 1808 of 1811. Failed: `LauncherRulesContractTests` (2, at the base too, outside this diff: Win-28's notes record it) and the rider test (the hand edit was on another line, which the line-level Undo merges; fixed at 31626c1a3).
- 23:27, VM B at 31626c1a3, `UndoLeftApartTests`: 8 of 8.
- The real-scheduler tests ran in the VM and removed their tasks. Must-fail rows (4) are the clerk's: `vm-tools/guest/899-win-30-mustfail.json`, each `find` once at the head.
- Not merged: `origin/dev` (this is a stack on Win-29; the director merges).

## Set aside

- The Task Scheduler service stopped on a teacher's computer: COM fails, schtasks fails too, cannot tell, as today.
