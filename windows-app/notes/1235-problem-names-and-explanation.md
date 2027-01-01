# #1235 on Windows: short names in the list, the chosen problem explained below it

Written on a machine that builds nothing: **not built, not run.** Proof list: `vm-tools/guest/r37-1235-win-proof.json`.

What landed and why is in `documentation/12-windows-app.md`, "A section's Problems tab", under "The explanation". The words are `sectionProblems.problemParts`, `websiteCheck.rows` and `fixWith.promptFromTheParts` in `contracts/`.

- `sectionProblems.words.columnLastFound` is still in the contract and no app shows it now. `WordsAreTheContracts` passes with it there or gone. Help's `problemsTabColumnLastFound` still names it.
- Choosing a row by pointer or arrow key was already there (the list was single-select); nothing followed from it.
- Ctrl+C is a `KeyDown` of the tab, not an accelerator: an accelerator without a scope answers anywhere in the window, a text box included.
