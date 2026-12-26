# What is said of a plot (#1093, piece P3a)

**Invariant: every sentence a plot puts in front of a teacher or a student is the contract's sentence for that case, word for word, and comes from one place.**

- **`scripts/plot_words.py` is the one place.** `words_for(reason, facts)` and `description(worked, axes)` are what the contract's test runs. `sentence(worked, body)` works the facts out from a block; `engine_sentence(reason)` is for a plot with nothing wrong in its block.
- **A problem leaves `plot_pages.py` with its finished `sentence`.** The `plantoir: error:` line and the Problems tab both say that. Rejected: working it out again in `site_health.py`, which has neither the block nor its settings.
- **`{column}` is found by the line:** a file's mistake has the line of the block that names the column. `groupColumn` is one of them, though the contract's list of facts does not name it: without it, an empty group column was said of the column of numbers.
- **`axes` is asked for only with `data: hide` and no `alt:`**, so a kind that is not drawn yet can still be described.
- **A box with no name** is said without one: “11 values, from 12 to 52”. The page drew only named boxes; the contract has it as the writer's.
- **Two groups of bars** are given the kind, the title and the label, and nothing of the bars, until the owner has said what.
- The manifest: each drawn plot has `description`, always a string, and `rowsAreNamed` is true of a bar chart too. `plotWords.failed` is now the sentence.
- `leftOut` and `UNFINISHED` are gone.

Tests: `scripts/test_plot_pages.py` takes each mistake from a typed block, or a file, to its whole row and its line. Must-fail rows: `vm-tools/guest/1093-p3a-mustfail.json`.
