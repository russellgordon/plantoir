# Batch 1f: the oldest macOS, the builder's words, the support page, Grove's switch

Base `origin/dev` 7eb114a4c. Started 13:40 on 2026-12-23; hard stop 17:00.

## #966: macOS 15.7.7 or later

Settled: Xcode 27.2 accepts the three-part deployment target. Built Debug from
`project.yml` with `15.7.7`: `LSMinimumSystemVersion` is 15.7.7 and both
`Plantoir` and `Plantoir.debug.dylib` carry `minos 15.7.7`.

`site/` is not rebuilt here: it mirrors the live site, whose download is still
1.9.3, which does run on 15.0. The release cut rebuilds it.

**The notice to an older Mac is not built, because it is not proven.** The
approved words (drawing 7 of the third prototype page):

> **Plantoir 2.0.0 requires macOS 15.7.7 or later**
> This Mac has an earlier macOS, so the update can’t be installed yet.
> To get it, open System Settings, choose General, then Software Update, and
> update macOS. Plantoir then offers the new version.
> Until then, the Plantoir you have keeps working.

What a test needs:

1. **A guest on a macOS from 15.0 to 15.7.6.** The macOS 15 guest here is
   15.7.7. Russell allowed one older guest for this proof on 2026-12-23
   (ruling 151): made once, used before 2.0.0, then deleted. A Tart guest made
   from an older 15.x restore image is enough: no website builder is involved.
2. **The released 1.9.3 in it**, taking its feed from a rehearsal address. The
   feed must be signed with the `plantoir-macos` key, or 1.9.3 refuses it, so
   the test feed is a release rehearsal, not something to put on the live site.
3. **A feed with two new items:** 2.0.0's own (`minimumSystemVersion` 15.7.7)
   and the notice (`minimumSystemVersion` 15.0, `maximumSystemVersion` 15.7.6,
   `informationalUpdate`, a `link`, no enclosure, the words above).
4. **Five things to see.** On the older guest: the daily check shows the notice
   by itself; Check for Updates… shows it too; Learn More… opens the support
   page at "What you need"; there is no Install button. On the 15.7.7 guest:
   2.0.0 is offered and the notice is never seen. After Skip This Version, note
   whether the next release's notice still shows.
5. **Then the code:** `update_feed.py` writes the notice at a cut, and
   `update_feeds.py` learns that an item may have no download. Today
   `problems_with` reports such an item, `newest_item` could pick it, and
   `items_by_build` holds one item per build, so the notice needs a build
   number of its own, below the release's.

## #969: the website builder cannot start

The two facts:

- **Is the course added when the builder fails? No.** Setup works in a hidden
  folder and the course is moved to its own name only when setup succeeds
  (`NewCourseCreator.finishTheRun`, since #899 U4c-7). So the first sentence is
  the drawing's other form, "ICS3U was not added." The drawing's next sentence,
  "Then open ICS3U and choose Preview", would then be untrue, so it shows only
  for a preview.
- **`kern.hv_support`** answers 1 on this Mac and 0 in a macOS guest (the
  issue's measurement). It is asked after the check for a builder already
  answering, so it can never stop one that works, and a Mac that gives no
  answer goes on as before.

Also found: a builder that already existed and refused to start ended
`setup.sh` and `deploy.sh` at once under `set -e`, which is why the issue's
transcript stops at the raw FATA line with no sentence after it. Both now go on
to the restart and the closing words, as `preview.sh` did.

**The wait is longer in one case.** A builder that refuses to start used to end
`setup.sh` and `deploy.sh` in seconds, on the raw line. They now wait, restart
it and wait again, as `preview.sh` always did, so the sentence comes about
three minutes later. The restart can save the run
(`test_one_refused_start_is_retried`). Only a Mac whose `kern.hv_support` is 0
is told sooner than before.

**After a course that was not made** the message ends "Restarting the Mac
usually fixes this. Then add the course again." (ruling 150). It is said for
every course being made: a new one, one made for reference, and the example
course. A preview, a deploy and a share of unit plans keep their words. All of
them are `contracts/app-rules.json` → `builderTrouble`, the Mac's alone.

Left as it is, because the words are Russell's: a deploy or a share of unit
plans says that the builder could not start, not that the section was not
deployed.

The symbol is the app's own for a problem that stops a teacher (the stop sign),
not the drawing's triangle: one symbol per meaning, app-wide.

Owed: the proof in a guest (`vm-tools/mac-rehearsal.py 26 --keep`, then Add
Example Course) needs a build that can run there, so it waits for a candidate.

## #967: the support page

Words as approved. Approving by team ID on a managed Mac is still untried; if
it does not work, that half of its sentence goes before the site is deployed.

## #891: "Use Grove-specific terminology"

Put back by reversing the commit that took it out (f9925bceb), so it does what
it did before; then its words were changed. The label is Russell's (ruling 105)
and stands alone: the old caption is not restored, because he has since ruled
that the interface carries no explaining lines. The command line asks the same
words with a question mark.

The stored setting keeps its older name (`use_lcs_terminology`), and so do the
contract's `lcs` list and `usesLCSTerminology`. Windows' tests already read
those when they are there, so they do not go red.

### What Windows must copy (#920)

Read in Windows' code at this branch's head, not run there. **The switch stays
on Windows**: item 2 of #920, which removes it, no longer applies, nor does the
part of item 3 that drops its tests, nor what its "What goes red" list says
about the `lcs` keys (they are back).

1. `NewCourseDialog.cs` line 719: the label becomes "Use Grove-specific
   terminology", pinned to `shared-rules.json` → `wizard.terminologySwitchLabel`.
2. `NewCourseDialog.cs` lines 720 and 721: the caption under it goes.
3. Keep `use_lcs_terminology` as the key written (line 1685), and keep
   `LcsSharedFolders`, `LcsSharedFiles`, `SwitchingFactoryItems` and the
   `useLcs` parameters. They already do what the contract says.
4. A fault Windows has today, not from this branch: with "This is a club" on,
   turning the switch puts the curriculum folders back into the club's shared
   folders. The `Toggled` handler (lines 705 to 717) stops after
   `SwitchingFactoryItems`; the Mac then takes them out again for a club
   (`NewCourseWizardView.swift`, the switch's `onChange`; #267).
5. `WizardSkeletonToggleTests.cs`: the floor goes from 15 to 17 cases, the
   `lcs` list is compared always, and the comments that say the switch is gone
   are corrected. `ClubWizardTests.cs` reads `usesLCSTerminology` without its
   fallback, and its comment that says the switch was removed goes.
6. Neither class should go red when this contract arrives: both allow the `lcs`
   keys, the new cases' symbols are already resolved, and 17 is above 15.
7. Comments that still say "LCS-specific terminology" or "LCS-terminology":
   `WizardDefaults.cs` line 8, `TerminologyAndContentTests.cs` line 7.
8. The rest of #920 is unchanged: Grove Colours under two ids (item 1), the
   invented sample names (items 4 and 5).

Nothing for Windows from #966, #967 or #969: `builderTrouble` is the Mac's
alone, for good.

Must-fail rows for the app's half of this batch: `vm-tools/guest/batch-1f-mustfail.json`.
Seen red by hand instead: the launchers' half of #969 (six failures before the
change, `scripts/test_helper_bootstrap.py`).
