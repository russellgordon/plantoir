# #899 W9a (Win-7): a file sent to the Recycle Bin is one op that Undo can put back

Second writer, 2026-12-15. Started 23:26, **hard stop 01:16**. Base: `origin/day15/integration-25` cd41b58cf (the brief's branch held only the first writer's notes, 1edac82b4, so the branch was started from integration-25 and those notes merged on top, 7c8aaa6fa). Branch `issue/899-w9a-a-file-sent-to-the-recycle-bin-is-one-op`.

## Step 0, item 2' (2026-12-15): how "too big" is known. SHOWN, byte for byte

Script: `vm-tools/guest/899-w9a-step0.ps1 -Part size` (new block), after `vm-tools/guest/899-w9a-step0-vhd.ps1 --system -Mode attach`, which made two 200 MB virtual disks of its own, R: (NTFS) and S: (exFAT), detached and removed after. VM B, renewed dev snapshot, run as the ordinary user: `integrity: Mandatory Label\Medium Mandatory Level` (not elevated). Two runs, the same outcome on every row. Each call in its own child process; every value changed was restored (`registry restored: C: key present MaxCapacity=15073 NukeOnDelete=0`, the keys R: and S: did not have removed). Only files the script made went in a Recycle Bin, and only those were taken out (their `$R` and `$I` files, by path). No policy: `policy HKCU:\...\Policies\Explorer absent`, the same for HKLM. The volume GUID was read as the door reads it, `GetVolumePathNameW` then `GetVolumeNameForVolumeMountPointW`: `drive C:\ volume C:\ {14866f29-f16b-44fb-84b8-7964e2cf5c35}`.

**(a) The switch is the file's length against `MaxCapacity` x 1,048,576, nothing else.** C: with `MaxCapacity=20`, `NukeOnDelete=0`, the Recycle Bin empty of ours (`binBytes=0` from `SHQueryRecycleBinW`), word for word:

```text wrap
bytes=19922944 on C:\ -> RECYCLED
bytes=20971519 on C:\ -> RECYCLED
bytes=20971520 on C:\ -> RECYCLED
bytes=20971521 on C:\ -> DELETED-FOR-GOOD | call: perform=0x00000000 aborted=False preCalled=True preFlags=0x282 refused=False postCalled=True postResult=0x00270008 newPath=
bytes=22020096 on C:\ -> DELETED-FOR-GOOD
```

A file of exactly the limit is recycled; one byte more is deleted for good, with the same `preFlags=0x282` and a success code, as the first writer found. So the door's rule is `length > MaxCapacity * 1048576` means no Recycle Bin. **Space already used does not move the switch**: with our 10 MB file left in the bin (`bin before: binBytes=10485760 binItems=1`), 9 MB, 11 MB and 20 MB files were all recycled (10 + 11 and 10 + 20 are past 20). The shell makes room instead, by deleting older items in that Recycle Bin for good: our 10 MB file was gone after the 20 MB call in run 1 and after the 11 MB call in run 2 (`our 10 MB filler still in the bin: False`). That is Windows' own behaviour for any delete, not the door's to judge (Set aside).

**(b) `MaxCapacity` absent: the shell writes its own value and uses it.** With the value removed from C:'s key, a 1 MB and a 21 MB file were recycled and the key read afterwards held `MaxCapacity=15073` again. On R: (a fresh drive letter, `key ABSENT` at the start of run 1), the key was already present (`MaxCapacity=19`) by the time R: was first used: the C: calls before it had written a key for every mounted drive. With R:'s whole key removed before each call, the shell recycled 9, 11 and 19 MB files, deleted 21 and 41 MB files for good, and wrote `MaxCapacity=19` back each time: it uses the same default it then writes. File Explorer's Recycle Bin Properties were not opened (a window; the screen is not used in a VM run); the value the shell writes is what Properties shows as the custom size. **The door does not compute a default**: where no value can be read the drive is treated as having no Recycle Bin (`NoRecycleBin`), as the brief rules; the measurement shows this is a passing state (the next Recycle Bin call by anything writes the value).

**(c) A drive with no `BitBucket` key: exFAT S:.** A fixed exFAT drive HAS a Recycle Bin (`newPath=S:\$RECYCLE.BIN\$RO1WXH0.bin`, no SID folder), and follows the same rule (9, 11, 19 MB recycled, 21 and 41 MB deleted for good, `MaxCapacity=19` written). No network share in the VM (`net use: ... There are no entries in the list.`, `\\Mac\Home reachable: False`): not measured. A removable drive cannot be attached in the VM: not measured. For both the door's check answers `NoRecycleBin` when no value is read (a share's path starting `\\` is never asked), and `PreDeleteItem` without `0x80` answered `E_ABORT` (shown by the first writer with `NukeOnDelete=1`) stays as the second guard.

## Step 0, items 1 and 3 (2026-12-13, first writer, shown; not redone)


Proof script: `vm-tools/guest/899-w9a-step0.ps1` (run with `vm-tools/winvm.sh --vm B run 899-w9a-step0.ps1`). It compiles a small C# interop in PowerShell 5.1 (STA) and runs three cases, each in its own child process so the shell reads the Recycle Bin settings fresh; it changes `HKCU\...\Explorer\BitBucket\Volume\{C: volume}` `NukeOnDelete` and `MaxCapacity` for two cases and restores them after. Two runs, the same results both times.

### 1. The call (shown)

`IFileOperation` (CLSID `3ad05575-8857-4850-9277-11b85bdb8e09`), `SetOperationFlags(FOF_SILENT | FOF_NOCONFIRMATION | FOF_ALLOWUNDO | FOF_NOCONFIRMMKDIR | FOF_NOERRORUI | FOFX_EARLYFAILURE | FOFX_RECYCLEONDELETE)` = `0x00180654`, `DeleteItem(item, sink)`, `PerformOperations()`, with an `IFileOperationProgressSink`. No dialog, no progress window. Word for word from the run:

```text wrap
call: perform=0x00000000 aborted=False preCalled=True preFlags=0x282 refused=False postCalled=True postResult=0x00270008 newPath=C:\$Recycle.Bin\S-1-5-21-...-1000\$RPL2B5R.txt
```

`PostDeleteItem`'s `psiNewlyCreated`, read with `GetDisplayName(SIGDN_FILESYSPATH)`, is the `$R…` file: that is `resultingPath`. `hrDelete` is `0x00270008` (`COPYENGINE_S_DONT_PROCESS_CHILDREN`, a success code) on a good recycle. `PreDeleteItem`'s flags are `0x282` (they hold `TSF_DELETE_RECYCLE_IF_POSSIBLE` `0x80`).

### 2. A delete for good is stopped: NOT shown for every case

- **A drive whose Recycle Bin is off (`NukeOnDelete=1`): stopped.** `PreDeleteItem` arrives with flags `0x202` (no `0x80`); the sink answers `E_ABORT`; the file stays. Word for word: `call: perform=0x80004004 aborted=False preCalled=True preFlags=0x202 refused=True postCalled=True postResult=0x80004004 newPath=` and `file still at path (not deleted for good): True`. The error that comes back from `PerformOperations` is `E_ABORT` (`0x80004004`); `GetAnyOperationsAborted` says False.
- **A file too big for the Recycle Bin (`MaxCapacity=1` MB, a 5 MB file): DELETED FOR GOOD.** `PreDeleteItem` arrives with the SAME flags as a good recycle (`0x282`, `0x80` set), so the sink cannot tell; the shell then deletes the file permanently and reports success. Word for word: `call: perform=0x00000000 aborted=False preCalled=True preFlags=0x282 refused=False postCalled=True postResult=0x00270008 newPath=` and `file still at path (not deleted for good): False`. The only sign is an empty `psiNewlyCreated` in `PostDeleteItem`, after the file is already gone.
- The shell's own guard for this, `FOF_WANTNUKEWARNING`, works by showing a confirmation dialog (it "partially overrides `FOF_NOCONFIRMATION`"). The rules forbid any dialog or sound from a Recycle Bin call, so it was NOT tried. No dialog-free form of the call was found that stops the too-big delete before it happens.

### 3. Identity, rename back and again, File Explorer (shown)

- Identity at `resultingPath` equals the identity at the path before the call: `volume=F22C741A fileNumber=1688849860524886 size=14 modified=134416692261614885` at both (NTFS file ID, length, last-write ticks). The `$R` file is the very file, renamed on the same volume.
- `MoveFileEx(resultingPath, path, 0)` (no `MOVEFILE_REPLACE_EXISTING`): `renamed`; identity unchanged; `resultingPath` free. `MoveFileEx(path, resultingPath, 0)` again: `renamed`, the same `$R` name, identity unchanged. Onto a taken path: `refused error=183` (`ERROR_ALREADY_EXISTS`), nothing replaced.
- File Explorer's Recycle Bin view (`Shell.Application` `Namespace(10)`): after the call the entry shows (name without extension, `w9a-normal`, path the `$R` file). After the rename back the entry does NOT show (the `$I` record is left as it is). After the rename again it shows again.
- File Explorer's Restore (`InvokeVerb("undelete")`) after a Redo: the first run did not invoke it (the view gives the name without its extension; the script matched the full name). In the second run a leftover entry of the same name from the first run was still in the Recycle Bin, so Restore found the path taken and **showed a "Replace or Skip Files" dialog** in the VM; the script's child process was stopped by hand. So: File Explorer's Restore onto a taken path asks with a dialog; Restore after a Redo onto a free path was not shown cleanly (one restore did put the file back at the path, the second raised the dialog). Not needed further while item 2 stands failed.
- Sound: no sound is expected from the call (Windows has no sound event for sending to the Recycle Bin); the "Replace or Skip Files" dialog above came from File Explorer's Restore, not from the call. VM B's audio was not checked.

## What was built

- `UndoFormat.cs`: the kind `trash` (`UndoOp.Trash`) is known; readable only with path's rules, an absolute `resultingPath` (`Path.IsPathFullyQualified`), an `identity` `{size, fileNumber, modified}` (whole numbers, no other key), and no `from`, `to`, `target`, `sha`, `listingSha` or blob. A whole op (`IsWhole`), so `WholeOpsStandAlone` keeps every other op off its path.
- `UndoFileIdentity.ReadingAt`: absent, a file with its identity, not a file (a folder or a link), unreadable; the item opened for its attributes only, never followed.
- `UndoCheck.TrashPairState`: the ONE judgement, used by the plan (`WholeStateOf`) and by the swap's re-check just before the rename (`UndoSwap.SwapAWholeOp`, `RenameTrashed`). File Explorer's Restore (that very file at the path, the Recycle Bin place free) is "as before": Undo passes over it.
- Undo: one rename, Recycle Bin place onto the path, never replacing, the path's missing parent made (UndoSwap's writing calls 28 to 29). Redo: one rename back onto the same place, never a second call.
- `UndoDoor.PerformTrashing(path, draft, bin)` (`UndoTrashOp.cs`): refusals before the lock (a folder or link: notReadable; nothing: changedSince; unreadable: cannotTellNow); inside the lock the identity read again, the size check (`LimitFor` null, or the length longer than the limit: `NoRecycleBin`, no call), the call, the op read back, then the begin, then `applied`. A call that fails throws its own error unchanged (captured inside the lock, rethrown outside it). A place the op cannot hold (unreadable, inside the working folder, or not the very file there): renamed back, notReadable. A begin that cannot be written: renamed back, couldNotRecordTheStep. A rename back that fails: `InTheRecycleBinWithoutAStep` with `ResultingPath`.
- `IUndoRecycleBin` is the seam; `UndoSystemRecycleBin` is the shell's call and the registry read of step 0 (on an STA thread of its own); no test names it (`grep -rn UndoSystemRecycleBin windows-app/Plantoir.Tests` finds nothing). The tests' stand-in, `UndoStandInRecycleBin`, is in the test project.
- Ledger: the eight `UndoTrashCases` rows removed (equal to the contract's names byte for byte, checked by script); `Reason899U5` left as it was. The reader is `UndoOpKindsContractTests.EveryTrashCase` (a theory over `undo.trashCases`, `StillNamed` and `Holding`).
- `UndoDoorTests`' unknown-kind example is `notAKind`.
- Recovery: a `trash` op does NOT count as a change of a file in place for shadow's tidy (`ChangesOnlyFilesAndMoves` unchanged), as the mac's `changesOnlyFilesAndMoves` leaves `trash` out.

## Runs (VM B, `vm-tools/win-proof.sh`, no must-fail rows)

- Tests first c9a009f39 (the door a stub that refuses every trash): `RED-CHECK 20 failed of 142 at c9a009f39 RED Plantoir.Tests.UndoTrashOpTests.ADriveWithItsRecycleBinOffIsNeverHandedToTheCall Plantoir.Tests.UndoTrashOpTests.RedoWithTheRecycleBinPlaceTakenIsChangedSince ...` (UndoTrashOpTests and UndoOpKindsContractTests' trashCases rows).
- Head fc5c47832, 101 classes (the eight of the brief, UndoStackContractTests, NamedGapLedgerTests, CourseSettingsHeldFileTests, and every source-scan class): `CLASSES 1929 passed of 1929 (0 failed, 0 skipped)` (5c2b44e97 before it: 1928 of 1928).
- Must-fail rows: `vm-tools/guest/899-w9a-mustfail.json`, 8 rows, each `old` found exactly once at fc5c47832 (by script); none run by me.

## Review fixes (2026-12-16, Win-7 fix writer)

Started 00:19, **hard stop 01:29**. Review: `vm-tools/briefs/2026-12-15-review-win-7.md` (MEDIUM 1, LOW 2 to 4). Tests first 9e46614d1; fix 319492d82; stand-in for R5 4c04b7d84.

- **MEDIUM 1, Group Policy.** Sources: Microsoft's Policy CSP page `learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-admx-windowsexplorer` (`NoRecycleFiles`, "Do not move deleted files to the Recycle Bin"; `RecycleBinSize`, "Maximum allowed Recycle Bin size", "Limits the percentage of a volume's disk space that can be used to store deleted files", "applied to all volumes"; both "Registry Key Name `Software\Microsoft\Windows\CurrentVersion\Policies\Explorer`", ADMX `WindowsExplorer.admx`), and VM A's own `C:\Windows\PolicyDefinitions\WindowsExplorer.admx` (`vm-tools/guest/899-w9a-policy-check.ps1`, read-only), word for word: `<policy name="NoRecycleFiles" class="User" ... key="Software\Microsoft\Windows\CurrentVersion\Policies\Explorer" valueName="NoRecycleFiles">` and `<policy name="RecycleBinSize" class="User" ... key="Software\Microsoft\Windows\CurrentVersion\Policies\Explorer"> ... <decimal id="RecycleBinSizeSpin" valueName="RecycleBinSize" maxValue="100"`. Both definitions are `class="User"` (HKCU); the same key under HKLM is read too, as the review asks, since it costs nothing and can only answer NoRecycleBin (not cited as honoured by Explorer). Both keys absent on VM A now. Built: `UndoRecycleBinLimit.For(path, settings)`: if either value is present under either hive (any value, `0` included: no guessing what a disabled policy or a percentage comes to), the limit is null, `NoRecycleBin`, before the shell is called. Read through `IUndoRecycleBinSettings` (the system's `UndoSystemRecycleBinSettings`, a test's `UndoStandInRecycleBinSettings`): no test reads or sets the real registry. No policy was set in any VM.
- **LOW 2.** The sink's refusal is checked before `PerformOperations`' result and thrown as `UndoNoRecycleBinException`; the door catches it as `NoRecycleBin` (one outcome, Round 15 ruling 1), nothing recorded.
- **LOW 3.** `UndoSystemRecycleBinSettings.VolumeOf` opens the file and reads `GetFinalPathNameByHandleW(..., VOLUME_NAME_GUID)`. VM A, a file of our own, directly and through a junction of our own (both removed, `left: False`): `direct: \\?\Volume{14866f29-...-7964e2cf5c35}\Users\...\real\a.zip`, `through junction: \\?\Volume{14866f29-...}\Users\...\real\a.zip` (the junction resolved), C:'s volume the same GUID. A junction onto ANOTHER drive was not measured (it needs an attached disk); the test pins only that the limit is the volume the settings name.
- **LOW 4.** R5 re-aimed: the mutation reads a folder as a file in `UndoFileIdentity.ReadingAt`, and the stand-in Recycle Bin now moves a folder too, so the door is seen recording it (no null crash).
- New tests: `ARefusedDeleteForGoodIsNoRecycleBin`, `APolicyOnTheRecycleBinMeansNoLimitIsTrusted` (4 rows: user and machine, each value), `APolicyOnTheRecycleBinIsNeverHandedToTheCall`, `TheLimitIsTheVolumeThatHoldsTheFile` (a pin, green at the tests-first commit too).
- Must-fail: R5 re-aimed; R9 (no policy read), R10 (the machine's policy not read), R11 (a refused delete for good thrown) added; 11 rows, each `old` found once (by script); none run by me.
- Runs (VM A, `win-proof.sh`, label `w9a-win7-fix-1`): tests first 9e46614d1 `RED-CHECK 6 failed of 23` (the four policy rows, `ARefusedDeleteForGoodIsNoRecycleBin`, `APolicyOnTheRecycleBinIsNeverHandedToTheCall`); head 4c04b7d84, the 11 classes of the proof line: `CLASSES 722 passed of 722 (0 failed, 0 skipped)`.
- Set aside: a working folder reached through a junction onto another drive was not measured (no second drive attached); the handle read is what the system documents for it.

## For the director

- PC suite only (Windows-only; no `contracts/`).
- `UndoWriterScanTests`: the brief expected `UndoTrashOp.cs` named with one call. It holds none the scan counts (the shell's `DeleteItem` and the put-back through `UndoSwap.Rename`, `MoveFileExW`, are not in the scan's patterns), so it is not listed; listing it with 1 would fail the scan.
- Shadow mode: the door refuses in either mode when the list cannot take the step (as `Perform(UndoOpsDraft)` does on Windows); the mac's U5b shadow path (trash without a record) is W9c's, with its caller.
- `UndoTrashOpTests` has 16 tests: the mac's eleven, nothing at the path refused, the size check's three, and (added after the tests-first commit, for must-fail row 2) a file that comes to the path just before Undo's rename is never replaced.

## Parked

None.

## Set aside

- The shell makes room in a full Recycle Bin by deleting OLDER items for good (measured above): how a teacher reaches it: Delete Backup of a large backup with a nearly full Recycle Bin; what goes wrong: an older item in the Recycle Bin (perhaps another backup) is gone for good, as with any delete in File Explorer. Plantoir's own file is kept.
- A drive whose `MaxCapacity` was never written (a drive just plugged in, before anything was sent to any Recycle Bin): how: Delete Backup there as the very first delete since the drive appeared; what goes wrong: the no-Recycle-Bin question is asked although the drive has one.
- A volume whose Recycle Bin gives back a place on another drive (the brief's): not reached.
- A crash between the call and the begin line (the brief's): the file is in the Recycle Bin with no step; File Explorer's Restore still works.
