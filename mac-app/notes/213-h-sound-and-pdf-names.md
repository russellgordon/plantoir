INVARIANT: a student who hears a page instead of seeing it is told what each sound file and PDF on it is: in the teacher's words, or else by the file's name.

# Names for sound files and PDFs (#1168, ruling 213.12)

Started 10:07 on 2026-12-24.

- `scripts/build_site.py`, `patch_video_embed_size`: `plantoirVideoLabel` names
  all three. A sound file's `<audio>` carries `aria-label`, a PDF's `<iframe>`
  carries `title`. Nothing else in either tag changes.
- A size (`|300`) is never part of the name, as for a video (ruling 213.12).
- `![[b.pdf#page=3]]` with no words is named by the file: Quartz copies what
  follows the "#" into the words, so words that only repeat it count as none. The same
  for a sound file and a video (`![[clip.mp4#t=30]]`).
- Contract: `videoEmbeds.rule`, `rulings`, `casesRule`, 21 cases (`sound`,
  `pdf`, one more `video`). No Swift or C# reads `videoEmbeds`: nothing to copy.
- From the review of 211-g, LOW 1: `keptByUndoOffTheWebsite.leftAlone`,
  documentation 05 and that piece's notes no longer claim a ruling that a kept
  FOLDER is published. The behaviour is the same. No test reads that text.
- Help, `media`: two short sentences, and a line for `![[name.mp3]]`.

## Checked

- `scripts/test_embeds_and_watcher.py`: 1 red before, 22 green after.
- `scripts/check_video_rules_against_the_site.py` in `quartz-teacher:dev-test`
  with this branch's scripts, contracts and support mounted: 12 problems
  before, 0 after (61 cases); after the review, 7 more red first, 0 after
  (70 cases).
- One page built by the image's own Quartz (`npx quartz build`, with only this
  change made to `ofm.ts`): both names are in the page's HTML, with quotation
  marks, "&", "<" and Japanese words escaped and whole. Not a whole Plantoir
  build, and not listened to with a screen reader.
- Help `--check` 0 failures; Help's tests pass under `python3 -B`.

## Owed

- A Windows clerk: `PythonToolchainTests` (or `python scripts\test_embeds_and_watcher.py`,
  `test_contracts.py`, `test_how_i_teach.py` directly), then one preview of a page
  with `![[a.mp3|words]]` and `![[b.pdf]]`, reading `aria-label` and `title` in
  the page's HTML. No app class changes.
- `verify.sh` in the gate; `verify-deploy` on both platforms before a release.
- Must-fail rows, matched but not run: `vm-tools/guest/213-h-mustfail.json`.
- From the review of 211-g, LOW 4, a Mac test: nothing goes red if
  `KeptByUndoLeftOffReport.noteOnTheTrail(from: text)` leaves
  `ScheduledDeploy.swift`.

## Set aside, not built

- Words that only repeat what follows the "#" (`![[a.mp3#intro|Intro]]`) count as
  none, so the file's name is heard.
- `![words](Media/b.pdf)` and `![words](Media/a.mp3)` make a broken picture, not
  a frame or a player, as before.
- Words holding formatting (HTML tags, `*italics*`, `#tag`, `==highlight==`) show as typed text,
  not a frame, as before.
