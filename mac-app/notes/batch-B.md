# Batch B: preview and launch (2026-12-23)

- #929: `ScriptRunner.whenAServedRunEndsByItself` is set when the page answers and told at the run's end unless the teacher stopped it; the window ends its wait and releases the lease that served.
- #930: `ScriptRunner.noteItCouldNotBeLaunched`, one trail line (`run could not be launched`) for every kind of run; a refused launch closes its terminal.
- #1033: `startPreview` answers with the refusal's sentence or nil; `Controller.pressPreview` carries it. A preview asked for during a folder rename or an Undo answers `previewDidNotBuild`, as Windows does for Undo. Cancel's fallback names the process it was for.
- #1015: no `DispatchQueue.main` or `DispatchWorkItem` in the app (`testNothingWaitsOnTheMainQueue`); the four delays that remain are the behaviour. A waiting window settles at `claimsOpenUntil`; `testTheClaimWaitsOnNoTimer` allows that one wait.
- #1021: the Stop test that proved nothing is removed (`testOpenRightAfterStopGetsTheSameAddressBack` guards that fix); a quit writes the line of a Stop still waiting; the two test hooks are gone.
- #1122: `GoButtonTint` and `DeployingSymbol` Color Sets. The Go button is now this blue whatever accent colour the Mac uses.
