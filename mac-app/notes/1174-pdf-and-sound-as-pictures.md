INVARIANT: a PDF or a sound file typed as a picture is shown as the double bracket form shows it, with the words typed as its name; a real picture comes out byte for byte as before; a change that finds nothing to replace stops the build.

# A PDF or a sound file written the way a picture is (#1174, ruling 220.9)

- `scripts/build_site.py`, `patch_pdf_and_sound_as_pictures` (documentation 06, C2-40). The
  build exits 1 when it, or the video's change whose namer it uses, cannot be made.
- Contract: `videoEmbeds` (`rule`, `rulings`, `casesRule`, 20 cases). No Swift
  or C# reads it: nothing to copy.
- `verify.sh`, the page-authoring example with a PDF: it still looked for the
  frame without the `title` that #1168 added, so it is given the title.
- Checked with whole builds of the Example Course by `build_site.py` in
  `quartz-teacher:dev-test`, with and without the change: of every file in the
  site, only the page with a PDF and a sound typed as pictures differs.

## Set aside, not built

- `.ogg` and `.3gp`: Quartz takes them for a video in this form.
- A web address ending in `.pdf` or `.mp3` typed as a picture gets the frame or
  the player too, as a web address ending in `.mp4` already does.
- A video typed as a picture with capitals in its ending, or with `#t=30`, is
  still a broken picture.
- `![[name.pdf#page=3|words]]`, the double bracket form with a page AND words,
  loses the page (Quartz's own, seen in the built site); the picture form keeps it.
