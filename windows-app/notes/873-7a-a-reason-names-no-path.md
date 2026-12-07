# 873-7a: what a teacher reads as a whole-course restore's reason never names a path, and a disk that fills while the backup is opened is said as that (#873, the mac's #909), 2026-12-07

Branch `issue/873-7a-a-reason-names-no-path`, stacked on `issue/873-6b-the-space-check` at fa3422766. Tests first: c8da27c79. Contract: a5da780c9. Code: 8ba23c490.

## For PROGRESS

- `RestoreSwap.ReasonWithoutStagingPaths(Exception)`, the one function that makes `{REASON}`: an error carrying a Win32 code (HRESULT `0x8007xxxx`) is said as `new Win32Exception(code).Message`, the system's words for the code, which name no path (the Windows form of the mac's `strerror`); otherwise a message naming a staging folder is the fixed phrase; otherwise the message. Its callers: the way back's `LeftAsItWas` (`SwapWithItsWayBack`), the new pre-swap `LeftAsItWas`, and the unpack's `ArchiveUnreadable` reason. No other `{REASON}` is made.
- `RestoreSwap.SaysTheDiskIsFull(Exception?)`, the one predicate: Win32 112 (`ERROR_DISK_FULL`) or 39 (`ERROR_HANDLE_DISK_FULL`) on the error or any inner one. Asked FIRST in `UnpackBesideTheCourses`' catch, which then throws `RestoreSwap.DiskFilledWhileUnpacking`, a subclass of `CourseRestorer.RestoreException` whose message is the archive's unreadable sentence, so the one-section routes (which catch `RestoreException`) say exactly what they said; the whole-course engine alone catches it and throws the new `Failure.NoSpace`, which `RestoreWholeCourseWording.Problem` says as `RanOutOfSpace(code)` (`wording.ranOutOfSpace`).
- `RestoreSwap.Restore`: `Directory.CreateDirectory(staging)` is inside the `try` now. Any exception there that is neither a `Failure` nor a `RestoreException` (the staging folder, either record write, the aside folder, `PlanCourseSwap`'s listing) becomes `Failure.LeftAsItWas(ReasonWithoutStagingPaths(error))` after `RemoveStaging`: nothing has moved. `Failure.Unreadable` (the settings), the unpack's unreadable archive and the refusal at `BeforeTheSwap` (a `RestoreException`) keep their own kind. No new sentence, no new surface: all are said in the alert a restore's failure is already said in (`BackupProblemTitle.Restoring`).
- Ledger: `ranOutOfSpace` out; `Reason873Said` removed (nothing else used it).

## For documentation 12

A whole-course restore's failure always reaches the teacher as the contract's sentence. The reason in `leftAsItWas` and in the archive's unreadable sentence is the system's words for the Win32 error (never a Windows error message, which names full paths), and a disk that fills while the backup is opened says `ranOutOfSpace`; whatever fails before anything moves leaves the course as it was and says `leftAsItWas`.

## Contract rows changed (`contracts/course-management.json` → `backups.restoreWholeCourse`, commit a5da780c9), for the mac gate at window D

- `reasonCases` rows 1 to 3: each gains a sibling `windows` object, `{"error": {...}, "reason": ...}`: row 1 `{"win32": 5}` / "Access is denied."; rows 2 and 3 the row's own message and reason (row 2's message written with `\u` escapes, the same string).
- `diskFullCases` rows 1 and 2: `"windows": {"win32": 112}` and `{"win32": 13}`; `diskFull` unchanged.
- `summaryCases` rows 1 to 3: `"appliesOn": "mac"`.
- `reasonWhy` and `spaceWhy`: one sentence each, as the brief gives them.
- No row added or removed; no key the mac reads was changed. The mac's runner, `mac-app/Tests/QuartzTeachersTests/RestoreWholeCourseContractTests.swift` `testTheSpaceSummaryDiskFullAndReasonCases`, reads `summary`/`bytes`, `message`/`diskFull`, `name`/`error.posix`/`error.message`/`reason` by name and ignores other keys (checked by reading; not run, no mac build today). `WholeCourseRestoreDoorTests` reads none of these rows. Both gates are owed at window D: the PC whole suite and the mac gate.

## Red lines (tests first, c8da27c79, VM B)

Built in VM B before pushing (the first attempt did not compile, `SectionSwapHooks`' required members; fixed in the same unpushed commit). `RestoreWholeCourseContractTests` 10 failed of 109: `EveryReasonCase` row 1 (`posix`, a key Windows does not meet), `EveryDiskFullCase` rows 1 and 2, `EverySummaryCaseIsTheMacs`, `RanOutOfSpaceIsTheContracts`, `EveryOtherWordingKeyIsHeldByName` (the ledger still held `ranOutOfSpace`), `ADiskThatFillsWhileUnpackingSaysRanOutOfSpace`, `AStagingFolderThatCannotBeMadeLeavesTheCourseAsItWas`, `ARecordThatCannotBeWrittenLeavesTheCourseAsItWas`, `AReasonFromADeniedCoursePathHoldsNoPath`. `SectionSwapTests` 1 failed of 13: `ADiskThatFillsWhileUnpackingASectionIsSaidAsTheArchivesUnreadableSentence` (today it says the fixed phrase, the message naming `.internal`).

## Runs (VM B, on 8ba23c490)

App x64 build succeeded (0 errors). `RestoreWholeCourseContractTests` 109/109, `SectionSwapTests` 13/13, `RestoreRecordTests` 13/13, `SectionRestoreTests` 31/31, `MenuSectionRestoreTests` 15/15, `ContractTests` 30/30 (filter `Plantoir.Tests.ContractTests.`; a first run with `~ContractTests` printed no totals line and was run again), `NamedGapLedgerTests` 8/8, `UndoWriterScanTests` 5/5, `UndoOpKindsContractTests` 78/78, `RestoreRefusalContractTests` 18/18. 330 of 330.

## Contract cases now run

`reasonCases` 1 to 3 by name through their `windows` forms (`EveryReasonCase`; none ran before, `AReasonThatNamesAStagingFolderIsNotShown` read row 2 alone); `diskFullCases` 1 and 2 (`EveryDiskFullCase`); `summaryCases` read as the mac's (`EverySummaryCaseIsTheMacs`); `wording.ranOutOfSpace` (`RanOutOfSpaceIsTheContracts`, and filled in the disk-full fact).

## Must-fail lines

`vm-tools/guest/873-7a-mustfail.json`, four rows, each `old` ASCII and once at 8ba23c490 (checked by script). Not run by the writer.
1. The Win32 code not asked first: `EveryReasonCase` row 1 (also `AReasonFromADeniedCoursePathHoldsNoPath`).
2. `SaysTheDiskIsFull` not asked in the unpack's catch: `ADiskThatFillsWhileUnpackingSaysRanOutOfSpace`.
3. The staging folder made outside the engine's `try` (closes the `archivedFirst` block, makes it, opens a bare block): `AStagingFolderThatCannotBeMadeLeavesTheCourseAsItWas` (a raw `IOException` reaches the door).
4. The new exception's message the bare reason, not the archive's sentence: `SectionSwapTests.ADiskThatFillsWhileUnpackingASectionIsSaidAsTheArchivesUnreadableSentence`.

## What Win32Exception(code).Message gave on the VM

Measured in VM B with Windows PowerShell (`[System.ComponentModel.Win32Exception]::new(code).Message`), which printed no final full stop: 5 "Access is denied", 13 "The data is invalid", 32 "The process cannot access the file because it is being used by another process", 39 "The disk is full", 112 "There is not enough space on the disk", 183 "Cannot create a file when that file already exists". Under .NET 9 in the test host the message keeps its full stop: `reasonCases` row 1's `windows` reason "Access is denied." passed. 112 through the section route reads "There is not enough space on the disk." (the section fact passed with `Win32Exception(112).Message`).

## For the clerk

`win-proof.sh vmb 873-7a 8ba23c490 RestoreWholeCourseContractTests,SectionSwapTests,RestoreRecordTests,SectionRestoreTests,MenuSectionRestoreTests,ContractTests,NamedGapLedgerTests,UndoWriterScanTests,UndoOpKindsContractTests,RestoreRefusalContractTests --red c8da27c79 --red-classes RestoreWholeCourseContractTests,SectionSwapTests --mustfail guest/873-7a-mustfail.json`

## Parked questions

- A course or record path that is a FILE where a folder is expected inside `courses\.internal\` (not only `.internal` itself) is the same catch; is one fact enough? Reached by a teacher whose `.internal` was replaced by a file by a sync tool.
- The one-section routes now say the system's words for a Win32 code inside the archive's unreadable sentence (scope 1 applies to every caller of the reason function); their own `LeftAsItWas(n, error.Message)` paths still show a raw message, which can name a path. Should 7b or a later piece pass those through the reason function too? Reached by a section restore whose move is refused.

## Self-check

1. One invariant: the reason and the disk that fills; no trail line, no section-route wording, no UI change, `dev` not merged in.
2. One reason function (`ReasonWithoutStagingPaths`), one disk-full predicate (`SaysTheDiskIsFull`); every `{REASON}` goes through the function (grep: three callers, all in `RestoreSwap.cs`).
3. Every case and sentence read from the contract by name or key; each row's `windows` form read, an unknown error key fails the row; the ledger is true (`EveryOtherWordingKeyIsHeldByName`, `NamedGapLedgerTests`).
4. Nothing raw reaches the door from the engine: the staging folder (`AStagingFolderThatCannotBeMade…`) and the record write (`ARecordThatCannotBeWritten…`) have a fact each; the aside folder and `PlanCourseSwap`'s listing share the same catch and have no fact of their own. The section route's words unchanged: `SectionSwapTests.ADiskThatFillsWhileUnpackingASection…`.
5. The contract edit adds no row and changes no key the mac reads; both gates owed at window D.
6. The tests-first commit c8da27c79 compiled in VM B before it was pushed; its red tests are named above. Every must-fail `old` is ASCII and once at the head.
7. No run left going; only VM B's lock, mine, taken and released; VM B parked.
