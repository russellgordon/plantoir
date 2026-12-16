# #899 W9c (Win-9): several files sent to the Recycle Bin as one step

Writer, 2026-12-16. Started 01:10, **hard stop 03:10** (120 minutes, the prompt's). Base: `origin/issue/899-w9b-a-step-holds-its-pictures` e0d4933d8; `origin/dev` 13d4735bb was already in it (the merge was "Already up to date", so there is no merge commit). Branch `issue/899-w9c-several-files-in-one-recycle-step`.

## Rider first: the Recycle Bin policies, measured (own commits d77c3e012, 2e4750b8e)

Script: `vm-tools/guest/899-w9c-policy.ps1` (VM A, renewed dev snapshot). Set-up: `899-w9a-step0-vhd.ps1 --system -Mode attach` (R:, NTFS, 200 MB of our own; detached and removed after). `HKCU\...\Policies\Explorer` is not writable by the user (`Access to the registry key ... is denied`), so a `--system` run (`-Mode grant`) made the two policy keys, both absent before, under the signed-in user's hive and under HKLM, each writable by that user; `-Mode ungrant` removed both after (`removed: HKU:\S-1-5-21-...-1000\...\Policies\Explorer`, `removed: HKLM:\...\Policies\Explorer`). The user runs are `Medium Mandatory Level` (not elevated). Each call is in a fresh child process; after every policy change `WM_SETTINGCHANGE "Policy"` was broadcast, as gpupdate does. Only files the script made went in a Recycle Bin, and only their `$R` and `$I` files were taken out, by path. Every policy value and `MaxCapacity` was put back (`restored C:\ MaxCapacity=15073 NukeOnDelete=0`, `restored R:\ key ABSENT`, `policy after: ... absent`). Output: `vm-tools/runs/w9c-policy-user-1.txt`, `-check-1.txt`, `-again-1.txt`.

**NoRecycleFiles** (C:, 1 MB, `MaxCapacity=50000`), word for word apart from the `$R` names:
- absent, then 0: `RECYCLED ... preFlags=0x282`.
- 1, then 2: `STAYED | perform=0x80004004 ... preFlags=0x202 refused=True` (the shell offered only a delete for good; the sink refused it).
- absent again: `RECYCLED`.
- HKLM only, 1: `STAYED ... preFlags=0x202`. **The shell reads it under HKLM.**
- HKLM 0 with HKCU 1: `RECYCLED`. HKLM 1 with HKCU 0: `STAYED`. **The machine's value, when present, is the one the shell goes by.**

**RecycleBinSize** (R:, `Capacity=208596992`), the exact boundary found by bisection, byte for byte:
- no policy, `MaxCapacity=19`: `largest recycled=19922944 smallest deleted-for-good=19922945` (19 MB, the control).
- 1 percent, `MaxCapacity=150`: 6 MB `RECYCLED` (1 percent is about 2 MB): `BOUNDARY not bracketed`, so not 1 percent.
- 1 percent, `MaxCapacity=1`: `largest recycled=1048576` (1 MB, `MaxCapacity`).
- 10 percent, `MaxCapacity=150`: 60 MB `RECYCLED` (10 percent is about 20 MB).
- 10 percent, `MaxCapacity=5`: `largest recycled=5242880` (5 MB, `MaxCapacity`).
- 100 percent, `MaxCapacity=5`: 6 MB and 150 MB `DELETED-FOR-GOOD`. 100 percent, `MaxCapacity=500`: both `RECYCLED`.
- 0 percent, `MaxCapacity=19`: 1 MB and 10 MB recycled, 30 MB deleted for good (as with no policy).
- C: (273 GB) at 1 percent, `MaxCapacity=50000`: 5,463,437,394 bytes (2 percent) `RECYCLED`.
- HKLM only, 1 percent, `MaxCapacity=150`: 1, 3 and 30 MB all `RECYCLED`; HKLM 1 percent with HKCU 10 percent: the same.
- **Explorer restarted** (`Stop-Process explorer`, it came back with a new process id, `explorer restarted: pid 6256`), HKCU 1 percent, `MaxCapacity=150`: 1, 3 and 30 MB all `RECYCLED`. With R:'s `MaxCapacity` value removed, and then its whole key removed, the shell wrote `MaxCapacity=19` back (its own default, about 10 percent, not the policy's 1 percent) and deleted 30 MB for good: the same as the control with no policy.
- **So the shell's call never used `RecycleBinSize`**: its limit was `MaxCapacity` every time. Not tried: signing out and in, or restarting Windows (not possible in an unattended VM run); the NoRecycleFiles rows show the same reading path (a fresh process, the policy broadcast) is live.

**Built** (`UndoRecycleBinLimit.For`): `NoRecycleFiles`, the machine's value first when present, else the user's: 0 leaves the bin on; any other whole number, or a value that is not a whole number (never measured), is `NoRecycleBin`. `RecycleBinSize` is not read: the limit stays `MaxCapacity`, the one the shell was measured to use. So a teacher is asked the "deleted immediately" question only when the shell would offer a delete for good, and the sink's refusal stays as the second guard. The HKLM read stays, for `NoRecycleFiles` only (the shell was seen using it).

**Tests** (`UndoTrashOpTests`, through the existing settings seam): `TheRecycleBinTurnedOffByPolicyMeansNoRecycleBin` (4 rows), `TheRecycleBinLeftOnByPolicyKeepsTheDrivesOwnLimit` (3), `ARecycleBinPolicyValueNeverMeasuredMeansNoRecycleBin`, `TheSizePolicyLeavesTheDrivesOwnLimit` (5), `APolicyOnTheRecycleBinIsNeverHandedToTheCall` (now NoRecycleFiles=1), `ASizePolicyStillSendsTheFileToTheRecycleBin`. They replace Win-7's `APolicyOnTheRecycleBinMeansNoLimitIsTrusted`, whose rule the measurement showed false. Must-fail R9 and R10 of `guest/899-w9a-mustfail.json` re-aimed; R12 (any value, 0 included, taken as off) and R13 (the user's value going first) added.

## A file OneDrive keeps online only (rider)

Not measured: no VM has OneDrive signed in, and writers never use the PC. Microsoft's page "Save disk space with OneDrive Files On-Demand for Windows" (support.microsoft.com, read 2026-12-16), under "What happens if I delete a file or move it to the trash?": "When you delete an online-only file from your device, you delete it from your OneDrive on all devices and online." ... "You can restore deleted files and folders from your OneDrive recycle bin on the web" ... "If you delete a locally available file, it also appears in your device recycle bin." So an online-only file is in OneDrive's recycle bin on the web, NOT in this PC's Recycle Bin, and Undo's rename could not bring it back. What the shell's call reports for one (a `$R` place or none, `0x80` offered or not) is not documented. Parked as a question (below); nothing built.

## The several-files door (commits 586a60122 tests first, 188ec7853)

- `UndoDoor.PerformTrashingEach(paths, draft, bin)` gives an `UndoTrashEachOutcome`: the step's `Outcome`, the paths `Sent` (in the order asked) and each path `NotSent` with its `UndoNotSentCase`: `CouldNotBeRecorded`, `AnotherChangeIsUnderWay`, `CouldNotBeReadJustNow` (cannotTellNow), `NotAFileUndoCanBringBack` (notReadable), `NoLongerAtItsPlace` (changedSince, the system's own sentence), the mac's four keys and the fifth; plus `NoRecycleBin` and `CallFailed` (the call's error kept unchanged; a permission error is never `NoRecycleBin`). The mapping from a refusal is the mac's `whyNotMoved(refusal:)`; no words are in this piece.
- Refusals path by path before the lock; inside the lock the hold written ONCE (all the draft's pictures) before the first call; each file read again, size-checked, called; a file left out never stops the rest; one begin with every trash op then the one `storeHeld` op. A begin that cannot be written puts every sent file back (any that cannot be: `InTheRecycleBinWithoutAStep`, the first named).
- Shadow (`SendWithoutARecord`, the mac's `trashWithoutARecord`): the folder identity unreadable, the hold or the begin unwritable, or the lock not had: each file still to go is sent with no record (the size check still first) and ONE trail line, `UndoTrail.CouldNotRecordWords(action, why, wentAhead | nothingWasChanged)`, the existing words. Live refuses as before.
- `PerformTrashing(path, ...)` is `PerformTrashingEach([path], ...)`: a `CallFailed` error is thrown unchanged, otherwise the step's outcome. Win-7's `UndoTrashOpTests` (other than the policy tests the rider changed) and Win-8's `UndoStoreHoldTests` are unchanged. One behaviour moved on purpose: in shadow, a hold or begin that cannot be written now sends the files with no record (W9a sent nothing; its notes said the shadow path was W9c's). No test of Win-7 or Win-8 covered it in shadow.
- New class `UndoTrashSeveralTests`, 12 tests.

## Must-fail rows

`vm-tools/guest/899-w9c-mustfail.json`, 13 rows, each `old` found exactly once at the head (by script): W9c-1 to W9c-8 (the brief's five and three more), and five rows re-aiming at this door the W9a and W9b rows that Win-8 and this piece made stale (W9a R4, R6, R7, R11; W9b "a failed call keeps the hold"). Win-8's rows file is left as it is (it proves Win-8's head). None run by me.

## Runs (VM B, `vm-tools/win-proof.sh`, no must-fail rows)

- Rider tests first d77c3e012, `UndoTrashOpTests`: `RED-CHECK 9 failed of 33 at d77c3e012 RED ...TheSizePolicyLeavesTheDrivesOwnLimit ...TheRecycleBinLeftOnByPolicyKeepsTheDrivesOwnLimit ...ASizePolicyStillSendsTheFileToTheRecycleBin` (5 + 3 + 1).
- W9c tests first 586a60122 (the door a stub): `RED-CHECK 12 failed of 12 at 586a60122 RED` (every `UndoTrashSeveralTests` test).
- Head 893985dac, 101 classes (the brief's six, UndoOpKindsContractTests, UndoStackContractTests, NamedGapLedgerTests, CourseSettingsHeldFileTests, and the 91 source-scan classes; the list is `vm-tools/guest/899-w9c-classes.txt`): `CLASSES 1610 passed of 1610 (0 failed, 0 skipped)`.
- The policy output files are in `vm-tools/runs/` on the main Mac (not in git: `runs/` is ignored).
- Proof line for the clerk: `vm-tools/win-proof.sh vma w9c <head> "$(cat vm-tools/guest/899-w9c-classes.txt)" --red 586a60122 --red-classes UndoTrashSeveralTests --mustfail vm-tools/guest/899-w9c-mustfail.json` (and the rider's rows: `--red d77c3e012 --red-classes UndoTrashOpTests --mustfail vm-tools/guest/899-w9a-mustfail.json --rows 9,10,12,13` with `UndoTrashOpTests`).

## Parked

- A backup in a OneDrive folder that OneDrive keeps online only: Microsoft says deleting it puts it in OneDrive's recycle bin on the web, not this PC's Recycle Bin, so Undo could not bring it back. Should Delete Backup treat such a file like a drive with no Recycle Bin (the "deleted immediately" question), or is it measured on the PC first?

## Set aside

- A file the Recycle Bin takes and then hides at once (the brief's): left outside the step by the same check as one file (the op's pair state must be "after").
- A `NoRecycleFiles` value written as text, not a number (only by hand in the registry): `NoRecycleBin`, so the question is asked although Windows might recycle.
- `RecycleBinSize` after a sign-out or a restart of Windows: not measured; how a teacher reaches it: a school PC with the size policy; what could go wrong: if the shell used it then, a file over the policy's size but under `MaxCapacity` would be deleted for good, as File Explorer would.
