---
name: plantoir-page-authoring
description: Use FIRST whenever writing, revising or reorganising any Plantoir course page - a lesson, a concept page, a class page, an exercise set, a task, a folder's front page, Key Links. Lists every way content can be written for a class website - page settings, callouts (every kind, foldable), diagrams, tables, maths, checklists students tick, success criteria that roll up to My Progress, links between pages, embedding one page in another, footnotes, tags, pictures and PDFs in the Media folder, YouTube and Vimeo videos (the picture form, the Share button's address), GeoGebra sketches students drag, PhET simulations (a phet block), music notation students play (an abc block), hidden pages and publish, folders and the sidebar, class pages and the dates they give, Key Links - each with the smallest correct Markdown and the mistake that trips people up, and says which of the four feature skills (printable pages, graphs and figures, quizzes, runnable code) to read next.
---

# Writing pages for a Plantoir class website

This working folder holds courses for Plantoir, which turns each course
(`courses/<CODE>/`, an Obsidian vault of Markdown pages) into a class
website - one site for each section of the course. Everything a page can
do is written as plain Markdown in the page itself: there is no separate
editor, no picture of an equation, and nothing to install. Every example
below is copied from a page Plantoir really built.

To change the words on a page, edit the page's file yourself. Do not look
for a plantoir tool that does it. Before your first edit, back up the course
with the plantoir tools.

This file is managed by Plantoir and is replaced when Plantoir updates; do
not edit it.

## 1. Read a feature skill as well, when the page needs one

This skill is the map. Four features have a skill of their own, with
complete patterns to paste and the limits that matter; read the one that
matches before writing that part of the page, rather than guessing from
here:

| The request mentions | Read |
|---|---|
| a worksheet, handout, practice set, answer key, "students will print", or handing out an existing PDF | `plantoir-printing` |
| a graph of a function, a geometry figure, similar triangles, a number line, a probability tree, a circuit, anything "plotted" or "drawn", a statistical plot of data (a histogram, box plot, scatter plot, bar chart), a GeoGebra sketch or a slider | `plantoir-math-graphs` |
| a quiz, a 5-question check, practice questions students check themselves, an exit ticket, multiple choice, fill in the blank | `plantoir-quizzes` |
| "make this example runnable", a Python or Swift program students run in the browser, "try it yourself" | `plantoir-runnable-code` |

Each is at `.claude/skills/<name>/SKILL.md` (and `.agents/skills/<name>/SKILL.md`)
in this working folder. A flowchart or timeline is a diagram (section 6
here), not a maths figure. A handout made as a PDF rather than a page -
usually including a quiz or test for marks - is the
`plantoir-handouts` skill; when a teacher asks for something to print,
offer its house style alongside `plantoir-printing`.

## 2. Where a page goes

```
courses/<CODE>/
  Concepts/            a folder every section shares (one sidebar entry each)
    index.md           the folder's own front page
    Slope.md           a page
  Media/               pictures, PDFs and video files for every page
  section1/
    All Classes/       this section's class pages: "Unit 2, Day 3.md"
    Key Links.md       this section's list of shortcuts
  section2/ ...
```

- **Make a page by making a `.md` file** in the folder it belongs to. The
  file's name is the page's name, and the name other pages link to: keep
  it short and plain (`Slope.md`, `Solving Two-Step Equations.md`). Two
  pages with the same name in different folders make links ambiguous - pick
  a different name.
- **A new folder** beside the others becomes a new entry in the sidebar on
  the next preview. Give it an `index.md` (section 19).
- **Per-section pages** live under `section<N>/` - the class pages and Key
  Links. Everything else is shared by every section; whether each section
  shows it is the page's own setting (section 18).
- Follow the folder's existing pages: open two neighbours and copy their
  settings block and headings, so the new page reads like the rest of the
  course.

## 3. Page settings

The block between two `---` lines at the very top is the page's settings.
It must be the first thing in the file.

```markdown
---
title: Slope as a Rate of Change
tags:
  - concepts
  - unit-2
enableToc: false
---
The **slope** of a line is how much $y$ changes for each step in $x$.
```

- `title:` is what the page is called on the site; without it the file
  name is used.
- `enableToc: false` turns off **Navigate this page**, the list of the
  page's headings shown beside it. Leave it out on a long page: every `##`
  heading is listed there automatically.
- A page with no `publish:` line is on the site. Section 18 says how to
  hold one back.
- Leave `created:` (and any `createdSection1:`, `createdSection2:` ...) as
  the neighbouring pages have it, or leave it out: a page a class page
  links to takes that class's date when the site is built (section 20).

## 4. Text

```markdown
**bold**, *italic*, ~~struck through~~ and ==highlighted== text.

Arrows typed as -> and => become arrows: estimate -> refine -> check.

Press <kbd>Ctrl</kbd> + <kbd>K</kbd> to search the site.
```

`==highlight==` is the one to reach for when a single key term should stand
out in a paragraph. Headings are `##` for a section and `###` under it;
leave `#` alone - the page's title is already its top heading.

## 5. Callouts

A callout is a box that pulls something out of the flow of the page, each
kind with its own colour and icon. **Every line of it starts with `>`**,
the kind goes in square brackets with `!`, the title follows on the same
line, and an empty line comes before and after it.

```markdown
> [!warning] Where people usually go wrong
> Subtracting a negative: $5 - (-3)$ is $5 + 3$, not $5 - 3$.

> [!tip]
> A callout with no title is titled with its kind.
```

The kinds: `note`, `abstract` (also `summary`, `tldr`), `info`, `todo`,
`tip` (also `hint`, `important`), `success` (also `check`, `done`),
`question` (also `help`, `faq`), `warning` (also `caution`, `attention`),
`failure` (also `fail`, `missing`), `danger` (also `error`), `bug`,
`example`, `quote` (also `cite`). A kind not on this list shows as a plain
`note`-coloured box with its own name as the title.

**Foldable**: a `-` after the bracket starts it folded shut, a `+` starts it
open with a fold button. Use folded callouts for worked answers, so
students try before they peek:

```markdown
> [!success]- Worked answer (select to open)
> $$
> \begin{aligned}
> \frac{3}{4} + \frac{5}{6} &= \frac{9}{12} + \frac{10}{12} \\
> &= \frac{19}{12}
> \end{aligned}
> $$

> [!example]+ Example 2, open to start
> $$
> \begin{aligned}
> 2x + 3 &= 11 \\
> 2x &= 8 \\
> x &= 4
> \end{aligned}
> $$
```

**Answers on an exercise page**: the solutions to its questions go in a
folded callout titled Answers, of the kind `answer`:

```markdown
> [!answer]- Answers
>
> **5.** There is no square at index 6, so the program stops.
>
> **6.** The loop runs four times, once for each square.
```

- **Never title the box with only the question numbers**
  (`> [!answer]- 1 and 2`, `> [!answer]- 5`): the title says what is in the
  box.
- **Start each answer with its question number in bold** (`**5.**`), also
  when the box holds one answer, because the title does not give it.
- A folded box that answers no numbered question (what the results area
  should show after a step, say) keeps a title that says what it shows.
- Use `answer` for these, not `solution`. Neither is on the list of kinds
  above, so both show as a `note`-coloured box; `answer` is the kind the
  quiz and printing skills use as well.
- On a page with `printable: true`, write the answers as `plantoir-printing`
  says instead: one box under each question, or under each of its parts,
  with no title, because the answer key names the question itself.

A callout inside a callout adds a `>` per level (`> > [!hint]- Hint`).
Inside a `[!quiz]`, `[!answer]` and `[!explain]` are the quiz skill's, and
an `[!answer]` there is what the website checks a student's answer against:
read `plantoir-quizzes` before writing one.

## 6. Diagrams: flowcharts, timelines, pie charts

A diagram is written, not drawn, in a ` ```mermaid ` fence:

````markdown
```mermaid
graph LR
    A["Read the problem"] --> B["Estimate first"]
    B --> C["Work it"]
    C --> D{"Reasonable?"}
    D -->|yes| E["Communicate it"]
    D -->|no| B
```
````

- **Put every label in double quotes** - `A["Plan (5 min)"]`. Brackets,
  commas, colons and accents in an unquoted label stop the diagram from
  drawing.
- `graph LR` runs left to right, `graph TD` top to bottom. One diagram per
  fence.
- Other kinds use the same fence: `pie title ...` with `"Label" : 40`
  lines, `timeline` with `1557 : Recorde invents the equals sign` lines,
  `sequenceDiagram`, `stateDiagram-v2`.

```mermaid
pie title How a class period is spent
    "Warm-up" : 10
    "New idea" : 25
    "Practice" : 40
    "Check-in" : 5
```

A graph of a function, a statistical plot, a geometry figure, a number line
or a circuit is NOT a Mermaid diagram: read `plantoir-math-graphs`. A
histogram, box plot, scatter plot or bar chart of data is a ` ```plot `
block, section 11 there.

## 7. Tables

```markdown
| Representation | Shows best | Hides |
| --- | --- | --- |
| Table of values | Exact pairs | The overall shape |
| Equation $y = mx + b$ | The rule itself | What it feels like |
```

The row of dashes under the headings is what makes it a table. Maths works
in a cell; a `|` inside a cell must be written `\|`. Keep each row on one
line.

**Numbers in a table** (the same rules as a printed handout,
`plantoir-handouts` section 9):

- The row of dashes sets each column's alignment, and it is decided per
  column, by that column's values. A column holding **any negative value**,
  or **mixing whole numbers and decimals**, is right-aligned, `---:`, so the
  units digits and the decimal points line up - that includes a column of
  zeros and negatives (0, -3, -4), an all-negative one, and one such as
  9.0, 10.5, 12.0. Any other column of numbers - no negative value, and all
  whole numbers or all decimals - is centred, `:---:`; zero is not
  negative. A column of words is left as `---`. The site pads every
  cell, so a right-aligned number does not touch the edge; the heading
  follows its column's alignment.
- Write negative numbers as maths (`$-3$`), so the minus sign is a real
  one.
- In a column that mixes whole numbers and decimals, write every value to
  the same places: 2.0 beside 0.5, 0.0 beside 4.5 - and right-align it,
  `---:`. A column of whole numbers gets no decimals. The padded zeros are
  only for matching the column: **running text never pads** - the
  sentence under a table that reads 0.80 says 0.8 m.
- A printed handout centres such a column's digits in a box as wide as its
  widest value (`plantoir-handouts` section 9). A page cannot: Markdown
  tables have no box, so on a page the rule stays `---:` for a column with
  a negative value or with whole numbers beside decimals, and nothing else
  is needed.

Here $x$ holds negatives and $y$ mixes whole numbers and decimals, so both
are `---:`:

```markdown
| $x$ | $y = 0.5x^2$ |
| ---: | ---: |
| $-2$ | $2.0$ |
| $-1$ | $0.5$ |
| $0$ | $0.0$ |
| $1$ | $0.5$ |
| $2$ | $2.0$ |
```

**First and second differences.** The first table of a day that meets
first or second differences carries the finite-difference scaffold: a
` ```tikz ` fence with arrows from each value up to the one above it,
labelled with the subtraction. Copy it from `plantoir-math-graphs` section
4E rather than drawing it as a Markdown table.

## 8. Mathematics

Single dollar signs keep maths in the sentence; double dollar signs, **each
on a line of its own**, give it a centred line:

```markdown
The slope is $m = \frac{\Delta y}{\Delta x}$, so each step across climbs $m$.

$$
\begin{aligned}
\text{slope} &= \frac{17 - 5}{6 - 2} \\
&= 3
\end{aligned}
$$

Chemistry works too: $\ce{2H2 + O2 -> 2H2O}$.
```

- It is LaTeX-style: `\frac`, `\sqrt`, `^`, `_`, `\times`, `\le`,
  `\begin{aligned} ... \end{aligned}` inside `$$`, `\text{...}` for words.
- **Money**: two dollar amounts in one paragraph are read as maths between
  them. Write `\$5` for a price.
- No space just inside a single dollar sign: `$x + 1$`, not `$ x + 1 $`,
  which the site typesets but Obsidian shows as plain text.
- Never write `%%` anywhere on a page, maths included (section 17). Use one
  `%` only inside maths where LaTeX needs it, written `\%`.

## 9. Code

A fenced block with the language named after the three backticks is shown
exactly as written, coloured, with line numbers down the left:

````markdown
```python
def slope(x1, y1, x2, y2):
    return (y2 - y1) / (x2 - x1)

print(slope(2, 5, 6, 17))   # 3.0
```

In a sentence, `print()` in single backticks is code too.
````

- Name the language (`python`, `java`, `javascript`, `html`, `css`, `swift`,
  `cpp`, `sql`, `bash` ...) so it is coloured; a block with no language is
  plain.
- The site never joins characters into one symbol, so `!=`, `->` and `<=`
  show as typed, in blocks and in sentences alike.
- A line of code fits about 85 characters before the block scrolls
  sideways. Break longer lines when you write the code, before any
  screenshot or sentence gives a line number that depends on it.
- Never write `%%` in code (section 17): it is taken off the page.
- Code that students RUN in the browser - "make this runnable", "try it
  yourself" - is the `plantoir-runnable-code` skill's ` ```python run `
  block, not this one.

**Every text block on a page wraps, unless its meaning depends on
characters lining up.** Whenever you put plain text in a fenced block on a
page, inside a callout or a list item too, ask one question: does its
meaning depend on characters lining up?

- **No** (an error message, sample output, a terminal session, a paragraph
  to copy): write `text wrap` after the backticks, so a long line wraps
  instead of scrolling sideways.
- **Yes** (a drawing made of characters, a table or columns lined up with
  spaces, a traceback whose `^^^` or `~~~` markers sit under the code they
  point at): write `text nowrap`. The block scrolls sideways and keeps its
  shape, exactly as a bare `text` block does.

Never a bare `text`: an unwrapped block is always deliberate. `nowrap` is
one word; `no wrap` is read as `wrap`. This is for text blocks only: a code
block (` ```swift `, ` ```python ` ...) never wraps, because code is read
by column.

**Anything students copy goes in a text block.** A prompt for an AI
assistant and a commit message are always given in a `text wrap` block,
even when a screenshot on the page shows the same words (section 16 says how
to take one). Students who can
only see the words in a picture copy them from the picture, and the text
comes out mangled.

````markdown
```text wrap
FileNotFoundError: [Errno 2] No such file or directory: 'scores.csv' - the program looked in the folder it was started from, not the folder the file was saved in.
```

Commit this change with the message:

```text wrap
Stop the score going below zero when a player loses a round
```

The queue after three numbers arrive, drawn so its boxes line up:

```text nowrap
 front             back
+-------+-------+-------+
|   4   |   9   |   2   |
+-------+-------+-------+
```
````

- Each line keeps its number; a line that wraps shows … beside its later
  rows. Copying the block copies the lines as written.
- Only `text` wraps. Code never does, because code is read by column, and
  `wrap` after any other language (` ```python wrap `) is ignored.

## 10. Checklists students tick

```markdown
- [ ] Estimate before calculating
- [x] Units carried through the whole solution
- [ ] Answer sentence written
```

On the site each student can tick the boxes; the ticks stay in that
student's own browser, nobody else sees them, and they are still there
when the student comes back. A box written `[x]` starts ticked. **Changing
a line's words clears that line's tick** for every student, so fix typos
before students start. Boxes inside a `[!quiz]` callout are quiz choices,
not a checklist.

## 11. My Progress: success criteria students tick

From Plantoir 1.8.2, each section's site can have a page called **My
Progress**, where a student sees how many of the success criteria they have
ticked on each page of the course - for their eyes only.

**What the student sees.** One My Progress page per section, listed in the
sidebar directly after the class folder (All Classes in a course), so second
on most sites, and as the first bullet of Key Links. The page itself shows
no date beside a page or a class. It lists every page that has success criteria, each row reading
done / total ("2 / 5") with a link back to the page, so a student ticks
boxes only on the page itself, with the lesson in view - My Progress has no
boxes of its own. Rows are grouped by the class page that first linked
each page (the earliest class that links it directly), one table per
unit with totals at the top; pages no class links directly (or only a
hidden or undated class does) come last, under **Other pages**. The ticks live in the student's own browser - nothing is
sent anywhere, and a different browser or device starts again. Until a
student ticks something, each row counts only the items the teacher wrote
already ticked (`[x]`): a page with none reads "0 / n".

**Opening and closing.** On a first visit everything starts closed. A unit
opens to its classes, a class to its pages, and a page to its items: each
item's words with a mark that shows whether it is ticked, linked to its
heading on the page. A sub-heading under the success-criteria heading is
shown above its items. The browser remembers what the student left open.

**Two menus** at the top show less of the page. The first is named with the
course's own word for a unit ("Unit:") and opens on **All Units**; the
second, "Dates:", opens on **All Dates** and offers **Last 7 Days**, **Last
30 Days** and **Custom Dates**, which adds a From and a To box. The tables and
every count follow the choice. A page goes by the date of the class it is
listed under, so pages under Other pages show only with both menus on All.
The choice is not remembered. A club has the dates menu alone, and a page
with nothing but Other pages has neither.

**On paper** the page prints as it stands on the screen, with the student's
own ticks, in the light and the dark look alike. What is open prints open
and a closed table prints closed, so a student who wants the items on paper
opens them first. There is no Print button, and it needs no `printable:
true`: the browser's own Print command does it.

**My Progress appears only when there is something to show**: Plantoir adds
the page, its sidebar entry and its Key Links bullet only once at least one
page students can see has a checklist under a success-criteria heading. Do
not write a My Progress page or link yourself - Plantoir does both, and a
page of the course's own called My Progress stops Plantoir writing its own.

**How to write a page so its items count** - a complete page:

```markdown
---
title: Finding Slope
tags:
  - concepts
---
The slope of a line is $m = \frac{\Delta y}{\Delta x}$.

## Success criteria

- [ ] I can find the slope from two points
- [ ] I can say what the slope means in the situation
- [x] I can tell a positive slope from a negative one on a graph

## Practice

- [ ] Questions 1 to 5 (a checklist, but not a success criterion)
```

- **The heading** is one of `Success criteria`, `Test of success` or `Tests
  of success`, at any level (`##`, `###`, ...). Capitals and a trailing
  colon or full stop do not matter (`### Tests of success:` counts). A
  course can use its own list of headings instead, which REPLACES the
  three: **Success criteria headings** in Plantoir's Course Settings, under
  **My progress** (`success_criteria_headings` in
  `courses/<CODE>/course_config.json`). If that list has any, use one of
  them.
- **The items** are task lines, `- [ ] I can ...`, each with words after
  the box, from that heading down to the next heading of the same or a
  higher level; a deeper heading stays inside it. The same words twice on
  one page count once. A checklist under any other heading (the Practice
  list above) does not count.
- **The heading must be on the page itself, at the left edge** - not
  inside a callout, a quote or a list. Items inside a callout under the
  heading do count; boxes inside a `[!quiz]` never do.
- **Items are counted on the page they are written on.** A checklist shown
  on another page with `![[Page#Success criteria]]` is still the first
  page's: it is counted once, under that page.
- **A teacher's `[x]` counts as done** from the start, until the student
  unticks it. So the example page above reads **1 / 3** before a student
  ticks anything; write `[ ]` for every item unless one really is done.
- **Changing an item's words** clears every student's tick on that item
  (section 10) and the old tick is no longer counted.
- **Does not count:** a table under the heading (only checklist boxes are
  counted), items under another heading, a page held back with
  `publish: false`, and every page of a section where My Progress is
  switched off (the page is then not built at all). That switch is
  **Include the My progress page** in Course Settings, which turns it on or
  off for the whole course (`include_my_progress` in
  `courses/<CODE>/course_config.json`), read the same way as `include_curriculum_coverage`: `false` turns it off for every
  section, or a map turns it off for one section - `{"sections": {"section2":
  false}}` (or `{"section2": false}`, or `{"default": false}` for every
  section the map does not name). No key, or a map that does not name the
  section, means on. Change it only if the teacher asks.
- Write each item as something a student can honestly tick: "I can ...".

## 12. Links between pages

Link to another page of the course with double square brackets around its
name - not its folder, and without `.md`:

```markdown
See [[Slope]] before class.
Read [[Slope|what slope means]] first.
The method is in [[Slope#Finding the slope from two points]].
A website: [the Desmos calculator](https://www.desmos.com/calculator).
```

- `[[Page|words]]` shows other words; `[[Page#Heading]]` jumps to a
  heading (copy the heading's words exactly).
- Use `[[...]]` for the course's own pages and `[words](https://...)` for
  other websites. A `[words](Other Page.md)` link to a page breaks on a name
  with a space: use `[[...]]`.
- **Hover previews**: on the site, resting the pointer on a link to a page
  shows that page in a small window, so a student can check a definition
  without losing their place. Nothing to write - every `[[...]]` does it.
- **Backlinks**: at the bottom of every page the site lists every page that
  links to it, by itself. Nothing to write.
- A link to a page held back from students (section 18) leads nowhere on
  the site; Plantoir lists such links in its check of the site after a
  preview.

## 13. Showing one page inside another

An exclamation mark in front of a link shows that page (or one heading of
it) in place, kept up to date - change the source and every page showing it
changes:

```markdown
![[Slope]]

![[Slope#Finding the slope from two points]]
```

Use it for something many pages need - a curriculum expectation, a
shared set of instructions, a checklist - instead of copying it. A page
shown this way is a quoted block with a link back to its own page.

## 14. Footnotes

```markdown
The word "algebra" comes from Arabic.[^1]

[^1]: From *al-jabr*, "the reunion of broken parts".
```

The `[^1]:` line can go anywhere on the page; the footnote is listed at the
bottom. Each footnote needs its own label (`[^1]`, `[^2]`, `[^source]`).

## 15. Tags

Tags go in the page's settings, one per line, with no `#` and no spaces
(use hyphens):

```markdown
---
title: Practice - Two-Step Equations
tags:
  - exercises
  - unit-2
---
Practise solving two-step equations.
```

Every tag becomes a page on the site listing everything carrying it, and
the tags show at the top of the page. Follow the tags the course's other
pages already use.

## 16. Pictures, PDFs, videos and applets

**Pictures and files go in the course's `Media` folder** (`courses/<CODE>/Media/`,
beside the course's other folders, made if it is not there). The site
gets every file in it; the sidebar never lists it. Then:

```markdown
![[cell-diagram.png]]

![[cell-diagram.png|300]]

![A plant cell with the nucleus labelled](Media/cell-diagram.png)

![[Unit 2 Review.pdf]]

[[Unit 2 Review.pdf|Download the review sheet]]
```

- `![[name.png]]` shows the picture; `|300` sets its width in pixels.
- **Describe what a picture shows** for students who cannot see it: the
  `![description](Media/name.png)` form carries a description, and
  `![description|300](Media/name.png)` a description and a width.
- `![[name.pdf]]` shows the PDF in a frame on the page; `[[name.pdf|words]]`
  is a link to it. A worksheet to print is the printing skill's.
- File names: letters, digits, spaces and hyphens. Never point at a picture
  on another website or on the teacher's own computer
  (`/Users/...`, `C:\...`) - copy it into `Media`. (A YouTube or Vimeo
  address in the picture form is a video, below, not a picture.)

**Screenshots of software.** A page draws a picture about 720 pixels wide,
so text captured from a wide or full-screen window is too small to read on
the site, and on paper. Take them this way, or ask the teacher to when you
cannot:

- **Capture an editor or app window at about 1150 points wide** (2300 pixels
  on a display at 2x, such as a Mac's Retina display), and only as tall as
  the step needs. At 1400 points the code is drawn about 18% smaller; at
  1880 it cannot be read.
- **Hide every pane the step does not use** (side lists, inspectors,
  preview and debug areas), so the part that matters gets the width.
- **No line of code wraps in a screenshot.** Widen the window only as far as
  a line needs so that it is not wrapped or cut off.
- **Labels and boxes drawn on the picture** shrink with it: on a 2300-pixel
  capture, make label text about 34 pixels high and box lines about 5
  pixels thick.
- **A small app window of fixed size** (about 500 points wide) is captured
  as it is. Embed it at `|400` when students must read text in it, or
  `|300` when only marks and labels matter.
- **Check before use**: shrink a copy of each picture to 720 pixels wide
  and look at it. What the step asks students to read must be comfortable
  to read in that copy; if it is not, take the picture again.
- **A picture or a short video of an app running** (what the finished game
  looks like, what a button does): the `plantoir-app-recordings` skill
  (`.claude/skills/plantoir-app-recordings/SKILL.md`, the same file is at
  `.agents/skills/plantoir-app-recordings/SKILL.md`). It works on a Mac
  only.

**Videos and applets** need the internet when a student opens the page,
and do not print:

```markdown
![Slope in two minutes](https://www.youtube.com/watch?v=WUvTyaaNkzM&t=30)

![Mitosis in three minutes](https://vimeo.com/76979871)

![](https://vimeo.com/123456789/abcdef1234)

<iframe src="https://player.vimeo.com/video/22439234" width="640" height="360" allow="fullscreen; picture-in-picture" allowfullscreen></iframe>
```

- **YouTube and Vimeo**: the picture form `![words](address)`, **on its
  own line**, with the address the video site's **Share** button gives,
  becomes the player. The words in the brackets become the player's title,
  which a screen reader announces; say what the video is. YouTube's
  `youtube.com/watch?v=...`, `youtu.be/...` and `youtube.com/shorts/...`
  all work, and `t=` sets where it starts. For Vimeo, `vimeo.com/<number>`.
- **An unlisted Vimeo video** has a second part after its number
  (`vimeo.com/123456789/abcdef1234`). Keep it: without it the video does
  not play.
- Every player is 600 px wide at most (narrower on a phone), 16:9. There
  is no per-video size.
- The site asks the video site not to track students: YouTube's player is
  its privacy-enhanced one (`youtube-nocookie.com`), and Vimeo's is told
  not to track. So a school network has to allow youtube-nocookie.com as
  well as youtube.com; if a YouTube video plays at home and not at school,
  that is the likely reason, and the school's network team can allow it.
- **The mistakes**: `[words](address)` without the `!` is only a link; a
  showcase's own page (`vimeo.com/showcase/<number>`) or a channel's is not
  one video and stays a broken picture (the build prints a note naming the line); pasting
  `player.vimeo.com` code by habit still works, but that player gets
  none of the size, the title or the do-not-track setting.
- Obsidian shows the Vimeo line as a player only with the community add-on
  Simple Vimeo; without it the line looks like a picture that does not
  load there, and the class site still shows the player.
- **A site with no short form**: paste the `<iframe ...></iframe>` the
  site's own Share or Embed button gives, **on one line, with an empty line
  before and after**.
- **GeoGebra, PhET and circuits are never an `<iframe>`**: write a
  ` ```geogebra `, a ` ```phet ` or a ` ```circuit ` block (below).
- A video file of the teacher's own goes in `Media` and is shown with
  `![[clip.mp4]]`. `![[clip.mp4|400]]` sets its width in pixels, as for a
  picture, and the height follows; without a number it fills the page's
  width. Say what the video is, as in `![[clip.mp4|The finished game|400]]`: a
  screen reader hears those words, or the file's name when there are none.
- For a graph students read rather than an applet they play with, prefer
  the figures in `plantoir-math-graphs`: they work offline and print.
- A page that also has runnable code that reads input: read
  `plantoir-runnable-code` - a video, PDF frame or applet on the page
  changes how students type their input.

**GeoGebra sketches** students drag and change are a ` ```geogebra `
block. The class website serves GeoGebra itself: the sketch opens when a
student taps it, needs nothing from geogebra.org, and prints as a picture
of the sketch. Say which sketch in one of three ways - a file, GeoGebra
commands, or a sketch on geogebra.org:

````markdown
```geogebra
file: Slope Angle Conjecture.ggb
alt: Three right triangles that share one marked angle, set by a slider.
```

```geogebra
alt: The line y = 2x + 1 with a point A on it that students can drag.
f(x) = 2x + 1
A = Point(f)
```
````

- `file:` names a `.ggb` file saved from GeoGebra, put beside the page
  or in `Media`. It is plain text, not a link: renaming the file, or
  copying the page with Copy a Page, does not follow it - keep the name
  in step, or put the file in `Media`.
- Commands, one per line, exactly as typed in GeoGebra's Input Bar, make
  a sketch on their own - or change one a `file:` line opened.
- `material_id:` with a geogebra.org address
  (`material_id: https://www.geogebra.org/m/ju3f2kbg`) uses a sketch from
  geogebra.org; Plantoir keeps a copy the first time the site is built.
  A page that still has a geogebra.org `<iframe>` shows the class
  website's own copy of that sketch in its place. When you edit such a
  page, write the block: its `material_id:` is the iframe's id.
- **`alt:` always** - what a screen reader says instead of the sketch.
- Every setting, fetching a changed geogebra.org sketch again, seeing a
  `.ggb` in Obsidian, and what a problem looks like: the GeoGebra section
  of `plantoir-math-graphs`. A sketch inside a self-check question:
  `plantoir-quizzes`.

**PhET simulations** are a ` ```phet ` block. The class website carries
its own copy of the simulation: it opens when a student taps it, in the
course's language, and a student's browser asks PhET nothing.

````markdown
```phet
sim: gas-properties
alt: Pump gas into a box and watch the pressure, temperature and volume change.
```
````

- `sim:` is the simulation's name, the last part of its address on
  phet.colorado.edu (`phet.colorado.edu/en/simulations/gas-properties` is
  `gas-properties`), or that address pasted whole. Never the title shown
  on the page ("Gas Properties").
- **`alt:` always** - what the simulation lets a student do. It is the
  card's description and what a screen reader says.
- `locale: fr` (or `fr-CA`) only when the page's language is not the
  course's: the course's language is used otherwise, and English when the
  simulation has no version in that language.
- `screens: 1, 2` shows only those screens, numbered as PhET numbers them.
  Nothing else can be set: no height, and none of PhET's other settings.
- **The first build that meets a simulation needs the internet**: it
  downloads the simulation once onto the teacher's computer, and every
  later build uses that copy. A build with no internet and a simulation
  not downloaded yet stops and says which page and which simulation, so
  preview once after adding one, before a deploy set for later.
- Every card carries PhET's credit line; never write or remove one.
- A page with PhET's own `<iframe>` (from phet.colorado.edu) shows the
  class website's own copy in its place. When you edit such a page, write
  the ` ```phet ` block, named by the simulation in the iframe's address.
- A simulation prints as its picture.
- In a self-check question, put a simulation in the question or the
  explanation, never inside a choice (the `plantoir-quizzes` skill).
- The downloaded copies stay with the working folder on this computer: after
  moving or renaming the working folder, or on a new computer, the next
  build needs the internet again.

A simulation that cannot be shown stays a block of text on the page. The
next Preview names it on the section's Problems tab in Plantoir, as a
Science simulation row, and the build's output says which page, which
block and which line:

```
plantoir: error: Unit 3/Gases.md: phet block 1, line 12: PhET has no simulation called gas-propertys (the closest it has: gas-properties, gases-intro)
plantoir: error: Unit 3/Gases.md: phet block 1, line 14: screens: needs the screens' numbers, such as 1, 2, not “first”
plantoir: note: Unit 3/Gases.md: phet block 2: it has no alt: line, so the card describes it only by its title
```

`phet block 1` is the first phet block on that page, and the line is in
the teacher's file. An `error:` line is a simulation students cannot open
until the block is fixed: a missing or misspelled `sim:` name, or a
`screens:` or `locale:` value that is not understood. Take the name from
the simulation's address on phet.colorado.edu, never from its title. A
`note:` line (no `alt:`, a setting a phet block does not have, a language
the simulation has no version in) is shown on
the site anyway and is not on the Problems tab. Fix the block and preview
again.

**A 3D model** students turn is a ` ```3d ` block, or the model's file
named as a picture is. The class website serves the model and what opens it
itself. A student presses a button that says the size, then drags the model
or uses the buttons under it; nothing can be changed or saved.

````markdown
```3d
file: phone-stand.stl
title: Phone stand
alt: A phone stand with a slot for the cable.
colour: "#d35400"
download: true
```

![[robot.glb|A robot with two arms.]]
````

- **STL and GLB only.** Any other kind (3MF, OBJ, glTF in several files) is
  a problem: save it again as STL or GLB. Put the file in `Media`.
- **`alt:` always**: what is under the title on the page and on paper, and
  what a screen reader says. With no `title:` either, the file's name stands
  there without its ending.
- `colour:` is for an STL, which has none of its own, in quotes. `view:` is
  how it opens: front, back, left, right, top, bottom, or iso. `height:` is
  a number, 400 when left out. `download: true` adds a link to the file.
  `picture:` names a picture shown until the model is opened, and on paper.
- After a file's name in `![[...]]`, a number is the height and words are
  the description. A model named that way cannot stand in a table.
- **Supports for 3D printing.** One file is one model: a separate file of
  only the supports is not needed, and Plantoir does not look for one. It
  neither makes supports nor finds them; that is the slicer's job. A file
  saved with supports in it is shown as it is, supports and all. To teach
  supports, use a picture of the slicer, or two ordinary models, the clean
  one and one exported with its supports (PrusaSlicer can export that as
  STL): `![[bracket.stl|The bracket.]]`, then
  `![[bracket-with-supports.stl|The bracket with its supports.]]`.
- In a self-check question, put a model in the question or in the
  explanation, never inside a choice.
- What cannot be shown stays a block of text, and is on the section's
  Problems tab in Plantoir, as a 3D model row, with its page and line.

**Music notation** is a ` ```abc ` block: a tune in ABC notation, the
plain-text notation the Obsidian plugin "ABC Music Notation" draws. The
class website draws it when it is built (it prints), and puts a Play
button under it that plays the tune from the site's own copy, each note
lit as it sounds.

````markdown
```abc
% alt: The G major scale, one octave up, with sol-fa names under the notes.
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
````

- The settings are `%` lines (ONE `%`) at the very top, before `X:`:
  `% alt:` (what a screen reader says in place of the drawing; always
  write one), `% sound:` (a General MIDI sound in plain words - `flute`,
  `violin`, `acoustic grand piano`, `nylon guitar` - or its number, 1 to
  128; piano when there is none), `% sound V:2: cello` (one voice's sound,
  for a tune with `V:` lines), `% chords: piano` (the sound its chord
  symbols play in; the tune's sound otherwise), and `% play: no` (no Play
  button, for a theory example).
- **Never a `%%` line** (`%%MIDI program 73`, as tunes copied from the web
  often have): the website reads `%%` as the start or end of a hidden note
  (section 17), so it would lose part of the tune. Name the sound with
  `% sound:` instead.
- **A rhythm with no melody** goes on a percussion clef: `clef=perc` at the
  end of the `K:` line (`K:C clef=perc`), or on a voice's `V:` line. It plays
  on a wood block, every line of the staff alike, unless the tune or the
  voice names another sound (`% sound: taiko drum`). In a tune with a melody
  too, `% sound:` is the melody's sound and the rhythm keeps its wood block;
  name the rhythm's own voice to change it (`% sound V:2: taiko drum`).
- One tune a block: a second `X:` tune in the same block is not drawn.
- **The first build that plays a sound needs the internet**: it downloads
  that sound (0.6 to 2.3 MB) once onto the teacher's computer, and every
  later build uses that copy. A build with no internet and a sound not
  downloaded yet stops and says which sound and which page, so preview
  once after adding a new sound, before a deploy set for later. After
  moving the working folder or on a new computer, the next build needs
  the internet again.
- Under every tune with Play is a small credit line for the sounds; never
  write or remove one.
- In a self-check question, a tune works in the question and the
  explanation, never inside a choice: a press on Play would pick the
  choice, so the website refuses that question (the `plantoir-quizzes`
  skill).
- Write a tune a few bars to a line, as it is printed. A long line is
  broken into lines by the website, but a long stretch with NO bar line
  cannot be broken and is drawn too small to read, which the Problems tab
  names: put bar lines (`|`) in it.
- Use music in the public domain or the teacher's own arrangements.

A tune that has a problem is still drawn where the notation can be read,
and one that cannot be drawn at all stays a block of text. The next Preview
names it on the section's Problems tab in Plantoir, as a Music row, and the
build's output says which page, which block and which line:

```
plantoir: error: Unit 1/Scales.md: abc block 1, line 4: there is no sound called “flut” (the closest: flute, pan flute)
plantoir: error: Unit 1/Scales.md: abc block 2, line 15: the notation has a problem: Expected ']' to end the chords
plantoir: error: Unit 1/Scales.md: abc block 3, line 22: a line with %% is read by the site as the start or end of a hidden note, so the site leaves out what lies between two of them; name a sound with % sound: flute (one %) at the top of the tune instead of %%MIDI program
```

`abc block 1` is the first music block on that page, and the line is in
the teacher's file. Fix the block and preview again.

**Circuits** students can try are a ` ```circuit ` block naming a circuit
file the teacher saved. The class website carries its own copy of the
simulator, so a student needs nothing from any other website. A student taps
a button to open the circuit, changes it, and can start over.

````markdown
```circuit
file: RC charging.txt
alt: A battery charges a capacitor through a resistor. Close the switch to begin.
```
````

- The file goes beside the page or in `Media`. A teacher makes one with
  Section > Draw a Circuit, then File > Save As… in the simulator. Circuits
  saved from CircuitJS (falstad.com/circuit) work too. Never write or edit
  the file by hand, and never name one that isn't in the folder: ask the
  teacher for it.
- `alt:` says what the circuit is and what to try. Students see it under the
  circuit, and it is what prints; always write one.
- Students can change the circuit. `editable: false` locks it: they can still
  press its switches and move its sliders.
- Current is shown as conventional current. `current: electron` shows
  electron flow; use the one the course teaches.
- `picture: RC charging.png` shows a picture of the teacher's own until the
  circuit is opened, and on paper.
- In a self-check question, a circuit works in the question and the
  explanation, never inside a choice.

A block that can't be shown stays a block of text, and the next Preview names
it on the section's Problems tab, as a Circuit row.

## 17. Notes only the teacher sees

Text between `%%` marks is kept in Obsidian and never reaches the site:

```markdown
%% Tomorrow: swap the second example for one with a negative slope. %%
Students see only this sentence.
```

Because of this, never write `%%` for any other reason on a page - not in
maths, code or a percentage.

## 18. Hidden pages and `publish:`

```markdown
---
title: Unit 3 Test Review
publish: false
---
Not on the site until `publish: false` is removed or set to `true`.
```

- `publish: false` keeps a page off every section's site: write next week's
  lesson today and publish it when ready. **No `publish:` line means the
  page is on the site**, so forgetting it never makes work vanish.
- `publishForSection2: false` holds a shared page back from section 2 only,
  and wins over `publish:` for that section.
- An old page may say `draft: true`. That is the OLD spelling and means the
  opposite - hidden. Do not add `draft:` to a page; use `publish:`.
- Hidden from students is not the same as hidden from the sidebar: a
  folder or page can be left out of the sidebar in Plantoir's Course
  Settings and still be on the site, reached by links and search.

## 19. Folders, the sidebar and a folder's front page

Each folder of the course is an entry in the site's sidebar, and its
`index.md` is the page that opens when a student chooses it:

```markdown
---
title: Concepts
---
The clean statement of each idea, in the order the course needs them.

- [[Slope]]
- [[Rate of Change]]
```

- Below the front page's own words the site lists every page in the folder.
  `renderFolderPages: false` in its settings turns that list off, for a
  front page that lists its pages itself.
- Whether a folder opens out in the sidebar, or is hidden from it, is set in
  Plantoir's Course Settings, not in a page.
- A page with no folder (straight in `courses/<CODE>/`) is listed at the
  bottom of the sidebar.

## 20. Class pages, and the dates they give

Each section's class pages are in its class folder (usually
`section<N>/All Classes/`), named in the course's own words: `Unit 2, Day 3`
(a course may say Thread, Module or Meeting instead of Unit - follow the
existing names exactly, as Plantoir numbers them). A class page is an agenda
that links to the day's pages:

```markdown
---
title: Unit 2, Day 3
enableToc: false
---
## Agenda

1. Warm-up: [[Slope Warm-Up]]
2. New idea: [[Slope]]
3. Practise: [[Slope Practice]]

## Before next class

- [ ] Finish questions 1 to 5 of [[Slope Practice]]
```

- **A page a class page links to directly takes that class's date** when
  the site is built (the earliest class, if several link it), and the date
  is written into the page's own settings: on a page every section shares
  (anything outside `section<N>/`) as `createdSection<N>:` for that section
  only - which the site reads instead of `created:` - and on a section's
  own page as `created:` (or its `createdSection<N>:`, if it has one). That
  date orders the page in its folder. A date typed by hand on such a page is
  replaced; another section's date is never touched.
- Add new class pages with Plantoir (or the assistant in it), which numbers
  them and moves later ones along; do not renumber class pages by hand.
- A unit planned with the `plantoir-unit-planning` skill becomes class
  pages one day at a time, when the teacher asks for that day: add the
  class with the plan tools, then write its pages here.

## 21. Key Links

Each section's `section<N>/Key Links.md` is the short list of pages
students need all year - how the class works, how marks work, getting
help. It is a plain list of links:

```markdown
---
title: Key Links
---
- [[How This Class Works]]
- [[How Marks Work]]
- [[Getting Help]]
```

Add a bullet for a page that belongs there; leave the others alone.
Plantoir adds its own entries when it builds the site (the curriculum
coverage map, and My Progress from 1.8.2) - do not add those by hand.

## 22. Lesson pages: warmups, discussions, summaries, exercises

A teacher may ask for a Warmup, a Discussion of task cards, a Summary or an
Exercise page, or any mix of them. The rules for what each holds are written
once, in the `plantoir-handouts` skill, sections 13 and 14
(`.claude/skills/plantoir-handouts/SKILL.md`, the same file is at
`.agents/skills/plantoir-handouts/SKILL.md`); read them before writing any
of these pages, whether or not anything is printed.

- **The course's How I Teach page comes first.** If
  `courses/<CODE>/How I Teach.md` exists, read it (with Plantoir's tools
  connected, `read_how_i_teach` reads it) and run the lesson its way.
  Otherwise do what the teacher asks. The handouts skill's section 13 ends
  with one teacher's template, called "Lessons students can catch up on". It is offered only to a
  teacher who has shown an interest in both halves of what it is for, as
  that section says, and never applied unasked.
- **A Discussion page**, when the lesson has task cards, repeats each
  card's wording word for word, in the cards' order.
- **A Summary page** states what the lesson built, accurately and
  completely, and nothing it did not reach. It is short: each idea once, with
  one worked example, and a graph beside its table of values (the handouts
  skill's section 13). It says the same thing in the same words as the
  summary students get on paper.
- **Never link to, show or print a quiz's or test's solutions on a page**,
  even after every student has written it (the handouts skill's section 2).
  A practice test's full solutions may go on one.
- **An Exercise page** stays on its lesson's topic unless the teacher asks
  for something else. Whether it has hints is the teacher's choice; when it
  has them, each is a folded hint callout under its question
  (` > [!hint]- Hint `, section 5). A hint never gives the answer; how much
  more it gives is the teacher's (the handouts skill's section 13). On a page that prints, a
  folded hint prints opened where it is (`plantoir-printing`); if students
  should get the hints separately on paper, make the exercise as a PDF
  handout with its hints sheet. When the page gives the answers, they go in
  a folded callout titled Answers (section 5) or, on a page that prints, as
  `plantoir-printing` says. An exercise is sized by the amount and
  difficulty of its work, never by its length: routine practice of the
  day's idea, then questions that climb to demanding ones (the handouts
  skill's section 13).
- **Working shown on a page** (a worked example, an answer) is set out as
  the handouts skill's section 15 says: vertical, one step per line, an
  equals sign starting the first line.
- **Colours that mean something** are the handouts skill's section 16, the
  same on the page as on paper. A class page uses the sheets' blue, in an
  answer box and in dark appearance too, never a lighter one of its own. A
  tinted term in maths, its minus sign inside the tint and its letters black
  so they read in dark appearance:
  `\: \colorbox{#FFDDB2}{\(\color{black}-\:11x\)}`. A Markdown table cannot
  tint a cell, so a table with tinted cells, and a cross-method layout, are
  drawn as a diagram (`plantoir-math-graphs`). A tint must still show inside
  an answer box: before you settle any other tint, check it on the plain page
  and inside each callout the page uses, in the light theme and the dark
  theme, then look at the built page with its folded callouts open.
- **Notes on the divisions in a factoring answer** come after the answer: a
  line reading *Divisions:* in italics, then one division per line with no
  gaps between them.
- **Wording** is plain English (the handouts skill's section 14): short
  sentences, the thing named, no idioms, and say what the student sees,
  then what to do.

## 23. Do not

- Do not write raw HTML for something Markdown already does (headings,
  lists, bold, tables, pictures): the site's styles and printing rely on
  the Markdown.
- Do not add a `<script>`, a `<style>` or an embed from a quiz, form or
  survey service; use the feature skills.
- Do not link to a page by its folder path (`[[Concepts/Slope]]`) unless two
  pages share the name.
- Do not write a bare ` ```text ` fence: every text block says `wrap`, or
  `nowrap` when its meaning depends on characters lining up. Do not give a
  prompt or a commit message students should copy only in a screenshot:
  put the words in a ` ```text wrap ` block (section 9).
- Do not edit `course_config.json` unless the teacher asks you to (Plantoir's
  Course Settings write it), or anything in a folder whose name starts with
  a dot. (The two exceptions are `plantoir-handouts`' own
  `.internal/handouts/handouts.json`, the folder where a course's handouts
  are kept, and `plantoir-unit-planning`'s `.internal/planning/`, where a
  course's unit plans are kept.)

## 24. Check it

Preview the section in Plantoir and open the page: every callout should be
a coloured box, every diagram drawn, every formula typeset, and every link
should go to a page. If something shows as plain text with its marks still
visible, compare it with the example above. Look at every drawing and table
with its answers opened, in light and in dark appearance. Tell the teacher what you
added and that it is worth previewing before publishing.
