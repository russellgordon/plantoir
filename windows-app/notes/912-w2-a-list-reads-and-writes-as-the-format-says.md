# #912 W2 (Windows): a list reads and writes as the format says

## Base

`origin/issue/912-w1-the-sweep-decides-as-the-contract-says` at a6cce7289. Tests-first commit 72cb5ed6d; product commit after it.

## Mac files copied

- `mac-app/QuartzTeachers/Models/SharedMedia/SharedMediaList.swift` 1 to 295 (`SharedMediaList`, `MediaFile`, `MediaFolder`, `Problem`, `encoded` 118, `decoded` 155, `isSafeMediaPath` 246, `pathParts` 266, `isChecksum` 282) into `Plantoir.Core/SharedMedia/SharedMediaList.cs`; 345 to 425 (`SharedMediaHold.encoded`, `decoded`) into `SharedMediaHold.cs`; 427 to 445 (`SharedMediaDates`) into `SharedMediaMoments.cs`.
- `SharedMediaStore.swift` 268 to 316 (store, `files`, `lists`, `pending`, `.lock`, `sweep-<computer>.json`), 349 to 378 (`isSmallBackupName`, `smallBackupNameBehindPlaceholder`, `fileURL(forChecksum:)`) and the list names at 511, 522, 982, 1175, 1238 to 1260 into `SharedMediaNames.cs` (one function per name to make it, one to recognise it).
- Tests: `SharedMediaContractTests.swift` 19 to 46 (the `small` and `behindPlaceholder` half; `listedAs` and `readByOlderVersions` are W11's) and 288 to 304; `SharedMediaStoreTests.swift` 490 to 525 and 911 to 918 into `Plantoir.Tests/SharedMediaListContractTests.cs`.

## Where C# differs

- JSON escaping: `System.Text.Json` with `UnsafeRelaxedJsonEscaping`, so non-ASCII is written raw UTF-8 and `/` unescaped (the mac writes `\/`); the same JSON either way. Keys sorted with `StringComparer.Ordinal` (all ASCII, so the mac's `.sortedKeys` order).
- Paths: split and judged on the UTF-16 code unit `/` (the mac: the UTF-8 byte). `/`, `\` and NUL are one unit in both, so the parts and refusals agree; never normalised, never by text element.
- Mode: written 420 for a file and 493 for a folder (the format's example), ignored when read, so the record carries none (the mac keeps what it reads).
- Moments: `DateTimeOffset`, `TryParseExact` with exactly `yyyy-MM-ddTHH:mm:ss.fffZ` and `yyyy-MM-ddTHH:mm:ssZ`, invariant culture, UTC.
- Problems: one `SharedMediaListException` carrying the mac's five cases (`SharedMediaListProblem`) and what each names; program words, for the trail only.
- Size: any JSON number, as the mac's `NSNumber.int64Value` (a fraction truncates); pid: a JSON integer truncated to 32 bits, as the mac's `Int32(truncatingIfNeeded:)`.
- `SharedMediaList` and `SharedMediaHold` define their own equality (files and folders in order; checksums as a set), as the mac's `Equatable`.

## Runs

VM B (`winvm.sh --vm B`), `vm-tools/guest/912-w2-classes.ps1` (W1's script with W2's classes).

- Tests-first 72cb5ed6d (before push): `Plantoir.UiTests` build exit 0; tests built; `SharedMediaListContractTests` 7 failed of 8 (every test but the scan, on the stubs' `NotImplementedException`). `TheFolderUsesNoTextElementOrNormalisation` passes there: the folder holds none of the tokens, and it guards the rule from here on. The app build failed on the Visual C++ runtime (#965); `refetch-runtime.ps1` was run in VM B after it.
- Product 426c8dbc6: app build 0, UI test build 0; `SharedMediaListContractTests` 8 of 8, `SharedMediaSweepRuleContractTests` 41 of 41, `FileFormatContractTests` 7 of 7, `BackupsContractTests` 3 of 3, `NamedGapLedgerTests` 8 of 8, `DialogTitleScanTests` 7 of 7, `UndoWriterScanTests` 5 of 5, `UndoOpKindsContractTests` 78 of 78, `FolderRenameButtonsTests` 18 of 18.
- Contract cases now run here: `list.example` (round trip), the 5 `list.unsafeExamples`, the 7 `nameCases` (`small` and `behindPlaceholder`).

## Must-fail rows

`vm-tools/guest/912-w2-mustfail.json`, not run by the writer. `grep -c` of each `old` in its file: 1, 1, 1, 1, 1. ASCII only.

- R1 (the backslash refusal dropped from `IsSafeMediaPath`): `APathIsSplitOnTheSlashOnly` red (`Media/a\` + combining mark becomes safe), and `AListThatPointsOutsideMediaIsRefused`.
- R2 (`PathParts` splits on `\` too): `APathIsSplitOnTheSlashOnly` red (the backslash path's parts become three).
- R3 (`RequireFormat` accepts any number): `AHoldReadsAndWritesBack` red (a hold of format 2 is read), and `TheFormatsExampleListReadsAndWritesBack` (its format-2 row).
- R4 (`IsChecksum` accepts upper-case hex): `TheFormatsExampleListReadsAndWritesBack` red (its upper-case row decodes).
- R5 (`Read` accepts only the millisecond form): `AMomentIsReadWithOrWithoutMilliseconds` red.

## For documentation 12

- W2: the store's lists (backup, pending, Undo) are read and written by `SharedMediaList` and `SharedMediaHold` in `Plantoir.Core/SharedMedia`, judged by code unit and never normalised; the contract's example, its 5 unsafe examples and the 7 `nameCases`' `small` run in `SharedMediaListContractTests`.
- The store's names are each made and recognised by one function in `SharedMediaNames`; nothing calls them until W5 to W7, and `BackupItem.From` still lists no small backup (owed item 1, W11).

## Self-check

1. Tests-first commit 72cb5ed6d built in VM B (tests and UI tests) before push.
2. Test 8's scan clean on both commits.
3. `git diff --stat origin/issue/912-w1-the-sweep-decides-as-the-contract-says -- windows-app/Plantoir.Core/Models` empty (`BackupItem.cs` untouched).
4. Must-fail rows ASCII, each `old` once.
5. No string a teacher reads added (`SharedMediaListException`'s message is program words for the trail).
6. No timed wait; no interim sentence; nothing outside `Plantoir.Core/SharedMedia/`, the new test and these notes changed.

## Parked

- A list path holding an unpaired UTF-16 surrogate (a broken name on disk): the mac's UTF-8 cannot carry one; Windows would write it escaped. How a teacher reaches it: a Media file with a damaged name on NTFS, then a small backup. Refuse it in the walk (W4) or leave it?
- A moment written with an offset (`+01:00`) or with other than three fraction digits: the mac's `ISO8601DateFormatter` may read one; Windows reads only the two forms the format names. Neither app writes either; can be reached only by a hand-edited list. Leave as is?
- `SmallBackupNameBehindPlaceholder` is the mac's iCloud rule copied as it is; OneDrive's placeholder keeps the file's own name, so no Windows form is built. Is any other Windows sync placeholder name to be counted?
