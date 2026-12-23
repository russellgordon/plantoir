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
   15.7.7, and Russell's decision of 2026-11-14 was no older 15.x guest, so
   having one at all is his to allow. A Tart guest made from an older 15.x
   restore image is enough: no website builder is involved.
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

Must-fail rows for the app's half of this batch: `vm-tools/guest/batch-1f-mustfail.json`.
Seen red by hand instead: the launchers' half of #969 (six failures before the
change, `scripts/test_helper_bootstrap.py`).
