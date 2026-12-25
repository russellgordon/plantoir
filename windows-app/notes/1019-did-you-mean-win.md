# #1019, M6 with S3 on Windows: "Did you mean ICS2O?" (B4b)

WRITTEN, NOT BUILT, 2026-12-24: no C# compiled, no PowerShell run. The Windows copy of `mac-app/notes/1019-did-you-mean.md`, on S2 (`1019-a-question-carries-its-name.md`); the two join together.

- **New Course:** `CourseCodeSlip` (Core), the contract's `courseCode.didYouMean` (20 cases). The sentence, its code in bold, and **Use ICS2O** stand directly under the code box, above why the code is refused (`RefusedEntry.PutUnderTheBox`). The offer follows the code and the province. The button puts the code in the box, as choosing from the list does, and gives the box the keyboard, since the button goes.
- **Which province:** only the courses of the province chosen are looked at, as the contract says since 1c3ee80df (the review's L1) and as the Mac does.
- **`deploy.ps1`, `preview.ps1`:** the zero is asked about only when there is no folder `courses\<CODE>`. `preview.ps1` asks before it moves to its own folder, so it looks beside itself (`$PSScriptRoot`); its "I see setup data" line looked in whatever folder the script was started from, and now looks there too. `--stop` has no guard of its own: with the folder there it stops that course's section.
- The zero question's refusal sends nobody to Plantoir; `Assert-CanAsk` prints no line for an empty one.

## Microsoft's guidance, read live 2026-12-24
- Dialog controls, General guidelines: "Don't use dialogs for errors that are contextual to a specific place on the page ... use the app's canvas itself to show inline errors." The offer is in the form, not in an alert.
- Buttons, Button text: "Use a concise, specific, self-explanatory text that clearly describes the action that the button performs", and "a minimum button width of 120px".
- Buttons, Recommended single-button layout: a button within a container is right-aligned in it. As the Mac's drawing.

## Owed
- Build the app and both test projects, then `CourseCodeSlipTests`, `ScriptQuestionsContractTests`, `RefusedEntryTests`, `NewCourseAnswersTests`, `CourseCatalogTests`, `WizardWordingTests`, `WizardSkeletonToggleTests`, `ReferenceCreationTests`, `PickerEscapeTests`, `DefaultButtonScanTests`, `SharedStateScanTests`, `SameWordsAsTheMacTests`, `PublishAndLauncherContractTests`, `LauncherRulesContractTests`, `ContractTests`, `PythonToolchainTests`.
- Window classes: `NewCourseWizardUiTests` (new: `ACodeThatLooksLikeASlipIsOfferedCorrected`), `NewCourseClubBoxUiTests`, `NewReferenceCourseUiTests`, `RefusedEntryUiTests`.
- S2's own list, in its note.
- `windows-app/test_stop_preview.ps1`, `win-precheck`, `verify-deploy.ps1` (two launchers changed).
- The rows of `vm-tools/guest/1019-b4b-win-mustfail.json`; the list is `1019-b4b-win-proof.json`.
