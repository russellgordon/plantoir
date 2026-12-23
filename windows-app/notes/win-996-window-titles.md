# #996 on Windows: the main window's title in plain words

- Started 04:08 on 2026-12-23; hard stop 05:18. VM A, lock `win-996`. Base: `origin/issue/996-window-titles` 8e105a8c8, which holds `origin/dev` a7b41b4c2.
- The " — Edited" marker moved from the section page's heading to the title bar (the contract: the title bar only). The heading reads "ICS3U-S1".
- Who found the window by its title: `WindowRules.IsPlantoirMain` and `Steps.PlantoirWindow`, both now by process, class and the menu bar's automation id. A Plantoir window without a menu bar is a grace state for 20 s, then ends the run; before, any title but "Plantoir" ended it at once.
- The real first-install driver was built and its rules tested; no rehearsal was run.
- `contracts/README.md` still says "Owed until the Windows half" for the three lists, and names only the Mac's tests; both are the director's to change at the merge.
