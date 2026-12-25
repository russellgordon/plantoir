# Reading a plot block, and its arithmetic (#1093, piece B)

**Invariant: every case in `plotFences` that does not wait for the owner gets its answer; a block with a mistake gives a problem and no plot; nothing that waits is built.**

`scripts/plots.py`. Nothing calls it yet: the drawing step (piece C) and the page (piece D) do. Started 10:12, hard stop 12:12, 2026-12-25.

**What piece C reads.** `work_out(body, page_path, content_root)` answers one of three, all plain data (whole numbers are whole, the rest decimals):

| `state` | with it |
|---|---|
| `plot` | `type`, `title`, `xLabel`, `yLabel`, `file` (where the CSV was found, or None), `drawn`, `table` (the Data line's, or None when hidden), `leftOut` |
| `mistake` | `type`, `problem`: `reason`, `line` (or None), and `name`, `value`, `fileRow` where they apply. No sentence |
| `waits` | `awaits` (the line of `plotFences.owed`), `body` as typed |

| `type` | `drawn` |
|---|---|
| `histogram` | `interval`, `bars`: `from`, `to`, `count`, an empty bar too |
| `boxplot` | `boxes`, the first at the top: `name` or None, `q1`, `median`, `q3`, `fences` (not drawn), `whiskers`, `outliers` |
| `scatter` | `points`; `line`: `slope`, `intercept`, or None |
| `residuals` | `points`: across, then the residual |
| `dotplot` | `stacks`: the number, how many |
| `stemleaf` | `stems`: the stem, its leaves |

`leftOut` names what a finished plot still lacks: `stemleafKey`, `bestFitEnds`, `residualHeading`.

- `plots_on_page(text)` finds the blocks of a page (block, line, body).
- **A settled mark stops the code, never guesses.** When an `awaits` mark is taken off the contract before its code is written, `NotBuilt` is raised.
- **A mistake on a line is said even where the block would wait for `noInterval`**, because it comes first whatever he decides. A mistake with no line is not.
- The contract says a scatter plot with `file` is `settingNotForThisKind` until `fileColumns` is ruled. That line waits too, so the block is handed on, not called a mistake.
- Lines the contract's file cases do not give: a file not found is on the `file:` line; a column not found, or empty, on the `column:` line. A mistake on a row of the file has `fileRow` and no line.
- `2,` as a point is `notAPair`. The stand-in in the contract's test let it through as a point with one number.
- `geogebra.find_file` is now `find_in_content` and then the "is it published" check; plots use the first alone. Piece D must hand it a folder where `private` is still there.

Tests: `scripts/test_plots_contract.py` (the contract's cases), `scripts/test_plots.py` (by hand, and the shape above). Must-fail rows: `vm-tools/guest/1093-b-mustfail.json`.

**What each app owes:** nothing for this piece. The image is made again (`Dockerfile`), and `verify.sh` checks the new module is in it.

**Set aside, not built:** `column:` with typed data and no `file:` is passed over without a word; a CSV with a quotation mark never closed and more than 128 KB after it stops the reader with an error.
