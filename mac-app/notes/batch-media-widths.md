# Media widths (#1140, #1128)

Started 23:47 on 2026-12-23; hard stop 01:47. Scripts, Help and one skill
line; no Xcode, no Windows machine.

- **#1140**: `build_site.patch_picture_embed_size`, on every build.
  `![words|400](Media/picture.png)` is 400 points wide and its description is
  "words", as `![[picture.png|words|400]]`.
- **#1128**: the build already did both video forms on `dev`. Added here: the
  built-site check of them, and Help's sentence, which covers the form with a
  description for pictures and videos alike.
- **Neither app has a copy of the rule.** Both previews show the built site,
  and `videoEmbeds` is read by no Swift or C# code. Nothing to copy.

Measured on a real build (EXC2O, toolchain image), pixel ratios 1 and 2,
Chrome for Testing 148 and WebKit 2359: picture and video 400 points wide in
both forms. With `origin/dev`'s `build_site.py` the same check is red in
Chrome: the picture is 630 wide and its description "a wide picture|400".

## Set aside, not built

- `![[picture.png|Lesson 3]]` draws the picture 3 points wide: Quartz's own
  expression takes any number that ends the words. The other three forms do not.
- `![words|400][label]`, with the address given elsewhere on the page, keeps
  the picture's own width.
- The words typed for a video (`![words|400](Media/clip.mp4)`) reach no one:
  the player carries no title.
