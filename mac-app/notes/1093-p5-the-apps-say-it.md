# The apps say what is wrong with a plot (#1093, piece P5)

**Invariant: a plot's mistake is the same row in each app's Problems list: the Kind word, the page, and the contract's sentence with its plot and line.**

- The Kind word is “Diagram, graph or plot” in `SectionProblemsWording`, on the Mac and on Windows, and in Help's own list of controls. That was the only thing in either app that had to change: the row's sentence comes in the record, finished by the shared Python (P3a).
- `testEveryPlotMistakeIsTheRowTheContractSays` (Windows: `EveryPlotMistakeIsTheRowTheContractSays`) takes every sentence of `plotFences.errors.reasons` through the record to the table's columns.
- `testAPlotNeedsNoAddOn` (Windows: `APlotNeedsNoAddOn`): a `plot` block is read where the build reads it, and no Obsidian add-on is offered for it.
- The trail needs no new line. `problems changed` already names the kind (`figuresCouldNotBeDrawn`), as for a diagram and a graph, and never the page.
- Help's page on diagrams and graphs says nothing of plots yet: that is piece F2.

Must-fail rows: `vm-tools/guest/1093-p5-mac-mustfail.json` and `1093-p5-win-mustfail.json`.
