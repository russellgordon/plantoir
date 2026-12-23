# Batch G: shared build and site (2026-12-22, started 23:36, hard stop 00:51)

Tests seen red first. Real builds: the image `quartz-teacher:dev-test` with
this branch's `scripts/`, `support/` and `contracts/` mounted, on a made-up
course; `verify.sh` was not run.

- #938: `test_geogebra.py` red 2 of 43 on the old scans, then green;
  `check_geogebra_rules_against_the_site.py` passes in the image with the two
  new cases (19). The figures' scan keeps all four spaced openers: no gap.
- #1058: `task_boxes.mjs` red (342.6 against 318.6 px), then level. Each
  build here was a new section (the work copy lives in the container, which
  was removed each time), so a section made by a released version is covered
  by the wiring test alone, for #1058, #1081 and #703 alike. The
  made-up course has no verify fixture, so that check's storage step fails on
  both sites alike; the gate runs it on the real fixture.
- #1081: `check_video_rules_against_the_site.py` red on 3 of 5 forms, then
  green; the built page read back. No playable video was measured (no ffmpeg
  here): the height following the width is the browser's own rule.
- #888: a hidden folder and a hidden page are built, in the search index, the
  sitemap and the feed, and missing from the sidebar only. Every other
  statement of the intent says the same, so the contract's words changed.
- #703: 60 temporary pages in a running preview's work copy end `dev`'s
  server at the first and not this branch's. The backslash half was not run on
  Windows.

Fixes after the review (started 23:49, hard stop 00:29):

- The three changes match a file with CR LF line endings and keep them: red
  for all three on the old helper. Not run on Windows: its gate should read
  one built `base.scss` for `PLANTOIR-EMBEDDED-LIST-INDENT`.
- #1081: words that end in a number are not a size. Red in the image on
  `|Lesson 3` (3 px) and `|Unit 1, Day 4` (4 px), then green. A picture's
  branch is Quartz's own, as on `dev`.
