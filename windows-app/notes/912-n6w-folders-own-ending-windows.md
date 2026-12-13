# #912 night-6w (Windows): a Media folder that cannot be read gets its own ending

Brief: `vm-tools/briefs/2026-12-12-night-6w-folders-own-ending-windows.md`. Ruling: `2026-12-12-RULINGS-pm.md` round 5, "A folder inside Media that cannot be read", "Folder's own ending (Recommended)", "(File Explorer on Windows)", letter for letter. The Mac twin is night-6 (`912-n6-folders-own-ending.md`).

## Base

`origin/issue/912-n6-folders-own-ending` cd62f11e2 (holds `origin/dev` 3b31a91e7; `origin/dev` still 3b31a91e7 at hand-back, so no merge was needed). Branch `issue/912-n6w-folders-own-ending`.

## Built

- `SharedMediaProblemCase.MediaFolderUnreadable`, after `MediaUnreadable` (the Mac's order), its factory `SharedMediaProblem.MediaFolderUnreadable(path)`, and its `Message`: `SharedMediaWording.MediaFolderUnreadableOnWindows` filled with the path.
- `SharedMediaWording.MediaFolderUnreadableOnWindows`, byte for byte the contract's `mediaFolderUnreadableOnWindows`; `TemplateFor("mediaFolderUnreadableOnWindows")` returns it.
- `SharedMediaWalk.cs` 120: a folder that cannot be listed throws `MediaFolderUnreadable(relativePath)`. The path stays as the walk gives it ("Media/unit 2"), in both places.
- Unchanged: the file sites (`SharedMediaWalk.cs` 140, `SharedMediaStore.cs` 214 and 370) still throw `MediaUnreadable` with pm-1's sentence; Restore's walk (`SharedMediaStore.Restore.cs` 236 to 243) still catches `SharedMediaProblem` and returns null, so no sentence reaches a teacher from it.
- The Mac-only key `mediaFolderUnreadable` ("in the Finder"): skipped, not mapped. `SharedMediaWordingContractTests` holds it in `MacOnlyKeys`, and `EveryStoreSentenceIsTheContractsWording` asserts that `TemplateFor` returns null for it (a Windows template for it would be a fault). Why: a constant holding "in the Finder" kept only for the pin would be a Windows string no Windows code may show, and the next reader could wire it in; skipping it keeps "Finder" out of the Windows code altogether, the way the file already sets aside `NotReadKeys` and `BackUpNowKeys`. The count pin is 21.
- Embedding surfaces (pm-1 review's LOW 1 list: `AssistWorkspace.cs` refusals, `MenuBackup` trail line, `UnitWordRenamer`, `CopyAPageDialog`) show `problem.Message` as before; none rewords, each now shows the folder's ending for a folder.

## Tests first, red

Commit `5dad85cda` (the case, its factory and an empty constant exist only so it compiles). Red tests:
- `SharedMediaWordingContractTests.AFolderThatCannotBeReadGetsItsOwnEnding` (new): the constant is the contract's, filled for "Media/unit 2": the quoted path twice, "in File Explorer" once, one blank line, no "Finder".
- `SharedMediaWordingContractTests.EveryStoreSentenceIsTheContractsWording` (count 21, Mac-only key skipped) and `EveryProblemsSentenceIsItsTemplateFilled` (the new case sampled).
- `SharedMediaWalkTests.AFolderThatCannotBeListedIsNamed` and `BackupDoorTests.ARefusedCopyThrowsTheStoresSentenceAndPublishesNothing`: the locked folder gives `MediaFolderUnreadable` and the new sentence.
- Guard, green before and after: `BackupDoorTests.AHeldPictureStillSaysTheFilesSentence` (a Media picture held with `FileShare.None` still gives `MediaUnreadable` and pm-1's sentence).
- `BackUpNowCouldNotBeSavedTests.OneOf` gains the case.

## Runs

VM B through `win-proof.sh vmb 912-n6w-classes 3e2f83516 <classes> --red 5dad85cda` (summary `vm-tools/runs/912-n6w-classes.proof.txt`), once. Classes: `SharedMediaWordingContractTests`, `SharedMediaWalkTests`, `BackupDoorTests`, `BackUpNowCouldNotBeSavedTests`, `BackUpNowHeldFileTests`, `LinksChecklistRefusedCopyTests`, `ContractTests`, and every source-scan class (`git grep -l 'RepositoryRoot, "windows-app"' -- windows-app/Plantoir.Tests`).

- Red at `5dad85cda`: 5 failed of 23 in the three red classes: `SharedMediaWordingContractTests.EveryProblemsSentenceIsItsTemplateFilled`, `.EveryStoreSentenceIsTheContractsWording`, `.AFolderThatCannotBeReadGetsItsOwnEnding`, `SharedMediaWalkTests.AFolderThatCannotBeListedIsNamed`, and `BackupDoorTests.ARefusedCopyThrowsTheStoresSentenceAndPublishesNothing`; the guard green.
- At the head: 1205 passed of 1205 (0 failed, 0 skipped); tree clean after.
- `FETCH-RUNTIME-EXIT 1` and `BUILD-APP-EXIT 1`: the parked VM's runtime refetch, as in night-1w's runs; the test project built (exit 0). The full fetch (`912-w8a-full-fetch.ps1`) was not run separately: `win-proof.sh` parks VM B back to its snapshot, which would undo it, and the test classes do not need the app's runtime.

## Must-fail rows

`vm-tools/guest/912-n6w-mustfail.json`, 2 rows, ASCII, each `old` found exactly once at the head (checked by script); not run here (the clerk's): (1) the walk's folder throw back to `MediaUnreadable`; (2) "in the Finder" in the Windows constant.

## HIG

Text only; Windows copies the Mac's sentence. The lines night-6 quoted (HIG Alerts and Writing, read live 2026-12-12) hold: "If you need to add an informative message, keep it as short as possible, using complete sentences, sentence-style capitalization"; "When an error message is necessary, display it as close to the problem as possible, avoid blame, and be clear about what someone can do to fix it." No control added.

## For documentation 12

On Windows, a safety copy stopped by a folder inside the course's Media folder that cannot be opened now says the reason, a blank line, then "Wait for the working folder to finish syncing, then try again. If it happens again, open the folder "Media/unit 2" in File Explorer to check that it can be opened." A picture that cannot be read still says pm-1's sentence.

## Set aside

None beyond night-6's (the ruling's example says "unit 2"; the code says "Media/unit 2", kept as given).

## Parked

None.

## Self-check

1. One invariant; files: three Core files, four test classes, notes. 2. Tests first compiles and was red (see Runs). 3. Own classes and every source-scan class, once, on VM B through `win-proof.sh`; no suite, no UI class. 4. Must-fail rows written, finds unique, none run. 5. C# follows the files touched. 6. No interim state; only the folder case's sentence changed for a teacher. 7. No key added to the contract; the Windows key read by key. 8. Set aside filled.
