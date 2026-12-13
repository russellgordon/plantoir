# #899 W9a (Win-7): a file sent to the Recycle Bin is one op: STOPPED AT STEP 0

Started 15:57, hard stop 17:27 (2026-12-13). Base `origin/dev` 4772789b3. Branch `issue/899-w9a-a-file-sent-to-the-recycle-bin-is-one-op`.

**Outcome: step 0 item 2 failed. Nothing was built.** No test, no door, no ledger change, no must-fail rows. By the brief ("If any of 1 to 3 cannot be shown, stop at step 0") the line moves on to Win-12; Win-8 to Win-11 wait on a ruling (below).

## Step 0 findings (VM B "Windows 11 B", dev snapshot, never the PC)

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

## Parked question (for Russell; not asked tonight)

When a backup is too big for the Recycle Bin, Windows deletes it for good without asking, unless Plantoir lets Windows show its own "delete permanently?" box. Should Plantoir (a) let Windows show that box, (b) check the size against the Recycle Bin's limit first and treat it like a drive with no Recycle Bin (the no-Recycle-Bin question's words), or (c) something else? Recommendation: (b), with a proof run in a VM that the size check matches what the shell does (the limit is `MaxCapacity` in MB per volume under `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\BitBucket\Volume\{guid}`; where it is absent, the default percentage is a fact still to check).

## Set aside

- None beyond the brief's two (a Recycle Bin that gives back a place on another drive; the app stopped between the call and the begin line), neither reached.
