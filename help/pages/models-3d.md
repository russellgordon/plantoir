---
id: models-3d
checked: 2.0.0
covers:
- contracts/shared-rules.json
- scripts/models.py
- scripts/pasted_frames.py
- support/agent_guidance/skills/plantoir-page-authoring/SKILL.md
- mac-app/QuartzTeachers/Models/SectionProblemsWording.swift
keywords:
- 3D
- STL
- GLB
- stl
- glb
- 3mf
- obj
- 3D printing
- 3D printer
- printing in 3D
- supports
- slicer
- part
- design
- CAD
- turn
- rotate
- phone-stand
- download a file
windowsNeedsNoRun: The run is one more key, and only a Mac keyboard has it; Shift and Ctrl are in the table for both.
description: Name an STL or GLB file on a page, and students can turn the model on the class website.
---
A page can hold a 3D model that students turn, tilt and look at closely. You put the model's file in the course and name it on the page. The class website shows it.

## Put the file in the course

1. Save the model as an STL or a GLB file from the program you made it in. The website shows no other kind.
2. Copy the file into the course's Media folder. Beside the page works too.

## Name it on the page

In Obsidian, name the file on a line of its own, the way you name a picture:

```text wrap
![[phone-stand.stl]]
```

Words after a vertical bar are a description. A number there is the height of the model on the page:

- `![[phone-stand.stl|A phone stand with a slot for the cable.]]`
- `![[phone-stand.stl|300]]`

To teach supports, use a picture of your slicer, or name two files: the model, and an STL exported with supports (PrusaSlicer can do this). The website shows each file as it is, supports included.

## Say more in a block

A block takes more settings than the short form does.

Obsidian shows the block as text. The model appears on the class website.

1. In Obsidian, start a block with three backticks and `3d`.
2. Type the settings, one to a line, each as a name, a colon and a value. Only `file` is needed.
3. End the block with a line of three backticks.

```text wrap
```3d
file: phone-stand.stl
title: Phone stand
alt: A phone stand with a slot for the cable.
colour: "#d35400"
```

> [!note]
> The example stops before the block's last line. Remember the three backticks that close the block.

{{picture:models-3d-1}}
alt: A 3d block as typed in Obsidian, with its file line and its alt line marked.

| Setting | What it is for |
|---|---|
| `file` | The name of the STL or GLB file |
| `title` | A title above the model |
| `alt` | A description, which is shown under the title, printed, and said by a screen reader |
| `height` | The height of the model on the page, 400 if you leave it out |
| `view` | How the model is seen when it opens: `front`, `back`, `left`, `right`, `top`, `bottom` or `iso` |
| `colour` | A colour for an STL, as a number in quotation marks, such as `"#d35400"` |
| `download` | `true` adds a link that lets students download the file |
| `picture` | The name of a picture to show until the model is opened, and on paper |

`iso` is a view from one corner and a little above. It is the view you get if you leave `view` out. A GLB keeps its own colours.

If you rename the model's file later, correct its name in the block too.

## What students see

{{picture:models-3d-2}}
alt: A 3D model opened on the class website, with the buttons that turn it, tilt it, zoom and reset it marked.

- **A button named Open the model**, with the size of what it brings. The size counts what opens the model as well as the model's file, so even a small model says about 0.5 MB. The model opens in place on the page when a student presses it, and never before.
- **Seven buttons under the model** turn it left and right, tilt it up and down, zoom in and out, and put it back as it opened. They work from the keyboard.
- **A link to download the file**, only if you asked for one with `download: true`.
- **On paper**, the title, your description and your picture, if you named one. A model that is open prints as it stands.

Students can also use a mouse or their fingers on an open model:

| To do this | With a mouse | On a touch screen |
|---|---|---|
| Turn or tilt the model | Drag it | Drag it with one finger |
| Move the model | Drag it with the right button, or hold Shift or Ctrl (Control on a Mac) while dragging | Drag it with two fingers |
| Zoom in or out | Hold Ctrl (Control on a Mac) and turn the wheel | Spread two fingers apart, or pinch them together |

{{mac}}
Holding Command while dragging moves the model too.
{{/mac}}

The wheel on its own scrolls the page. **Reset** puts back a model that was turned, zoomed or moved.

Students cannot change the model. It comes from your class website itself, and a student's browser asks nothing of any other website.

A large file takes longer to open. Cloudflare Pages refuses any single file bigger than 25 MB, models included.

## In a question students check themselves

A model works in the question, above the choices, and in the explanation. It is refused inside a choice. See [Questions students check themselves](page:quizzes).

## Check your work

1. Preview the section and open the page. If a preview is already running, choose {{menu:rebuildPreview}}.
2. Press the button and turn the model, to see that it is the one you meant.

## If it does not work

Look for a row of the kind {{control:problemsTabKind3DModel}} on the section's {{control:problemsTab}} tab, and click it. The explanation below the table names the page, and says what is wrong and what to do. See [The Problems tab](page:problems).

When the model cannot be shown, the page shows the block's lines, and no button. The row says one of these, often with the line after it:

| The row says | What is wrong | What to do |
|---|---|---|
| {{say:shared-rules#modelFences.words.reasons.fileNotFound.name}} | The file is not beside the page, in the course folder or in Media. | {{say:shared-rules#modelFences.words.reasons.fileNotFound.whatToDo}} |
| {{say:shared-rules#modelFences.words.reasons.notAKind.name}} | The file is of a kind the website cannot show. | {{say:shared-rules#modelFences.words.reasons.notAKind.whatToDo}} |
| {{say:shared-rules#modelFences.words.reasons.notAModel.name}} | The file may be damaged, or only part of it was saved. | {{say:shared-rules#modelFences.words.reasons.notAModel.whatToDo}} |
| {{say:shared-rules#modelFences.words.reasons.emptyModel.name}} | The program that made the file saved an empty design. | {{say:shared-rules#modelFences.words.reasons.emptyModel.whatToDo}} |
| {{say:shared-rules#modelFences.words.reasons.pointsOutside.name}} | A GLB that was saved in several pieces, and needs files that are not inside it. | {{say:shared-rules#modelFences.words.reasons.pointsOutside.whatToDo}} |
| {{say:shared-rules#modelFences.words.reasons.packed.name}} | The file is compressed in a way the website cannot open. | {{say:shared-rules#modelFences.words.reasons.packed.whatToDo}} |
| {{say:shared-rules#modelFences.words.reasons.nothingToShow.name}} | The block does not name a model. | {{say:shared-rules#modelFences.words.reasons.nothingToShow.whatToDo}} |
| {{say:shared-rules#modelFences.words.reasons.viewerMissing.name}} | {{say:shared-rules#modelFences.words.reasons.viewerMissing.likelyCause}} | {{say:shared-rules#modelFences.words.reasons.viewerMissing.whatToDo}} |

When the model opens, but not as you asked, one of the settings could not be used. The model opens as if you had left that setting out. The row says one of these, often with the line after it:

| The row says | What is wrong | What to do |
|---|---|---|
| {{say:shared-rules#modelFences.words.reasons.pictureNotFound.name}} | The file named by `picture` is not beside the page, in the course folder or in Media. | {{say:shared-rules#modelFences.words.reasons.pictureNotFound.whatToDo}} |
| {{say:shared-rules#modelFences.words.reasons.pictureNotAPicture.name}} | The file named by `picture` is of a kind the website cannot show. | {{say:shared-rules#modelFences.words.reasons.pictureNotAPicture.whatToDo}} |
| {{say:shared-rules#modelFences.words.reasons.numberExpected.name}} | The value of `height` is not a number. | {{say:shared-rules#modelFences.words.reasons.numberExpected.whatToDo}} |
| {{say:shared-rules#modelFences.words.reasons.trueOrFalseExpected.name}} | The value of `download` is not `true` or `false`. | {{say:shared-rules#modelFences.words.reasons.trueOrFalseExpected.whatToDo}} |
| {{say:shared-rules#modelFences.words.reasons.viewNotKnown.name}} | The value of `view` is not one of the seven views. | {{say:shared-rules#modelFences.words.reasons.viewNotKnown.whatToDo}} |
| {{say:shared-rules#modelFences.words.reasons.colourNotKnown.name}} | The value of `colour` cannot be read as a colour. | {{say:shared-rules#modelFences.words.reasons.colourNotKnown.whatToDo}} |

- **The page shows the file's name inside a table.** A model cannot stand in a table. Move it to a line of its own.
