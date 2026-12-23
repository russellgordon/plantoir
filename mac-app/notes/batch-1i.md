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

## Fix round 1

Started 13:56 on 2026-12-23; hard stop 15:56. Findings:
`vm-tools/briefs/2026-12-23-pm-review-1i.md`. Rulings 140 and 141.

- **H1 (#937)**: the reader is rewritten (`markdown_code._SiteBlocks`): it
  follows CommonMark's containers line by line, adds Quartz's empty line after
  a callout's title, and knows `$$` blocks, tables, page settings and the
  quizzes' added lines. A page that comes to a place where the site's parser
  is irregular is read by the plain `fenced_blocks`, as before #937.
  - Fuzz, with the callout and quiz steps, maths, GFM and page settings in the
    comparison: 0 blocks lost in 200,000 ordinary pages (449,813 blocks) and 0
    in 800,000 tangled ones (558,391 blocks). The first reader of this branch
    lost one in 102 of 20,000 ordinary pages and 47 of 40,000 tangled ones,
    by the same fuzz. The 19 of the first fuzz were not kept page by page;
    their shapes (an unclosed or badly indented fence in a list) are in the
    tangled set.
  - The cost: 7.7 % of the ordinary pages are read the old way, so a
    commented-out simulation on one of those is still prepared.
  - Pinned in `test_markdown_code.WhereAFenceDoesNotOpenTests` and, for
    simulations and sketches, in three contract cases each; both site checks
    now take the callout step first.
- **M1 (#870)**: the Mac-only skip is back on `DeploySHAsksTheSameQuestion`;
  the new class has none.
- **L1, L2, L5**: words only, as the review gave them.
- **L3 (#940)**: only a hexadecimal part is sent as the privacy part; a new
  contract case. **L4**: `test_a_runnable_block_the_site_does_not_open_is_not_a_runner`.
- **#1128, Help**: the line is on the Media page; both lines say points.

### Measured for #1128 (ruling 141)

A real build of a one-page class site from this branch, in the toolchain
image; Chromium 159.0.8154.6 and WebKit 26.0 (Playwright), a 1300-point
window. Picture: 800 by 500 pixels, black and white columns one pixel wide.
Video: 1600 by 1000 pixels, columns two pixels wide. Widths in CSS pixels
(points), the same in both browsers at ratio 1 and at ratio 2:

| On the page | Shown at |
|---|---|
| `![[lines.png\|400]]` | 400 by 250 |
| `![[clip.mp4\|400]]` | 400 by 250 |
| `![words\|400](Media/clip.mp4)` | 400 by 250 |
| `![words\|400](Media/lines.png)` | 650 by 406: the size is NOT read, and "words\|400" is the picture's description |

- Sharpness at ratio 2, from a screenshot of each: the picture is 800 screen
  pixels across, alternating 0 and 255, so every pixel of the file is drawn;
  the video the same, 1 to 253.
- Both files in the built site are byte for byte the ones in Media (SHA-1):
  nothing is resized or re-encoded.
- The last row is a picture, not a video; it is so on `dev` too, and nothing
  was built for it.
