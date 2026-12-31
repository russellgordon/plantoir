# #1019, piece B: a Netlify address asked for during a deploy (Mac)

- `ScriptRunner` reads each whole `PLANTOIR_QUESTION:` line into a `NamedQuestion`. `siteName` and `siteNameConflict` open `WebsiteAddressQuestionSheet` at once, by name; every other id is still asked as before, after three quiet seconds.
- The sheet is tied to one asking of the question (`NamedQuestion.asking`), so an address that is taken again opens it afresh. Only its two buttons close it.
- `holdAnswer(_:toQuestionNamed:)`: an answer the teacher gave before the run, typed once, when the question's words arrive. Not on the line itself: `getpass` throws away what is typed before its prompt. It is never on the trail.
- Stop Deploying ends the whole run without "Stop the deploy?". Where the question has its own way out (`siteNameConflict`, `repositoryNameConflict`) the script is sent `q`; at `siteName` a `q` would be the address, so the task is stopped as Stop Deploy stops it.
- `WebsiteAddress` is the rule, with no interface; `WebsiteAddressField` is the box, for the sheet at Deploy too. A formatter makes small letters as they are typed, so the insertion point stays put.
- Tests: `WebsiteAddressTests` (the contract's cases and words), `NamedQuestionTests` (a stand-in script on a real pseudo-terminal, and the sheet over the deploy's panel).
