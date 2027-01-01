---
name: plantoir-app-recordings
description: Use when a Plantoir course page should show an app running - "what the finished game looks like", "a short video of the app", "a screenshot of the running program", "show what students will have at the end of today", a demo clip instead of a live demo. Says when a still is enough and when a video is better, how to build the code students will actually have (not the full solution), how to get a clean frame with nothing behind the window, how to take a still of the window alone, how to drive the app with real mouse clicks and record only its window, how to check every take, and how to put the picture or video on the page. It works on a Mac only.
---

# Recording an app for a course page

A page sometimes needs to show a program **running**: the finished state of
the day's work, a game being played, what a button does. This skill makes a
still or a short silent video of the app's own window, with nothing else in
the picture, and puts it on the page. This file is managed by Plantoir and
is replaced when Plantoir updates; do not edit it, and write nothing inside
this skill's folder.

To change the words on a page, edit the page's file yourself. Do not look
for a plantoir tool that does it. Before your first edit, back up the course
with the plantoir tools.

**It works on a Mac only.** On Windows, say so in one sentence, and offer
pictures the teacher takes of the app's window instead: section 16 of the
`plantoir-page-authoring` skill
(`.claude/skills/plantoir-page-authoring/SKILL.md`, the same file is at
`.agents/skills/plantoir-page-authoring/SKILL.md`) says how wide and how to
check them.

On a Mac it drives the teacher's screen. **Say which apps you will open and drive,
and wait for the teacher's go-ahead** before the first click, unless they
have already said to go ahead in the same request. Tell them to leave the
mouse and keyboard alone during each take, and say when the screen is theirs
again.

## 1. A still or a video?

- **A still** when nothing on the screen changes, or one moment says it all:
  a layout, a screen whose buttons do nothing yet, a result.
- **A video** when the point is a change: clicking makes the score go up, a
  message changes, a button turns off at the end, a New Game deals a
  different deck. Keep it short (about 20 to 30 seconds) and silent.
- Several stills can replace a video for a page that will be printed: a
  video does not print.

## 2. Build what students will have, not the full solution

Show what a student has **if the day's core work is done**, not the teacher's
finished solution with every extension. If the course keeps the code at each
stage, copy the project to a scratch folder and put in the files for the
last core step. Never record from a student's repository or from the
teacher's working copy, and never from a project whose window, file header
or title shows a person's name.

Build without signing:

```text wrap
xcodebuild -project App.xcodeproj -scheme App -configuration Debug -derivedDataPath <scratch>/build CODE_SIGNING_ALLOWED=NO build
```

## 3. Appearance

Use the appearance the Mac is already in, and change no setting of the
system or any app. Many teachers want **Dark Mode** pictures, because a light
picture glares on a dark page in a dim room. If the Mac is in Light Mode and
the teacher wants dark, ask them to switch it. Do not switch it yourself.

## 4. A clean frame: nothing behind the window

Nothing but the app may show in a picture. A still (section 5) and a video
(section 6) each take **one window, by its window number**, so nothing
behind it or in front of it is in them. The steps here keep a click that
misses from landing in another app, and keep the teacher's own windows off
that monitor while you work.

1. **Pick a monitor** that does not hold the teacher's chat, landscape if
   there is one (list them with `NSScreen.screens`: name and frame).
2. **Hide every app:**
   `tell application "System Events" to set visible of (every process whose name is not "Finder" and background only is false) to false`
3. **Start the backdrop** (`tools/backdrop.swift`, below), a plain borderless
   window covering that monitor. Make it **dark**, never white. **The
   backdrop comes up in front of everything, the app included**, so start it
   before the app; if you start it again later, bring the app to the front
   again afterwards (`set frontmost of (first process whose unix id is
   <pid>) to true` in System Events) and check that it is there.
4. **Open the app** with `open -n <path>.app`, and note its process id.
   Address it as `first process whose unix id is <pid>` in System Events.
   Another copy of the same app, run from Xcode, may already be open, and
   `process "Name"` then finds the wrong one.
5. **Place its window** on that monitor with System Events (`set position of
   window 1 to {x, y}`), and read back its position and size.
6. **Get its window number**: `rec windows <pid>` (`tools/rec.swift`) lists
   each of the app's windows with its number, position, size and title. An
   open sheet or menu is a window of its own there; take the app's window.

## 5. A still: the window only

Capture the window itself, never a region of the screen:

```text wrap
screencapture -x -o -l <window number> out.png
```

`-o` leaves out the shadow, so the corners are transparent and the picture
sits well on a light or a dark page. The window number is the one from
step 6 of section 4. A window of fixed size (a small game) is captured as it
is, and embedded at `|400` when its text must be read.

## 6. A video: real clicks, the window only

**A video is of one window, by its window number, never the screen or a
region of it.** A notification, a chat or another window can come up at any
moment, and it may hold a student's name.

1. **Measure each control** once with System Events: the position and size
   of each `button` (often inside `group 1 of window 1`). Its centre is the
   click point.
2. **Drive with real mouse events** (`tools/mouse.swift`): the pointer glides to
   the point and clicks, so viewers can follow it. Accessibility clicks
   (`click button`) show no pointer.
3. **Log what the app shows** after the take (the values of `every static
   text`), so the take can be checked without watching it.
4. **Record the window** with ScreenCaptureKit (`tools/rec.swift`):

   ```text wrap
   rec out.mov <seconds> <window number>
   ```

   The number is the one from step 6 of section 4. It records at the
   display's scale with the pointer showing, and stops by itself. Whatever
   is in front of the window or behind it is not in the video. The app's own
   sheets, menus and popovers are, where they lie over the window. Keep the
   window the same size through the take.
5. **Keep the pointer moving through the closing hold**
   (`tools/nudge.swift`, 1 point back and forth, no clicks).
   ScreenCaptureKit's file writer drops the last frame when nothing on
   screen changes after it, so without this the final state (the "Game
   over" message) never appears in the file.
6. **Never use `screencapture` for a video.** Its video modes film the
   screen, not one window, and a long take can hang and write no file.
7. **Random behaviour** (a button that picks one of several decks): run the
   take again until the random choice shows what the page needs, checking
   through the logged text, rather than editing the app.
8. Give each take a new file name.

## 7. Check every take before it is used

- Sample about six frames across the video (`tools/frames.swift`) and look at
  them: the first state, the changes, and the **last frame**, which must
  show the final state. `frames take.mov frames.png` also writes that last
  frame at full size, as `frames-last.png`.
- Look at that full-size frame: the window fills it, its four rounded
  corners are plain black, and nothing else is in it.
- While a window is being recorded, macOS draws a small grey sharing badge
  where its red, yellow and green buttons are, so it is in the video. If the
  page needs the real buttons, use a still.
- Compare the driver's log with the frames.
- Look at a still at the width the page will draw it.

## 8. Put it on the page

- Convert the video for the web:
  `avconvert --source take.mov --preset PresetHighestQuality --output name.mp4`
- Copy the still or the `.mp4` (never the `.mov`) into the course's `Media`
  folder, named for what it shows.
- A still: `![[name.png|400]]`. A video: `![[name.mp4]]` draws a player with
  controls at the full width of the page, and `![[name.mp4|400]]` sets its
  width in pixels, as for a picture.
- Above it, say in words what the video shows (what is clicked, what
  changes, how it ends) and that it has no sound. That sentence is the
  video's description for a student who cannot watch it.
- Note in the page's `%%` teacher-only block how it was made: which code,
  which clicks, what it ends on.

## 9. Restore the screen

Quit the app and stop the backdrop **by their process ids** (never `killall`:
the teacher may have their own copy open), then unhide every app:
`set visible of (every process whose background only is false) to true`.
Tell the teacher the screen is theirs again.

## 10. The tools

Five small programs are in `tools/` beside this file. Compile each into the
scratch folder, never beside its source:

```text wrap
swiftc -swift-version 6 -O .claude/skills/plantoir-app-recordings/tools/rec.swift -o <scratch>/rec
```

(The same files are at `.agents/skills/plantoir-app-recordings/tools/`.)
`swiftc` comes with Xcode. The first run asks for Screen Recording and
Accessibility permission for the terminal or app that runs them: tell the
teacher before it appears, and let them answer it.

- `tools/backdrop.swift`: a dark borderless window covering one monitor,
  picked by its name (`backdrop "Monitor name"`). It cannot be hidden and
  ignores the mouse.
- `tools/mouse.swift`: glides the pointer to a point and clicks there
  (`mouse x y`).
- `tools/nudge.swift`: moves the pointer 1 point back and forth for a number
  of seconds, without clicking (`nudge x y seconds`).
- `tools/rec.swift`: lists an app's windows with their numbers
  (`rec windows <pid>`), and records one window to a `.mov` with
  ScreenCaptureKit for a number of seconds
  (`rec out.mov <seconds> <window number>`). It needs macOS 15 or later.
- `tools/frames.swift`: prints a video's length and size, writes six
  sampled frames side by side to one picture, and the last one whole beside
  it (`frames take.mov frames.png`).
