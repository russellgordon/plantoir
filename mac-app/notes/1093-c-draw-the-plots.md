# Drawing the plots (#1093, piece C)

**Invariant: each of the six settled kinds goes from `plots.work_out`'s finished numbers to a Vega-Lite description to SVG text, while the site is made, in the builder's own Node, with no browser and no network. The picture shows exactly those numbers, and the same plot gives the same bytes.**

Started 10:28, hard stop 12:58, 2026-12-25. Nothing calls it yet: piece D does.

**What piece D uses**

- `plot_drawing.job(plot, number)`: `plot` is what `work_out` answered with `state` `plot`; the answer is a job for `figures.run_jobs`, with its `key`. The key is the SHA-256 of the whole description, so a CSV file whose numbers changed is another drawing.
- `run_jobs` answers `ok` and `svg`, or a `reason`: `engineMissing`, `drawingStopped`, `tookTooLong`, `drawingEnded`. No words.
- `plot["leftOut"]` still says what the picture lacks. The line of a scatter plot with `line: best fit` (`bestFitEnds`) and the key of a stem-and-leaf plot (`stemleafKey`) are not drawn, so `job` REFUSES both with `NotBuilt`; only `describe` draws them, for the tests. When a mark comes off the contract, `NotBuilt` is raised until the code is written.
- **The page's styles D must add, under `.pl-figure.pl-statplot`:**
  - Colours are attributes naming the site's own: `--dark`, `--darkgray`, `--gray`, `--lightgray`, `--light`, `--secondary`. The first five are already set for paper by `figures.scss`. **`--secondary` is not: set it there for a plot (black or `--darkgray`), or a plot printed from a dark page keeps the dark page's colour.**
  - Quartz's own style colours every `<text>` in an SVG grey, and beats an attribute: give a plot's text `var(--dark)`, and `.xLabel_marks` and `.yLabel_marks` `var(--darkgray)`.
- Hide the whole SVG from a screen reader (`plotFences.description`). It holds no spoken descriptions, but Vega leaves `role` and `aria-roledescription` on its groups.
- No ids in the SVG, so two plots on a page cannot clash.
- Each part's class is its name: `title_marks`, `xLabel_marks`, `bars_marks`, `boxes_marks`, `outliers_marks`, `points_marks` (and `pointsOutlines_marks` under it, as for the other dots), `dots_marks`, `leaves_marks` and so on.

**Chosen here, from the page's drawings.** The rule for the numbers on an axis (`_axis`: steps of 1, 2 or 5, fewer than five of them between the lowest and highest number, one step more when a number is close to the end, never past 0 for that) gives every axis the page drew. A comma stands in numbers from 10,000 up, so a year has none. An empty interval has its place and no bar.

**First step: does it draw where it will run?**

- Proven: Node 22.23.4, the macOS arm64 build from nodejs.org (hash checked), with the two pinned files (hashes checked by the loader): the smoke drawing, then every kind, long names and hostile words, each looked at in Chromium on a light and a dark page.
- NOT proven: Linux, that is, inside the image. No image was started. `verify.sh` now runs `test_plot_drawing.py` in the image with `--network none`, where a skip is a failure, and compares the bytes with the six drawings in `scripts/testdata/plot-drawing/`.
- **Windows owes:** the runtime's own `node.exe` drawing every kind. With a runtime fetched for piece A: `PLANTOIR_VENDOR_DIR` set to `<runtime>\vendor`, `PLANTOIR_PLOT_ENGINE_REQUIRED=1`, the runtime's Node first on PATH, then `test_plot_drawing.py` with the runtime's Python. Without the first, the suite runs the description half and SKIPS the drawing half. The six drawings must match byte for byte there too.

**What each app owes:** no app code. Mac: the image made again. Windows: the line above. The contract's one change is `figureFences.cache.engineIdFrom`, three files longer; no app reads it.

**Set aside, not built:** numbers of 16 digits and more give very wide axis labels; points closer together than a dot is wide run together, in every kind that draws points, so they cannot be counted (none is hidden: every outline is painted under every dot); thousands of bars are thinner than a dot of the screen.

Tests: `scripts/test_plot_drawing.py`. Must-fail rows: `vm-tools/guest/1093-c-mustfail.json`.
