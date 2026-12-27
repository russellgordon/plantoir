# A plot's data from a file (#1093, piece P1b)

**Invariant: a plot whose data comes from a file is read and worked out as `plotFences.file` says, and a mistake is named and nothing drawn.**

`scripts/plots.py`. It replaces what `1093-b-plots-reader.md` says of files.

- `read_columns` reads every column the block names together, row by row. A row with nothing in one of them is left out whole, of the drawing, the table and `data` alike.
- `xColumn` and `yColumn` for points, `groupColumn` for boxes. A bar chart counts the words of its `column`.
- `data` from a file has the shape typed data has. A bar chart from a file is the exception: {"words": [...]}, as they stand in the column. The counts are only in `drawn`.
- **Every mistake in a file has a `line` now:** the line that names the column; the `file` line for `fileNotFound`, `notCsvFile` and `quotationMarkInFile`. `sameAcross` and `tooManyParts` still have none.
- When two columns are both wrong, the one whose line comes first in the block is said.
- A spreadsheet is known by its first bytes before the file is read as text, because every file is text in Windows-1252.

**What each app owes:** nothing for this piece.

Must-fail rows: `vm-tools/guest/1093-p1b-mustfail.json`.
