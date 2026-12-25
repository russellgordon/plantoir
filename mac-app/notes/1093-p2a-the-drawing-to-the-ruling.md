# The drawing, as he ruled it (#1093, piece P2a)

**Invariant: the lettering, the normal curve, the frequency polygon, the line of best fit and the key are drawn from the numbers `plots.py` hands over, and Vega-Lite works out nothing.**

- **Lettering is 13** (238.3), read against the contract by `test_the_lettering_is_the_contracts`. Lines of words are 16 apart, for the same air as 12 had with 15. Every kept drawing was made again and looked at.
- **The normal curve** is 120 pieces from three standard deviations below the mean to three above. The numbers under it are the mean and two to each side, by the largest round step that keeps them under the curve: 12 to 52 for the page's 32 and 10.2. Rejected: the round numbers the other plots use, because the page drew the mean in the middle. Heights are kept to 6 places so that every machine writes the same bytes.
- **The polygon** replaces the bars; its axis is one empty interval longer at each end.
- **The line of best fit** can end past the last number written: the axis runs on to hold it, with no new number, until it is a whole step past. Rejected: always one more number, which writes −2 hours under a line that begins at −0.5.
- **The key** is under the plot and above the label, on more lines when it is long. Its class is `key_marks`; `figures.scss` gives it `--dark` until P3b lists it with `.xLabel_marks`.
- **`axes(plot)`** gives the first and last number written along each axis, for the description (P3a).
- `job` no longer reads `leftOut`: a plot without its key or its line's ends is a `KeyError`, which `plot_pages.work_out` turns into `drawingStopped`. `UNFINISHED` stays only because `plot_pages.py` reads it; P3a takes both out.

`test_plot_drawing.py` has stand-ins (`_normal`, `_polygon`, `_key`, `_ends`) for what P1a will hand over, each used only while the contract has its mark. Delete them once the marks are off.

Drawn on macOS, Node 22.6, with the two pinned files. Not drawn yet: in the image, or by Windows' own Node.
