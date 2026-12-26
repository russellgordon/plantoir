# The bar charts and the probability histogram (#1093, piece P2b)

**Invariant: one set of bars, two groups side by side, two groups stacked, and a probability histogram each show exactly the heights `plots.py` hands over, and the bars of a group can be told apart with no colour.**

- **Three looks, in the order of `bars:`:** solid, slanted lines, pale with an outline. The page drew the third in gold. No colour of the site is gold, and on paper a plot has one colour, so it is the pale tint a box plot's box has.
- **The slanted lines are finished lines,** worked out bar by bar. Rejected: an SVG pattern, which needs an id that two plots on one page would share.
- **A group of four or more is not drawn** (`NotBuilt`, so `drawingStopped`): a fourth would look like one of the three. Rejected: beginning again with the first look.
- **A group without a height for each name is not drawn** either: `bars:` with a `file:` hands over such a thing, and it is set aside.
- **A probability may be typed `1 / 4`,** with spaces round the slash; the Data line shows it as typed.
- **The heights are numbered by fours too** (0, 4, 8, 12), as the page has them; no other plot is. A probability axis writes 0 and never 0.0.
- **The key** is above the plot, its small bars drawn by the code that draws the bars. The names of the groups are under the plot, on more lines when long, and nothing is cut off. `axes(plot)` gives None across for a bar chart.
- **A description gets no second stop** after a title or a label that ends in a full stop, a question mark or an exclamation mark (`plot_words.description`, from the review of P3a).
- Every kind in the contract is drawn now, and a test holds that.

New classes in the SVG: `barNames_marks`, `names_marks`, `barsSolid_marks`, `barsLined_marks`, `barsLines_marks`, `barsPale_marks`, the same four with `key` for `bars`, `axisLine_marks`, `axisMarks_marks`.

Drawn on macOS, Node 22.6, with the two pinned files, and looked at on a light page, a dark page and in black. Not drawn yet: in the image, or by Windows' own Node.

Must-fail rows: `vm-tools/guest/1093-p2b-mustfail.json`.
