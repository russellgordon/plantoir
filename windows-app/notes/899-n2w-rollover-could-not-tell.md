# #899 night-2w (Windows): a roll-over that cannot read the website record says it could not tell

## Base

`origin/issue/899-n2-rollover-could-not-tell` daf0c117b (the Mac piece, reviewed clean), with `origin/dev` 3b31a91e7 merged in.

## Built

- `AssistWorkspace.SiteRelease` gains `CouldNotRead` beside `StillPinned`, and `ARecordCouldNotBeRead`. Before this, Windows filed a read failure under `StillPinned`, as the Mac did, and so said "could not be moved off" about a record nobody had read.
- `AssistWorkspace.Release` (used by `ReleaseSite` for the Netlify, Cloudflare and both legacy records): a folder in the record's place, or a read that throws, goes to `CouldNotRead`. A move that throws stays in `StillPinned`. A folder now counts as a record that is there, as on the Mac, whose `fileExists` says yes to a folder. Before this, Windows' `File.Exists` said no and the roll-over said "had no website yet". `RollOverFromTheMenu.SectionIsPinned` counts a folder the same way, so the dialog asks about the website for such a section, as on the Mac.
- `PlantoirTools.WhatTheUnreleasedRecordsSay`, the Mac's `whatTheUnreleasedRecordsSay`: unread records give `rolloverCouldNotTellFromTheMenu` (menu) or `rolloverCouldNotTell` (assistant). Records that could not be moved give today's sentence. When there are both, both are said, with the unread one first. The function is used in all four places that chose from `StillPinned`: the menu and the assistant, with nothing released and with something released.
- `AssistWording.RolloverCouldNotTell` and `RolloverCouldNotTellFromTheMenu`: Russell's words of 2026-12-12 (round 2, "Without the file's name"; round 5, Q-N2), letter for letter from `contracts/assist-wording.json`.
- Windows has no separate planned release (the Mac's `planSiteRelease`). Its one `ReleaseSite` serves both paths.

## Tests first, red

46292bbdf: `RollOverCouldNotTellTests` (new). It puts a folder in place of `.netlify_sites/section1.json` and checks four things:
- `ReleaseSite` files the record under `CouldNotRead`, not `StillPinned`.
- The menu gives the menu's words.
- The assistant gives its own words.
- The record stays where it is.

The guard holds the record open, so it cannot be moved but can still be read, and checks that today's menu sentence is kept. `ContractTests.AssistWording_MatchesContract` is red on the base already, from the two new keys. At the head, `ContractTests` also pins the two strings by name beside today's two.

## Runs

`vm-tools/win-proof.sh vmb 899-n2w 3a2c28311 <classes> --red 46292bbdf` (`runs/899-n2w.proof.txt`). Classes: ContractTests, RollOverCouldNotTellTests, RollOverFromTheMenuTests, RolloverWebsiteTests, RolloverLegacyMarkerInTheBuildRootTests, ClubNounTests, and every source-scan class.
- Red at 46292bbdf: 4 failed of 34. The failures were `ContractTests.AssistWording_MatchesContract` and the three could-not-tell tests. The guard was green.
- Head: 1222 passed of 1222.
- `FETCH-RUNTIME-EXIT 1` and `BUILD-APP-EXIT 1` in the VM's preamble. The run did not use the full fetch script. The test project built, and this piece does not touch the WinUI project.

## Must-fail rows

`vm-tools/guest/899-n2w-mustfail.json`, two rows. Each `find` occurs once at the head, checked by script. They were not run.
1. An unreadable record is filed back under `StillPinned`: `RollOverCouldNotTellTests` turns red.
2. The menu is given the assistant's words: `FromTheMenu_ARecordThatCannotBeReadSaysItCouldNotTell` turns red.

## HIG

No control was added. The words are Russell's; the code only chooses them. The Mac's notes quote "Writing": "When an error message is necessary, display it as close to the problem as possible, avoid blame, and be clear about what someone can do to fix it."

## For documentation 12

`SiteRelease` has two lists, as on the Mac. `CouldNotRead` holds records that exist and cannot be read, including a folder in the record's place. `StillPinned` holds records that were read and could not be moved. A folder at a record's path counts as there.

## Set aside

- Mixed case: one record cannot be read while another was moved or could not be moved. "Nothing about its website was changed." is then untrue. Built exactly as the Mac does today: both paragraphs, with "could not tell" first. Nothing was designed for this; it is parked for Russell with the Mac's question.

## Parked

- None of its own. The Mac's mixed-case question covers Windows too.

## Self-check

1. One invariant. 2. The tests-first commit builds, and its red tests are named above. 3. Only my own classes, the roll-over classes and every source-scan class were run; no suite was run and no UI class was run. 4. Two must-fail rows; each `find` occurs once; none were run. 5. The C# follows the file it is in. 6. No interim state. 7. Both strings match the contract. 8. One thing is set aside (above).
