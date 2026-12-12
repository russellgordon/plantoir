# #912 E: `.shared-media` is marked Hidden when Plantoir makes it

Russell's ruling of 2026-12-12, round 4: "#912 sweep (`.shared-media` on Windows): Yes, marked hidden when Plantoir makes it."

## Base

`origin/dev` 1a9a99139. Branch `issue/912-E-the-store-folder-is-hidden-when-made`. Tests first 63e9f5879; product d29d13069.

## Built

- `SharedMediaStore.MakeTheStoreFolder(string storeFolder)` (`Plantoir.Core/SharedMedia/SharedMediaStore.cs`, under "the disk"): when the folder does not exist it is created, then `File.SetAttributes(… | FileAttributes.Hidden)`, adding to its attributes; `IOException` or `UnauthorizedAccessException` from the mark is caught and the folder stays as made. An existing folder is left alone (returns at once). One-line comment says why (the Mac hides it by its leading dot; Russell's ruling of 2026-12-12).
- `CreateStoreFolders` calls it first, before `files`, `lists` and `pending`.
- `Keep` calls it before `Directory.CreateDirectory(group)` (a no-op whenever the store is there, which it always is after `CreateStoreFolders`; it closes the path where the store vanished between the two).
- `SharedMediaLock.Shared(…, creatingFolder: true)`: when the lock's folder is named `.shared-media` (`SharedMediaNames.StoreFolder`) it goes through `SharedMediaStore.MakeTheStoreFolder` first; the existing `Directory.CreateDirectory` of the lock's folder stays after it (a no-op then, and the folder of any other lock path as before). So the lock file's own writer count is unchanged.
- `UndoWriterScanTests`: `SharedMediaStore.cs` 6 to 8 writing calls (the store's `CreateDirectory` and the `SetAttributes` mark), its reason extended with "(the store folder marked Hidden when Plantoir makes it, #912 E)". The scan is meant to change with a new writing call; no other row moved.

## Every place that can make the store

- `SharedMediaStore.cs` `MakeTheStoreFolder`: `Directory.CreateDirectory(storeFolder)`, the function itself.
- `SharedMediaStore.cs` `CreateStoreFolders`: `FilesFolder`, `ListsFolder`, `PendingFolder` (each would make the store implicitly); after `MakeTheStoreFolder(StoreFolder)`. Reached from `WriteSmallBackup` (step 0) and `KeepForUndo`.
- `SharedMediaStore.cs` `Keep`: `group` under `files`; after `MakeTheStoreFolder(StoreFolder)`.
- `SharedMediaLock.cs` `Shared`: the lock's folder, the store; after `SharedMediaStore.MakeTheStoreFolder(folder)` when its name is `.shared-media`.
- Not the store: `SharedMediaStore.cs` `courseBackupsFolder` (beside the store); `SharedMediaRestore.cs` `payload` and `folder` (the unpacked course in staging). The restore's lock passes `creatingFolder: false`; the sweep's `ExclusiveIfFree` and `RecordTurn` create no folder (`Take` opens the file only), and the sweep returns at once when there is no store.
- No file in `Plantoir.Core` outside `SharedMedia/` names the store folder (test 6 checks it).

## Readers checked

- `Workspace.FindBackups`: `Directory.EnumerateDirectories(backupsRoot)` with no options skips nothing (compatible enumeration, `AttributesToSkip = 0`); `.shared-media` is listed as before and holds no backup-shaped file. Test 5 holds it.
- `SharedMediaStore.Sweep.cs` `NamesIn` / `NamesInOrNone`: enumerate inside the store, whose children are not marked; unchanged.
- `SharedMediaStore.Restore.cs` and `SharedMediaRestore`: open files by path inside the store; Hidden on the parent changes nothing. Test 5 restores through `CourseRestorer.RestoreWholeCourseFrom` with `PicturesNotPutBack` empty.
- `GradedFolderChoices.cs` 251 (skips Hidden): walks a course folder, never `_backups`.
- `HeldFiles.cs` 192/201, `UndoSwap.cs` 725 to 764 and 1082: their own files in a course or staging, never the store.
- `UndoHarness/W7Runs.cs` 126: counts Hidden files in a course folder; not the store.
- Every `EnumerationOptions` in `Plantoir.Core` that skips Hidden (BuildFreshness, ReferenceLock, RestoreSwap, CourseRestorer, ObsidianFigureAddOns): all walk a course or staging, none `_backups`.
- `Plantoir.Tests/UndoWriterScanTests.cs` 146 to 151 ("the hidden store") and `contracts/file-formats.json` 1777 ("hidden") are now true on Windows; unchanged.
- `CourseRestorer.DeleteTree` / `Directory.Delete`: Hidden on a folder does not block deletion (only ReadOnly does).

## Tests first, red

New `Plantoir.Tests/SharedMediaStoreHiddenTests.cs` (on `SectionSwapFixture`, every attribute cleared in tear-down). Expected on the base with the tests: 1 `TheFirstSmallBackupMakesTheStoreHidden` RED (the store is not Hidden), 2 `KeepingForUndoMakesTheStoreHidden` RED, 6 `NoPathMakesTheStoreUnmarked` RED (no `MakeTheStoreFolder`); 3 `AStoreThatAlreadyExistsKeepsItsAttributes`, 4 `OnlyTheStoreFolderIsMarked`, 5 `AHiddenStoreIsReadAsBefore` green guards. Seen in VM B on 63e9f5879 (built after the full fetch, BUILD-EXIT 0): 3 failed of 6, exactly tests 1, 2 and 6; 3, 4 and 5 passed.

## Runs

VM B only, behind its lock; `912-w8a-full-fetch.ps1` first. Class script `vm-tools/guest/912-e-classes.ps1`: the 15 named classes plus every class in the 80 source-scan files (102 class names; the new test file is itself a source-scan file). No UI class, no whole suite, no gate, no app (teacher's order for this run: no UI tests; the brief names none). Full fetch: FULL-FETCH-EXIT 0, BUILD-APP-EXIT 0. Head 5c9203ab0: 1240 passed of 1240, 0 failed, 0 skipped (5 m 46 s).

## Must-fail rows

`vm-tools/guest/912-e-mustfail.json`, ASCII, each `old` occurs once in `SharedMediaStore.cs` (counted: 1, 1, 1). Not run by the writer.
- R1: the mark replaced by a read: tests 1 and 2 red.
- R2: the existence check removed: test 3 red.
- R3: `CreateStoreFolders` no longer calls `MakeTheStoreFolder` first: tests 1, 2 and 6 red.

## HIG

- Apple HIG, File management: "Hide file extensions by default, but let people view them if they choose." The same stance as the store: Plantoir's own machinery is hidden by default, still reachable with "Show hidden items".
- Microsoft Learn, File Attribute Constants: `FILE_ATTRIBUTE_HIDDEN`: "The file or directory is hidden. It is not included in an ordinary directory listing."
- No control and no sentence a teacher reads are added.

## For documentation 12

`documentation/12-windows-app.md` 7330 to 7339 (stale per the sweep) should say Windows marks `.shared-media` Hidden when it makes it, an existing one keeps its attributes (the director's).

## Set aside

- A `.shared-media` brought in by OneDrive from a Mac stays visible: a teacher syncs a Mac working folder to Windows; they see and could delete it (already told to Russell, agreed).
- A teacher who unhides it by hand: Properties, untick Hidden; it stays visible, Plantoir never marks it again (exists already).
- A working folder on a drive that does not keep the Hidden attribute: the mark is caught and dropped; the folder stays visible as today.
- The store deleted while Plantoir runs and remade by the next backup: it is remade Hidden (no new behaviour; noted only).

## Parked

None.

## Self-check

1. Tests-first commit 63e9f5879 built in VM B after the full fetch, before push.
2. `git grep -n "FileAttributes.Hidden" -- windows-app/Plantoir.Core/SharedMedia`: one place (`MakeTheStoreFolder`).
3. `git diff --stat origin/dev -- contracts mac-app`: empty.
4. Must-fail rows ASCII, each `old` once.
5. No sentence a teacher reads added; edge cases only in "Set aside".
