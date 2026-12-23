# Batch B: preview and launch (2026-12-23)

- #929: `ScriptRunner.whenAServedRunEndsByItself` is set when the page answers and told at the run's end unless the teacher stopped it; the window ends its wait and releases the lease that served.
- #930: `ScriptRunner.noteItCouldNotBeLaunched`, one trail line (`run could not be launched`) for every kind of run; a refused launch closes its terminal.
- #1033: `startPreview` answers with the refusal's sentence or nil; `Controller.pressPreview` carries it. The answer is a `PreviewAnswer`, marked when the window has already shown the sentence, so the menu shows no second sheet (Windows: `ShownInTheWindow`). During a rename it is `undo.wording.renameFolderUnderWay`; during a restore, a Rename Unit Word or an Undo it is `previewDidNotBuild`. Cancel's fallback names the process it was for.
- #1015: no `DispatchQueue.main` or `DispatchWorkItem` in the app (`testNothingWaitsOnTheMainQueue`); the four delays that remain are the behaviour. A waiting window settles at `claimsOpenUntil`; `testTheClaimWaitsOnNoTimer` allows that one wait.
- #1021: the Stop test that proved nothing is removed (`testOpenRightAfterStopGetsTheSameAddressBack` guards that fix); a quit writes the line of a Stop still waiting; the two test hooks are gone.
- #1122: `GoButtonTint` and `DeployingSymbol` Color Sets. The Go button is this blue for Multicolor and Blue, and the teacher's accent colour otherwise (the hue of `NSColor.controlAccentColor`, asked again at `NSColor.systemColorsDidChangeNotification`). Not tried: changing the colour in System Settings with the window open.
- Set aside, older, on #1015: two windows remembered at the same position; a window moved to where another was remembered; a cancelled preview wait running through phases 2 and 3.
