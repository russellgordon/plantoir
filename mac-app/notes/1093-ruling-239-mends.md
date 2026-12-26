# The mends of ruling 239 to the plots (#1093)

Page twenty-five, answers 1a, 5b, 6a, 7a and 8a. The rules are in `contracts/shared-rules.json` → `plotFences`.

- **A cell of a class file is in no message (239.1).** The sentence names the row and the column. The cell is not in the problem `plots.py` answers either, so nothing further on can say it. A word typed in the block is still repeated.
- **Two groups from a file (239.8).** `groupColumn:` on a bar chart. The bars stand in the order the first group has them, then any the next group adds: that is the page's Bus, Walk, Car. Rejected: the order of the whole file, which gives Bus, Car, Walk on the page's own rows. The Data line has a line for each group, as a box plot's has.
- **`bars:` with a file and a `groupColumn:`** is still not drawn, and has no sentence of its own: set aside.
- **Six looks (239.6),** in `LOOKS` and `LINES` of `plot_drawing.py`, all finished lines. `twoGroups.mostBars.most` and the number of looks are held together by a test. One set of bars has no limit.
- **Names on end (239.7).** `_snug` is each letter's width in the widest of the six body fonts Plantoir offers, measured from `support/fonts`. When one word of one name does not fit, all the names turn. On end, a long name goes on to another line between words when its bar has the room.
- **What a screen reader is told** of two groups, of names under `data: hide`, and of one value.

New classes in the SVG: `barsBack_marks`, `barsBackLines_marks`, `barsLevel_marks`, `barsLevelLines_marks`, `barsCrossed_marks`, `barsCrossedLines_marks`, and the same six with `key` for `bars`.

The page of plots the browser checks measure has a plot of six looks and one of names on end; `lib/plots_on_the_page.mjs` judges both. Tried on a stand-in page in headless Chrome, not yet on a built site, on paper or in the image.

Must-fail rows: `vm-tools/guest/1093-mends-mustfail.json`.
