# A plot in a course page (#1093, piece D)

**Invariant: when a site is made, every plot block of a settled kind on a page students can see becomes its drawing, with the closed Data line under it unless the block says `data: hide`; a block that cannot be drawn never stops the build and never loses the teacher's text.**

Started 10:50, hard stop 13:20, 2026-12-25.

- `scripts/plot_pages.py`, called by `figures.prepare`: finds the plots, keeps one guard round each, and writes `plots` and `plotWords` into `quartz/plantoir-figures/manifest.json`, only when a page has a plot. Same helper, cache, clock and order as diagrams.
- `plantoirFigures.ts` places them: the title in the markdown stage, the drawing and the `<details>` in the html stage, so search reads the title alone. On a page with a quiz the search text is made again, later, so `plantoirQuizzes.ts` leaves a plot at its title too.
- **A block that is not drawn stays the plain code block it was**, as a Mermaid diagram does. A block with `data: hide` then shows its numbers: for the owner, with `failedPlotWords`.
- **The words are read from `plotFences.errors` alone** (and `kinds.statplot` in `figuresCouldNotBeDrawn`), all empty. Until then a problem is in `outcome["problems"]` (page, block, line, reason, `value`, `fileRow`, `waitsFor`) and on the `plantoir: error:` line by its reason's name, and is NOT put on the Problems tab, because the check's own sentences would be false of it. When the words are filled in, the page, the line and the tab all say them, with no code: `WordsForAPlotThatFailedTests` builds a site that way.
- `figuresCouldNotBeDrawn`'s own sentences say “diagram or graph” and “a short note”: with the word for a plot, they need a look.

**What each app owes:** no code. The Problems row is the build's: kind `figuresCouldNotBeDrawn`, the row's `item` “page”, word for a plot, block, line: reason. Each app's suite still owes the test that a `plot` block offers no Obsidian add-on (`FigureFenceScan`). Mac: the image made again. Windows: `test_plots_on_the_site.py` with a runtime fetched since piece A.

**Proven:** a native site build on this Mac (Quartz 4.5.0 and the four pinned engines), its pages looked at in headless Chromium: light, dark, a phone's width, and printed from a dark page. NOT proven: the image, Windows, Safari.

Tests: `scripts/test_plot_pages.py`, `scripts/test_plots_on_the_site.py` (`PLANTOIR_KEEP_THE_SITE=<folder>` keeps the site it builds). Must-fail rows: `vm-tools/guest/1093-d-mustfail.json`.

**Set aside, not built:** two blocks on one page alike but for a `&nbsp;` share a key; a CSV file in a folder left out of the website is “not found”, because the build has no copy of it.
