# Tree fifteen: the nine red Windows tests of 2026-12-24

The run: the whole suite on the PC at 925f2bd2b (10224 passed, 9 failed). Branch `fix/int74-nine-windows-reds` from 69e705325. WRITTEN, NOT BUILT on Windows. None of the nine had been fixed on the tree since.

| Test | Cause | What changed |
|---|---|---|
| `SaveThatStoppedTests.EachPlaceSaysWhatWasNotDone("duplicate")` | Test: its three classes had the same body, so the copy of Day 1 equalled the held Day 2 and only a new Day 4 was written. | Each class has a body of its own. |
| `ReDateTests.AReDateWhosePagesAreRefusedLeavesTheTimetableAsItWas` | Test: older words (#1068, rulings 127, 129, 132). | The whole sentence, from `undo.savesOfSeveralPages.wording`. |
| `UndoRestoreFromArchivedStepTests.ACourseAlreadyThereRefusesAndMovesNothing` | Test: a more specific refusal (#1162, ruling 217 number 3). | That exception, and its message from the contract. |
| `UndoWholeUnitAndByDateStepTests.AFrontPageThatCannotBeRead...` | Test: older words (#1068); the Mac says a refusal of this kind the same way. | The whole sentence, from the contract. |
| `EditUndoInUseByAProgramTests.TheMenuAsksItsSeamAndNeverGuesses` | Test: the call gained `folder` (#1160, ruling 216). | The line it looks for. |
| `HeldFilesEverywhereTests.EveryRenameThatReplaces...` | Product: a problem report saved over a file held for a moment was refused at once (#1172's save). | `HeldFiles.Replace`: asked again for up to 750 ms. |
| `SubjectMenusContractTests.EverySituationKeyIsAPropertyHere...` | Product: `PreviewTakesCommands` (#793) was a situation key the contract does not have. What was greyed was right. | A parameter of `SubjectMenuRules.Enabled`; the same items are greyed. |
| `HelpMenuWordsTests.EveryMenuPathAndKey...` | Test: did not see F2, which is made after the Rename item (ruling 213.8). Help and the menu agree. | It reads that key, as it reads Open in Obsidian's. |
| `PythonToolchainTests` `test_shared_writes_two_at_once.py` | Test: a path compared with `/`; Windows gives `\`. The lock is where it should be. | `as_posix()`. 19 of 19 on the Mac. |

## The clerk's run

In `windows-app`, on a clean sync of this branch:

```
dotnet build Plantoir/Plantoir.csproj -c Debug -p:Platform=x64 -nodeReuse:false
dotnet build Plantoir.Tests/Plantoir.Tests.csproj -c Debug -nodeReuse:false
dotnet test Plantoir.Tests/Plantoir.Tests.csproj -c Debug --no-build --filter "FullyQualifiedName~.SaveThatStoppedTests.|FullyQualifiedName~.ReDateTests.|FullyQualifiedName~.UndoRestoreFromArchivedStepTests.|FullyQualifiedName~.UndoWholeUnitAndByDateStepTests.|FullyQualifiedName~.EditUndoInUseByAProgramTests.|FullyQualifiedName~.HeldFilesEverywhereTests.|FullyQualifiedName~.SubjectMenusContractTests.|FullyQualifiedName~.HelpMenuWordsTests."
dotnet test Plantoir.Tests/Plantoir.Tests.csproj -c Debug --no-build --filter "FullyQualifiedName~PythonToolchainTests&DisplayName~test_shared_writes_two_at_once"
```

Then the classes beside the two product changes:

```
dotnet test Plantoir.Tests/Plantoir.Tests.csproj -c Debug --no-build --filter "FullyQualifiedName~.ProblemReportSaveTests.|FullyQualifiedName~.CoverageTabTests.|FullyQualifiedName~.SectionPageTabsTests.|FullyQualifiedName~.ReferenceInterfaceTests."
```

Must fail:

1. In `ProblemReportBuilder.BuildZip`, the plain `File.Move(partial, destinationZipPath, overwrite: true);` again: `HeldFilesEverywhereTests.EveryRenameThatReplacesIsAskedAgainOrNamedWithAReason`.
2. In `SubjectMenuRules.Enabled`, `&& previewTakesCommands` taken out: `CoverageTabTests.TheMenusBrowserCommandsAreTheWebsiteTabs(websiteShows: False)`.
