# The plots in a browser (#1093, piece E)

**Invariant: in a real browser a plot can be read on a light page, a dark page, a phone and paper, its Data line opens by click and by key, and no other website is asked.**

- `browser-checks/plots_draw.mjs`, on verify.sh's Plots Fixture: five kinds, light, dark and a 375 px phone; contrast worked out from the browser's own colours; lettering inside its drawing and clear of itself; the Data line by a real press and by Tab, Enter and Space; the block with a mistake as typed; every request.
- `browser-checks/lib/plot_on_paper.mjs`, used by `print_plain_page.mjs` and `print_handout.mjs`: the drawing and its Data line on one sheet, no colour, black bars, white round them. ⌘P is also printed with the plot moved down 16 px at a time until it reaches the end of a sheet, and from a dark page.
- The rendered check has a `statplot` row (Chrome and Safari's engine) and two sabotages.
- verify.sh: the Plots Fixture and a hidden page; 6i-p reads the built page, the build's lines and every file of the site (by hash) for the plot engine; after the fixtures are gone, a page without plots is byte for byte what it was.

**Measured** (EXC2O's colours): lettering at least 7.24 to 1 light, 13.28 dark; bars and points 4.86 and 8.99; at 375 px a plot is 343 px wide and its smallest lettering 10.3 px. The grid (1.19, 1.41) and the axis lines (1.99, 3.2) are reported, not judged.

**A fault found, not mended here:** the bars, points and dots are the scheme's `secondary`, and in 16 of the 88 looks of `support/colour_schemes.json` that is under 3 to 1 against the page; in seven it is under 1.2, so a dark page shows no bars at all (New York Yankees, dark: 1.07). Links and the sidebar's folder names use the same colour and vanish there too. The gate builds one scheme, so it does not see this.

Must-fail rows: `vm-tools/guest/1093-e-mustfail.json`. `classes` names a browser check, so each row needs a site built after the change; `mustFail` is part of the line it must print.
