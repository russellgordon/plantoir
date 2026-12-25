INVARIANT: a video whose name ends in .m4v plays on the class website however it is typed.

# A video whose name ends in .m4v (ruling 225.G4)

Premise check, at ff7f569c1, in `scripts/build_site.py` `patch_video_embed_size`:

- `![Our experiment](Media/clip.m4v)` already played: `videoExtensionRegex`,
  Quartz's own list for the picture form, holds `m4v` (line 8297; any capitals
  since ruling 222.6, line 8299).
- `![[clip.m4v]]` did not: the double bracket form's list (Quartz's at 8324, the
  build's at 8330) had no `.m4v`, so the page said "Transclude of clip.m4v".

What changed: `.m4v` in the build's list, and nothing else in the product. The
size, the name a screen reader hears and capitals come with that branch. The
stock lines the change looks for are as Quartz has them.

- **A section already built.** `PLANTOIR-VIDEO-SIZE` marks a changed `ofm.ts`,
  which is not changed again. The marker is in no release (`git grep` at v1.9.3:
  none), so no teacher's course folder holds an older form, as for 222.6 and
  222.7. The marker keeps its name. A section built by a development build since
  #1081 needs one full rebuild to gain this.
- Contract: `videoEmbeds` (`rule`, `rulings`, five cases). No Swift or C#
  reads it.
- Help: nothing owed; `help/pages/media.md` names no ending a video must have.
- No words and no interface: there is no HIG section to cite (the page says so).

## Proof

- `scripts/check_video_rules_against_the_site.py` in `quartz-teacher:dev-test`:
  before, 5 problems, all "Transclude of"; after, 101 cases and 15 videos, none.
- A page with both forms, a width, and `.M4V` in both, built by Quartz itself
  with the build's changes made to it, holding a real .m4v: all five play in
  Chrome for Testing and WebKit, sent as `video/mp4` or `video/x-m4v`.
- Must-fail rows: `vm-tools/guest/225-q-mustfail.json`, all red.

## Windows

The PC runs this same `scripts/build_site.py`, from the scripts shipped with the
app, so it needs no code of its own. `PythonToolchainTests` runs
`test_embeds_and_watcher.py` there. The site's own reader needs the image, so
it does not run on a PC.

Written, not built: `WikiLinks.AssetExtensions` gains `.m4v` (from the review),
or an assistant's plan said “clip.m4v” doesn’t match any page in this section.
Pinned by `WikiLinkTests.AnEmbeddedImageIsAnAttachmentNotAMissingPage`; must-fail row
in `vm-tools/guest/225-q-win-mustfail.json`. The Mac has no such list and no such
sentence, so it needs nothing.

## Set aside, not built

- `.avi`, `.wmv`, `.flv`, `.mpg` and `.mpeg` still play only as a picture is
  typed, and `.ogv` only with double brackets.
