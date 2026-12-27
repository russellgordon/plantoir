# The website builder carries Vega-Lite (#1093, piece A)

**Invariant: with no outside network, the builder's own Node loads the pinned Vega-Lite and turns one small fixed plot into SVG, and the bytes it loaded are the pinned ones. Neither file is ever in a class website.**

- Two files, `vega.min.js` 6.4.4 and `vega-lite.min.js` 6.5.0, carried as Mermaid is: fetched by exact version, checked by hash, a licence beside each, and `NOTICES-vega.txt` for the code inside them. The how and why: documentation/02, `/opt/vendor/vega`.
- `support/figures/plot-engine.mjs` is what the drawing piece reuses: `loadPlotEngine(folder, pins)` and `drawSvg(engine, description)`. `plot-engine-smoke.mjs` proves it.
- npm's advisory list on 2026-12-25 has nothing against either package or anything under them, so nothing is accepted.
- Tests: `scripts/test_plot_engine.py`. Must-fail rows: `vm-tools/guest/1093-a-mustfail.json`.

**What each app owes**

- Mac: no app code. The image rebuilt and `verify.sh`.
- Windows: `fetch-runtime.ps1` again on every machine that builds (the build stops while the runtime's manifest has no `vega` and `vegaLite`; the fetch draws one plot with the runtime's own Node as soon as the two files are in place), then `ToolchainContractTests` and `audit-runtime.ps1`; the virtual machines' snapshots renewed after the merge.

**For the drawing piece (C):** teacher text goes into a description only as data values and plain strings (titles, labels), never as an expression, a field name or a `signal`: the script context is not a sandbox. `figures.engine_files` must count both files, `plot-engine.mjs` and its own description code.
