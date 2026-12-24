# Video addresses and the ready-made courses' titles (#940)

Started 00:59 on 2026-12-24; hard stop 03:29. No Xcode, no Windows machine.

- **Items 1 and 2 were already on dev** (e0bcab79b and 71e00a1ff, batch 1i):
  a picture in a folder ending in v stays a picture; live, showcase and
  manage addresses play; `end=` is kept. Each has its `videoEmbeds` case.
- **Item 3, here**: the six YouTube players in ADA1O, ATC1O and CHC2D have
  titles, written from each page's own words about the film. Help's three
  subject pages show the line as the course has it.
- **Neither app has a copy.** Course pages and Help are shared files.

## Waiting for a ruling

- A YouTube address that is not one video or a playlist (a channel, a clip, a
  mistyped address) stays a broken picture and the build says nothing. Vimeo
  has a sentence for this (`videoEmbeds.notes.notAVideo`); YouTube has none.
- A teacher's own video file has no title, whether or not words were typed.

## Set aside, not built

- `www.youtube.com/live/...` and `/shorts/...` typed without `https://`, and
  `vimeo.com/...` typed without it, stay a broken picture with no note.
- `vimeo.com/showcase/<id>/video/<id>/<hash>` stays a picture, with the note.
- An `<img>` typed as HTML with a YouTube address becomes Quartz's own
  player, with no title.
