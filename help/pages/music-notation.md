---
id: music-notation
checked: 2.0.0
covers:
- contracts/shared-rules.json
- contracts/toolchain.json
- scripts/music.py
- scripts/kept_downloads.py
- support/agent_guidance/skills/plantoir-page-authoring/SKILL.md
- mac-app/QuartzTeachers/Models/SectionProblemsWording.swift
keywords:
- music
- notation
- sheet music
- score
- staff
- notes
- tune
- melody
- scale
- rhythm
- percussion
- drum
- clapping
- instrument
- sound
- play button
- ABC
- abc notation
- MIDI
- was not built
- no internet
- offline
description: Type a tune in a short block, and the class website draws the notation and plays it when a student presses Play.
---
A page can hold a tune that students see as notation and hear when they press Play. You type it in a block, in ABC notation, which writes music with ordinary letters. The class website draws it.

## Write the notation

1. In Obsidian, start a block with three backticks and the word `abc`.
2. Type your settings, one to a line, each starting with one percent sign.
3. Type the tune in ABC notation. It starts with an `X:` line, and `K:`, the key, is the last line before the notes.
4. End the block with a line of three backticks.

```text wrap
```abc
% alt: The G major scale, going up, with sol-fa names under the notes.
% sound: flute
X:1
T:A scale to sing
M:4/4
L:1/4
Q:1/4=90
K:G
G A B c | d e f g |]
w: do re mi fa sol la ti do
```

> [!note]
> The example stops before the block's last line. Remember the three backticks that close the block.

{{picture:music-notation-1}}
alt: An abc block as typed in Obsidian, with its sound line and its line of notes marked.

5. Preview the section while this {{machine}} is connected to the internet. The part on downloading below says why.

In the example, `T:` is the title, `M:` the time signature, `L:` the length of a plain letter, `Q:` the speed, and `w:` the words under the notes. Put one tune in a block. A second tune in the same block is not drawn.

Write a few bars to a line, as printed music does. The website breaks a long line at its bar lines.

Obsidian shows the block as text, unless you have added an add-on that draws ABC notation. Plantoir does not add one.

## Choose the sound

The settings go at the very top of the block, before the `X:` line. Every one of them can be left out.

| Setting | What it does |
|---|---|
| `% alt:` | What a screen reader says in place of the notation. Without it, the title, key and time signature are said. |
| `% sound: flute` | The sound the tune plays in. Without it, a melody plays on a piano and a rhythm on a wood block. |
| `% sound V:2: cello` | The sound of one voice, in a tune that has `V:` lines |
| `% chords: piano` | The sound of the chord symbols. Without it, they play in the tune's own sound. |
| `% play: no` | Shows the notation with no Play button |

The sounds are the 128 of the General MIDI list, such as `violin`, `trumpet` or `acoustic grand piano`. Type the name in plain words. The sound's number on that list, from 1 to 128, works too.

## A rhythm with no melody

Write a rhythm on a percussion clef by adding `clef=perc` to the `K:` line. It plays on a wood block.

```text wrap
```abc
% alt: Four quarter notes, then two half notes.
X:1
T:Clap this rhythm
M:4/4
L:1/4
K:C clef=perc
B B B B | B2 B2 |]
```

- **To choose another sound**, name it as you would for a melody, such as `% sound: taiko drum`.
- **Every line of the staff plays the one sound.** A part for bass drum, snare and cymbal is heard as one instrument.
- **For a rhythm under a melody**, `% sound:` names the melody's sound, and the rhythm keeps its wood block. To choose the rhythm's sound too, name it for that voice, such as `% sound V:2: taiko drum`. Put each `V:` line on a line of its own. A voice written as `[V:2]` within a line of notes ignores the sound named for it.

## The first preview downloads the sound

The first time a preview or a deploy meets a sound, Plantoir downloads it onto this {{machine}} and keeps it. That takes an internet connection. Every later preview and deploy uses the copy that was kept.

- **Preview once, connected, after you use a new sound.** Do it before you schedule a deploy. A scheduled deploy that meets a new sound with no connection stops at its hour.
- **One copy serves the whole working folder.** Every course and section in it shares the sound.
- **The kept copies stay with this working folder on this {{machine}}.** After you move or rename the working folder, or copy it to another computer, preview each section once with the internet.

With no connection, a preview or a deploy that needs a new sound stops. No website is made, and the last one you deployed is left as it was. Plantoir says the section was not built, and lists each sound that was not downloaded in a table, with the page that uses it.

A tune with `% play: no` needs no sound, so it downloads nothing.

## What students see and hear

{{picture:music-notation-2}}
alt: A tune on the class website while it plays, with one note lit, the Stop button and the credit line for the sounds.

- **The notation**, drawn when the website is made. It takes the colour of the page's text, in light and dark.
- **A Play button** under it. Each note lights as it sounds. The button says Stop while the tune plays.
- **A small credit line for the sounds.** Plantoir writes it. Do not add one, and do not take it out.
- **On paper**, the notation prints without the button and the credit line.

The tune plays from the class website's own copy of the sounds. A student's browser asks nothing of any other website.

## In a question students check themselves

A tune works in the question, above the choices, and in the explanation. It is refused inside a choice, where a press on Play would pick that choice. See [Questions students check themselves](page:quizzes).

## If it does not work

Look for a row of the kind {{control:problemsTabKindMusic}} on the section's {{control:problemsTab}} tab, and click it. The explanation below the table names the page, the tune and the line. See [The Problems tab](page:problems).

- **The tune plays on a piano or a wood block, not the sound you named.** The name is misspelt. The explanation gives the closest name, if there is one. A rhythm under a melody is different. It plays on a wood block until you name a sound for its own voice.
- **Part of the tune is missing.** A line in the block has two percent signs together, as tunes copied from other websites often do. The website reads two percent signs as the start or end of a hidden note. Take that line out, and name the sound with `% sound:`.
- **The notes are too small to read.** A long stretch has no bar line, so the website could not break it. Add bar lines, typed as `|`.
- **The page shows the block's lines as you typed them.** The tune could not be drawn.
- **There is no Play button.** The block says `% play: no`, or a voice with no sound named changes to a percussion clef part of the way through the tune. Name its sound, or write that rhythm in a block of its own.
- **The preview stopped and Plantoir says the section was not built.** A table under the message lists each sound and the page that uses it. If the sounds could not be downloaded, connect to the internet and preview again. If they did not arrive as expected, your school's network may have sent its sign-in page in place of the download. Open any website in your browser, sign in if a sign-in page appears, then preview again. If they could not be made ready on this {{machine}}, preview again. If it happens again, choose {{menu:helpReportAProblem}}.
