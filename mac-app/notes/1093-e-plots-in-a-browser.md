# The plots in a browser (#1093, piece E)

**Invariant: in a real browser a plot can be read on a light page, a dark page, a phone and paper, its Data line opens by click and by key, and no other website is asked.**

- `browser-checks/plots_draw.mjs`, on verify.sh's Plots Fixture: five kinds, light, dark and a 375 px phone; contrast worked out from the browser's own colours; lettering inside its drawing and clear of itself; the Data line by a real press and by Tab, Enter and Space; the block with a mistake as typed; every request.
- `browser-checks/lib/plot_on_paper.mjs`, used by `print_plain_page.mjs` and `print_handout.mjs`: the drawing and its Data line on one sheet, no colour, black bars, white round them. ⌘P is also printed with the plot moved down 16 px at a time until it reaches the end of a sheet, and from a dark page.
- The rendered check has a `statplot` row (Chrome and Safari's engine) and two sabotages.
- verify.sh: the Plots Fixture and a hidden page; 6i-p reads the built page, the build's lines and every file of the site (by hash) for the plot engine; after the fixtures are gone, a page without plots is byte for byte what it was.

**Measured** (EXC2O's colours): lettering at least 7.24 to 1 light, 13.28 dark; bars and points 4.86 and 8.99; at 375 px a plot is 343 px wide and its smallest lettering 10.3 px. The grid (1.19, 1.41) and the axis lines (1.99, 3.2) are reported, not judged.

**A fault found, not mended here:** the bars, points and dots are the scheme's `secondary`, and in 16 of the 88 looks of `support/colour_schemes.json` that is under 3 to 1 against the page; in seven it is under 1.2, so a dark page shows no bars at all (New York Yankees, dark: 1.07). Links and the sidebar's folder names use the same colour and vanish there too. The gate builds one scheme, so it does not see this.

**After the review of 7598916a5:**

- A check's exit code follows its verdict (`browser-checks/lib/verdict.mjs`, used by `plots_draw.mjs` and the two print checks): a browser that is missing, dies, answers nobody or hangs is a FAIL and exit 1. `lib/test_verdict.mjs` gives each check six stand-in browsers; it was red on the old `plots_draw.mjs`. It runs in verify.sh.
- The handout has a page of its own, Printable Plot: the plot is moved down until the end of a sheet falls between the drawing and its Data line, on both papers.
- **That page found a fault, mended here:** a handout was REFUSED ("Part of this page would have been cut off on paper") when a plot fell near the end of a sheet, over a stretch of about 60 px of position. The table a closed Data line hides, and the title for a screen reader, still have boxes, which `checkComplete` counted as pieces cut off. One rule in `figures.scss`, for paper only, gives them none.
- A plot covered by something is seen, at each mark's middle. What the request check does not see is in its header.
- The contrast limits are `plotFences.look.contrast` in the contract, from WCAG 2.2.

**FINDINGS for the owner, no style changed:**

- A plot's smallest lettering is 10.3 px on a 375 px phone. Apple's least on an iPhone is 11 pt. The check's floor of 10 px is the writer's own, so it does not see this.
- The grid (1.19 light, 1.41 dark) and the axis lines (1.99, 3.2) are under WCAG's 3 to 1, whose own example counts a graph's background lines. Every number is also in the Data line, unless the block says `data: hide`.

Must-fail rows: `vm-tools/guest/1093-e-mustfail.json`, run by `vm-tools/guest/1093-e-rows.py` (its header says how); `mac-proof.py` cannot take them.
