---
id: circuits
checked: 2.0.0
covers:
- contracts/shared-rules.json
- scripts/circuits.py
- scripts/circuit_engine.py
- support/quartz/cli/plantoirDrawing.mjs
- support/agent_guidance/skills/plantoir-page-authoring/SKILL.md
- mac-app/QuartzTeachers/Models/CircuitDrawing.swift
- mac-app/QuartzTeachers/Models/SectionProblemsWording.swift
keywords:
- circuit
- circuits
- electricity
- electronics
- simulator
- CircuitJS
- falstad
- resistor
- capacitor
- battery
- switch
- current
- electron flow
- conventional current
- draw a circuit
- lock
description: Draw a circuit in Plantoir, name its file in a short block, and students can open it and change it on the class website.
---
A page can hold a working circuit. Students open it on the class website, press its switches, change its parts and watch the current move. You draw the circuit in the same simulator your students get, save it in the course, and name the file on the page.

## Draw the circuit

1. Select the section and preview it. See [Preview a section](page:preview).
2. Choose {{menu:drawACircuit}}. The simulator opens in the {{control:websiteTab}} tab, with nothing drawn yet.
3. Add parts from the simulator's Draw menu, and drag where you want each one.
4. In the simulator's own File menu, choose Save As. Give the file a name that ends in `.txt`, such as `RC charging.txt`, and press OK.
5. Plantoir asks where to save the file, and offers the course's Media folder. Save it there.

{{control:back}} returns to the page you were on. Save the circuit first.

To change a circuit later, open the simulator again and choose Open File in its File menu.

The page you draw on is only in your preview. It is never on the website you deploy.

A circuit saved from falstad.com works too, unless it uses a part that Plantoir's simulator does not have.

## Name it on the page

1. In Obsidian, start a block with three backticks and the word `circuit`.
2. Type a `file:` line with the name of the file, and an `alt:` line that says what the circuit is and what to try.
3. End the block with a line of three backticks.

```text wrap
```circuit
file: RC charging.txt
alt: A capacitor charges through a resistor. Close the switch and watch the current.
```

> [!note]
> The example stops before the block's last line. Remember the three backticks that close the block.

{{picture:circuits-1}}
alt: A circuit block as typed in Obsidian, with its file line and its alt line marked.

| Setting | What it is for |
|---|---|
| `file` | The name of the circuit's file |
| `alt` | A description, which is shown under the circuit, printed, and said by a screen reader |
| `editable` | `false` locks the circuit: its switches and sliders work, and its parts cannot be changed |
| `current` | `electron` shows electron flow. Leave it out for conventional current, from positive to negative |
| `picture` | The name of a picture to show until the circuit is opened, and on paper |

Only `file` is needed. If you rename the file later, correct its name in the block too.

## What students see

{{picture:circuits-2}}
alt: A circuit opened on the class website, with the button that starts it over marked.

- **A button named Open the circuit**, with the size of what it brings. The circuit opens in place on the page when a student presses it, and never before.
- **The circuit, ready to change.** Nothing a student does changes your file, and nothing they do is sent anywhere.
- **A button named Start over**, which puts the circuit back as you made it.
- **A link named Simulator, licence and source**, under every circuit. The simulator is free software, and its licence asks for the link. Plantoir writes it.
- **On paper**, your description and your picture, if you named one. A circuit that is open prints as it stands.

The simulator comes from your class website itself, and a student's browser asks nothing of any other website.

## In a question students check themselves

A circuit works in the question, above the choices, and in the explanation. It is refused inside a choice, where a tap on the circuit would pick that choice. See [Questions students check themselves](page:quizzes).

## If it does not work

- **{{menu:drawACircuit}} is greyed.** The section's preview is not showing. Preview the section, and wait for its website to appear.
- **The page shows the block's lines, and no button.** The circuit cannot be shown. The section's {{control:problemsTab}} tab has a row of the kind {{control:problemsTabKindCircuit}}. Click the row. The explanation below the table names the page and says what is wrong and what to do. Most often the file is not where the page looks for it, or its name is misspelt. See [The Problems tab](page:problems).
- **The circuit shows without its picture.** The picture's file was not found, or it is not a kind a website can show. The {{control:problemsTab}} tab says which.
- **You left the drawing page before saving.** Choose {{menu:drawACircuit}}, then choose Recover Auto-Save in the simulator's File menu. It keeps your last change only.
