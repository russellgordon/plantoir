# The browser and print checks see every plot (#1093, piece P4)

**Invariant: the gate sees a plot exactly as it is on a built site and on paper, in Chrome for Testing and in WebKit, and each check is proven able to fail.**

- **One page, one list.** `browser-checks/fixtures/rendered/Plots.md` has every kind, the three looks of a group's bars and a block with a mistake; `lib/plots_on_the_page.mjs` says what each must show, measures it and judges it. `plots_draw.mjs` (light, dark, phone, press and keys) and three new rendered rows (both engines) use both. verify.sh plants the same page as its Plots Fixture.
- **With the colours taken away,** the bars of a group are told apart by lightness: slanted lines on the second and on no other, and the solid one at least 3 to 1 from the pale one (3.5 on a light page, 5.37 on a dark one).
- **On paper** (`lib/plot_on_paper.mjs`) the word Data, the numbers typed and the description are nowhere, and where a plot ends is its foot. A plot of 60 points is printed with its Data line open: by ⌘P after a press, and in a handout by a press and then the Print menu. NOT by the `#plantoir-print=` address: that prints before any press, with the line closed, and proves nothing.
- **A mistake's own words are in no check,** only the page, the block and the line it names. Nothing here holds how many bars a group may have, or how a long name is set.
- `test_plots_on_the_site.py` truly runs in verify.sh's step "statistical plots in a built page", in the image, where a missing Quartz fails.
- A Data table of four columns is wider than a phone; it slides sideways in its own box, as every table does, and the check allows that and nothing else.

Not seen: Safari's own paper. The rendered row judges WebKit under the print styles.

Must-fail: eleven sabotages in `rendered_rows.json`, in both engines; the rest in `vm-tools/guest/1093-p4-rows.py` (33 rows, each a spoiled copy of a built site).
