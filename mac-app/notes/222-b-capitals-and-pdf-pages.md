INVARIANT: a video and a PDF work the same in both ways of typing them, whatever the capitals, and a PDF opens at the page typed.

# Capitals and PDF pages (#1174, rulings 222.6 and 222.7)

Premise check, on the tree at 879e1af7b: both entries were still to do, as the
work file says. One thing it does not say: `HANDOUT.PDF#page=3` lost its page in
BOTH forms, because Quartz's `splitAnchor` keeps "#page=3" for ".pdf" in small
letters only. The invariant covers it, so it is done here
(`patch_pdf_page_in_capitals`, `quartz/util/path.ts`).

- `scripts/build_site.py`: `patch_video_embed_size` (the ending in any capitals;
  `plantoirPdfPage` adds what follows the "#" to the frame's address alone, so
  the name is unchanged) and `patch_pdf_page_in_capitals`.
- Contract: `videoEmbeds` (`rule`, `rulings`, `casesRule`; six new cases, four
  given a `src`). No Swift or C# reads it: nothing to copy.
- Help: one line in `help/pages/media.md`, the page's own words.
- Neither marker was in v1.9.3, so no course folder of a release holds an older
  form of these changes.
- A small site built by Quartz itself in `quartz-teacher:dev-test`, with these
  changes made to it: every spelling had the right address, and so did a "%"
  after the "#", which would otherwise have stopped the build.

## Set aside, not built

- `.ogg` and `.3gp`, as before; `.OGG` typed as a picture now gets the video
  player that `.ogg` gets, where it was a broken picture.
- The two forms know different lists of videos, Quartz's own: `.m4v`, `.avi`,
  `.wmv`, `.flv`, `.mpg` and `.mpeg` play only as a picture is typed, `.ogv`
  only with double brackets.
- `![words](clip.mp4#t=30)` is still a broken picture, and `#t=30` on a sound
  file or a video still does not start it part way.
- A lone "%" after the "#" of a PDF typed as a picture: not tried.
