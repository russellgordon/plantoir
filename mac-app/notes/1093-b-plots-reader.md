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
- A scatter or residual plot with `file` or `column` is handed on as `fileColumns`, not called a mistake. The contract's note now says so.
- **A quotation mark in a CSV file that is never closed is a mistake, `quotationMarkInFile`, with its row.** Read loosely, it would take the rows after it into one cell, and the plot would be drawn without them. It is the twentieth reason, and its sentence is one more on the owner's `messages` line. More text after a closing quotation mark (`"Bus" x`) gives the same reason.
- `column:` with no `file:` is `settingMissing`, `file`, on the column's line, with typed data or without.
- Nothing longer than 50 characters is a number (`numbers.longest`).
- Lines the contract's file cases do not give: a file not found is on the `file:` line; a column not found, or empty, on the `column:` line. A mistake on a row of the file has `fileRow` and no line.
- `2,` as a point is `notAPair`. The stand-in in the contract's test let it through as a point with one number.
- `geogebra.find_file` is now `find_in_content` and then the "is it published" check; plots use the first alone.

**For piece D**

- **One guard round each plot: any failure while one plot is read, worked out or drawn becomes `drawingStopped` for that plot, and the build carries on.** `work_out` raises only for what nobody foresaw, or `NotBuilt`.
- Hand `work_out` a folder where `private` is still there.

Tests: `scripts/test_plots_contract.py` (the contract's cases), `scripts/test_plots.py` (by hand, and the shape above). Must-fail rows: `vm-tools/guest/1093-b-mustfail.json`.

**What each app owes:** nothing for this piece. The image is made again (`Dockerfile`), and `verify.sh` checks the new module is in it.

**Set aside, not built:** a CSV with a space between a closing quotation mark and the comma (`"Bus" ,12`) is refused as `quotationMarkInFile`; a very small interval on very wide data asks for more bars than memory holds.
