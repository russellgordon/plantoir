# Batch 1i: shared build (#870, #919, #937, #940, #1128)

Started 13:29 on 2026-12-23; hard stop 16:49. Scripts only, no Xcode.

- **#870**: `scripts/toolchain_paths.py`; a folder that cannot be listed counts
  as changed. No junction or link code. Still passing one over: `deploy.sh`'s
  `find` and the Mac app's `BuildFreshness.newestChangeDate`, so no shared
  contract case was added: it would be red on the Mac.
- **#919**: not built. Every page Quartz emits is `.html` (404, folderPage,
  contentPage, tagPage and aliases, read in the image), so nothing a teacher
  builds is missed; the issue's decisions are open, and three of its readers
  are `deploy.sh`, Swift and C#.
- **#937**: `markdown_code.fenced_blocks_the_site_shows`, used by the
  simulations, sketches, figures and runnable code. `fenced_blocks` is left as
  it was: Windows' suite compares its own copy with it page by page
  (`TheWalkerAgreesWithThePythonOnGeneratedPages`).
- **#940**: `videoRules.js` and `build_site.patch_youtube_addresses`. The six
  untitled players in the ready-made courses are not done.
- **#1128**: `build_site.patch_video_embed_size` reads the picture form too.
  Measured on a built site in Chrome and WebKit: 400 px at a 1300 px window.
  Help is not changed.
