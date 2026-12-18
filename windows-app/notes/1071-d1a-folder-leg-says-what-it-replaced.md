# #1071 D1a (Windows): deploy.ps1's folder leg says what it replaced, and keeps it

Started 08:06 on 2026-12-18; hard stop 09:21 (75 minutes). Branch `issue/949-d1a-folder-leg-says-what-it-replaced`, base 7850b40e9 (D2c's head). Tests first: 0287064c8. Piece: 2f8b30e81.

## What landed

- `deploy.ps1` takes `--keep-replaced-in <dir>` (and `--keep-replaced-in=<dir>`), the `--` spelling of its other flags. A relative `<dir>` is taken from the working folder, as `--to-folder` is.
- The folder leg's copy is now `Copy-SiteToFolder` (between `# BEGIN Copy-SiteToFolder` and `# END Copy-SiteToFolder`): before the copy it compares the site with the section folder; with the flag it copies into `<dir>` every file the copy will replace or remove and makes every folder it will remove; then the same `robocopy … /MIR /NFL /NDL /NJH /NJS /NP`; then the line.
- The line, printed right after `Record-PublishedPages`: `PLANTOIR_DEPLOY_REPLACED: {"destination":"local_folder","before":null,"after":null,"kept":<dir or null>,"added":[files..., then folders deepest first]}`. `kept` is null without the flag, or when keeping failed (any exception); the deploy goes ahead. Paths in `added` are relative to `section<N>`, `/` between names, as the Mac's. The line is pure ASCII: every character outside printable ASCII is written `\uXXXX`, so non-ASCII names survive any console code page. Without the flag nothing is kept and the copy is today's.
- Hidden from the console by the existing machine-line rule (`PLANTOIR_DEPLOY_REPLACED:` is already a `machineLines` case); no app code changed.

## Comparison, not robocopy /L (the brief's "measure which")

Chosen: a PowerShell comparison by robocopy's own rule for `/MIR` (a file is copied when new or when its size or last-write time differs; whatever is in the destination and not in the site is removed; names compared without case, as Windows does). Not robocopy's `/L` listing: its class words ("New File", "*EXTRA File", "Newer") are printed in Windows' display language, so parsing them would break on a French or German Windows. Measured, not assumed: `AddedFilesThenFoldersDeepestFirstAreListed` checks each listed path is really in the destination after the mirror, and the removed tests check what the mirror took away matches what was kept. A same-size, same-time file robocopy skips is not kept: its content is unchanged, so nothing is lost.

## Keeping that fails

A folder's read-only attribute does not stop Windows writing inside it, so the test's failing place is a file at `<dir>`'s path (making the folder fails). A folder denied by its permissions fails the same way (an exception), not tested separately.

## PowerShell 5.1 and 7

The test runs the lifted block through `powershell.exe` (5.1), and also through `pwsh.exe` if one is on PATH. Whether VM A has `pwsh` is not known from here: if it has none, PowerShell 7 is UNPROVEN (the code uses nothing 7-only or 5.1-only: `[IO]` calls, `New-Object` generics, no `??` or ternary).

## Tests and runs

- New: `DeployFolderLegSaysWhatItReplacedTests` (a replaced page kept; a removed page and folder kept and gone from the destination; added files then folders deepest first; no flag, `kept` null and nothing kept; keeping fails, `kept` null and the deploy goes ahead; the leg takes the flag and prints the line after `Record-PublishedPages`). Paths hold spaces, brackets and `é`.
- Run with it: `PublishedPagesRecordTests`, `ReferenceLockTests` (robocopy lines), `ContractTests`, `PublishAndLauncherContractTests` (flag idioms), `UndoWriterScanTests`, `NamedGapLedgerTests`, `ARefusedCopyTests`, `BuildOutputLocationTests`, `DeployedFolderShowsTests`, `UndoDeployStepRecordTests`.
- `d1a-1` (VM A, 2f8b30e81, all eleven classes): 145 passed of 146, 0 failed, 1 skipped (the proof prints no per-class detail; the skip is not this class, see d1a-2).
- `d1a-2` (VM A, 2f8b30e81, the new class alone): 6 passed of 6.
- RED at 0287064c8 not run by the writer: left to the clerk (`--red 0287064c8 --red-classes DeployFolderLegSaysWhatItReplacedTests`); at that commit the block's markers do not exist, so every run test fails its marker assert.

## Must-fail rows

`vm-tools/guest/1071-d1a-mustfail.json`, 6 rows, each `old` found exactly once at 2f8b30e81 (checked by script): kept after the copy (1), a removed page not kept (2), `added` without folders (3), keeping failing stops the deploy (4), folders shallowest first (5), the leg prints no line (6).

## Files changed outside windows-app/

- `deploy.ps1` (the Mac's `AppRulesContractTests.swift` and `ToolchainFingerprintTests.swift` read it: the Mac gate is owed on this tree). Nothing in `scripts/`, so no Windows pre-check.

## Set aside

- A name that is a file in the site and a folder in the section folder (or the reverse): robocopy's mirror replaces it; the comparison keeps nothing for it. Trail line: the deploy's `PLANTOIR_DEPLOY_REPLACED:` line lists the path under `added` while `kept` holds no copy.
- The section folder changed by another program between the comparison and the copy: what is kept may miss that file (the Mac's same case).
- Keeping that fails part way (a full disk): `kept` null, the deploy goes on, files already kept stay until D3a prunes the place (the Mac's same case).

## Questions for Russell

- none.

## Fix round (review `2026-12-18-review-1071-d1a.md`: MEDIUM 1, LOW 1 to 3)

Started 08:26; hard stop 09:26. Tests first: 890344cec. Fix: 140bddb6e.

- MEDIUM 1, fixed: the two folder walks are in their own try. If a walk fails (a subfolder that cannot be listed, a path too long for 5.1, a folder taken away during the walk), nothing is kept, `kept` is null, `added` is `[]`, and robocopy copies as it did before D1a, with or without the flag. Test: `AFolderThatCannotBeReadStillDeploysWithKeptNullAndNothingAdded` (a stand-in `Get-FolderEntries` that throws, defined after the lifted block; with and without the flag).
- LOW 1, fixed: every test runs the block under `$ErrorActionPreference = 'Stop'`, as deploy.ps1's line 3 does.
- LOW 2, fixed: `KeepingThatFailsPartWayLeavesKeptNullAndTheDeployGoesAhead` puts a read-only file where one kept file would go, so keeping stops part way. Files kept before the stop stay in the place (set aside, above).
- LOW 3, fixed: a relative `--keep-replaced-in` is resolved by `Resolve-PublishFolder`, as `--to-folder` is. A partly written place (`C:` alone, `\x`) gives nothing kept and `kept` null.
- Must-fail: row 7 added (the catch rethrows). Row 1's `old` moved with the edit (`if ($keepIn)` is now `if ($keepIn -and $compared)`) and was fixed to match. Rows 2 to 6 are unchanged. All 7 finds occur exactly once at 140bddb6e.
- Run `d1af-1` (VM A, 140bddb6e, the eleven classes): 147 passed of 148, 0 failed, 1 skipped (the same skip as d1a-1; this class now has 8 tests).
