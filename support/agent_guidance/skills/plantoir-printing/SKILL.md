---
name: plantoir-printing
description: Use when writing or changing a Plantoir course page that students will print - a worksheet, handout, practice set, review sheet, quiz, answer key or anything "printable". Says how to mark the page printable, how to write answers so they move to an answer key, how hints and self-checks print, and how to hand out an existing PDF instead. A handout made as a PDF rather than a page, including a quiz or test for marks, is plantoir-handouts.
---

# Making a Plantoir page printable

This working folder holds courses for Plantoir, which turns each course
(`courses/<CODE>/`, an Obsidian vault of Markdown pages) into a class
website. A page can print as a handout that looks like a typical LaTeX
worksheet: Latin Modern type, a bold title, numbered questions ("1.", "2.")
with lettered parts ("a)", "b)") side by side in columns, plain text with no
coloured boxes (a worked example keeps a peach box, and code a thin one),
the school name, the blanks a student fills in, and a footer with the page's
title, the course code and "Page 1 of 3". The Print button opens a menu -
Portrait or Landscape, then **Questions only**, **Answers only** or
**Both** (the questions, then the answers on a fresh page, numbered
separately: "Answers 1 of 2"). Nothing prints until one is chosen. This
file is managed by Plantoir and is replaced when Plantoir updates; do not
edit it.

When a teacher asks for something to print, offer the house style too: a
handout made as a PDF from a LaTeX source, with its answer key from the
same file, is the `plantoir-handouts` skill
(`.claude/skills/plantoir-handouts/SKILL.md`). A quiz or test for marks is
usually printed that way; whether it also goes on the class website is the
teacher's call - ask.

To change the words on a page, edit the page's file yourself. Do not look
for a plantoir tool that does it. Before your first edit, back up the course
with the plantoir tools.

## 1. Mark the page printable

Add `printable: true` to the settings block at the top of the page:

```markdown
---
printable: true
---
```

Write it exactly like that - `true`, not `"true"` or `1`. Leave the page's
other settings (`publish`, `publishForSection1`, dates, tags) as they are.
Nothing else about the page changes on screen except the Print button.

## 2. Number the questions, and put every answer in a FOLDED callout

Write each question under a heading `### Question 3` (or `## Question 3`).
On paper the heading becomes a number in the margin, beside the question's
words - write the question as the text under the heading, not in the
heading. **The number typed is the number printed**, in the questions and in
the answer key. Plantoir adds none of its own, so type the numbers students
should see, in order: numbers that skip or repeat print that way. When you add
or take out a question, renumber the headings after it. A heading that says
anything but `Question` and a number is an ordinary heading, `### Question`
included: it prints as typed. A numbered list directly under a question is its
PARTS, lettered a), b), c); short parts print in two or three columns, as
LaTeX's `tasks` does.

An answer is a callout folded with `-` after the kind. Use `answer`,
`solution` or `success` as the kind, or any kind whose title starts with
"Answer" or "Solution". Leave the title off: the answer key labels it by the
question it belongs to - its number, or, for a question with no number, its
first line.

```markdown
### Question 3

Simplify.

1. $5x + 2(x - y)$
   > [!answer]-
   >
   > $7x - 2y$
2. $3a - 2b + 4a - 9b$
   > [!answer]-
   >
   > $7a - 11b$
```

That prints "3. Simplify." with a) and b) side by side, and in the answer
key "3. a) 7x - 2y  b) 7a - 11b".

- **Give final answers only**, the way an answer key does: the result, not
  the working, unless the teacher asks for worked solutions. Worked solutions
  on a page are set out as `plantoir-handouts` section 15 says: one step per
  line, an equals sign starting the first line. Answers written as sentences
  carry that section's note about wording.
- **Always leave an empty `>` line after the callout's first line.** Without
  it, a callout inside a list puts its whole body into the title, so the
  answer shows on screen with the callout closed and prints as the label.
- An answer straight after an open `question` callout (section 3) belongs to
  that callout.
- All the answers can go in ONE folded box at the end of the page instead, each
  under the same heading as its question. Each prints under the number typed in
  the box's own heading:

  ```markdown
  > [!solution]- Solutions
  > ### Question 1
  > The slope is 2.
  >
  > ### Question 2
  > It is 1.
  ```

  A numbered list there prints lettered, a), b), c), only when that question
  has lettered parts on the page. Otherwise it keeps its numbers, so worked
  steps can be typed 1., 2., 3.

- An answer under no question is labelled by where it sits: the
  number of its list item ("2."), after the heading above the list when that
  heading is not a question ("Practice · 2."), otherwise the nearest heading,
  otherwise "Answer 1", "Answer 2", ... An answer with a title of its own
  ("Why the loop stops") is labelled by that title.
- Anything after the title like "(click to expand)" is dropped on paper.
- An answer left OPEN (no `-`) prints where it is, on the worksheet. Never
  use that for answers.
- Do not put answers inside tables, or inside another callout: they cannot
  be lifted cleanly.

## 3. Worked examples, hints and self-checks

- A **worked example** is an `example` callout, left open. It is the only
  callout that prints in a box (the LaTeX handouts' peach box); put it just
  before the questions it teaches:

  ```markdown
  > [!example] Substitute and Evaluate
  > Evaluate $3x - 2y + 1$ when $x = 4$ and $y = -3$.
  ```

- Every other callout (note, tip, warning, ...) prints as its title in bold
  and its words as plain text, with no box or icon.
- A folded hint prints in place, opened, on the worksheet:

  ```markdown
  > [!tip]- Need a hint?
  >
  > A difference of squares factors as $(a - b)(a + b)$.
  ```

- A `question` callout is a question too. Folded, its TITLE is the
  question and its body goes to the answer key; open, its title and then its
  body are the question. It has no number unless it is straight
  under a heading such as `### Question 4`, whose question it then is, or is
  itself titled `Question 4`.

  ```markdown
  > [!question]- Which of these expansions is a perfect square?
  >
  > Questions 1 and 2.
  ```

- A page's `description` in its settings prints under the title in grey, as
  the instructions line of a LaTeX worksheet does.
- Code prints in a thin box, black, with its line numbers; a long program
  continues onto the next page with its numbers counting on.
- A text block prints wrapped whether or not it says `wrap`. Still write
  ` ```text wrap ` (the `plantoir-page-authoring` skill, section 9), so it
  wraps on screen too. A ` ```text nowrap ` block (a drawing, columns lined
  up with spaces) wraps on paper as well, so a line longer than the printed
  line breaks there; keep such a block narrow on a page that prints.
- A checklist (`- [ ]` outside a quiz) prints its boxes as the student
  ticked them on their own computer, each tick drawn in ink - not as the
  page's `[ ]` and `[x]`. A worksheet meant to come back blank should use
  a numbered list or questions, not boxes.
- Boxes under a success-criteria heading are also counted on the site's
  **My Progress** page (the `plantoir-page-authoring` skill, section 11),
  whether or not the page is printable. That page prints with the student's
  own ticks too, from the browser's Print command.
- **A blank students write on.** A page has one: a fill-in-the-blank
  question's `` `____` `` inside a ` > [!quiz] ` callout, which prints as
  a line (the `plantoir-quizzes` skill). Never make one by hand - no row of
  underscores, no `\_\_\_`, and no empty lines or `<br>`s typed to leave
  writing room, which print at whatever height the page happens to give
  them. The house rule for paper is that a line carrying a blank is about
  two lines tall, so a wrapped prompt still leaves a full line to write on,
  and the site does that itself: a quiz blank prints as a line with the
  room above it, from Print and from ⌘P alike. When a sheet needs more room
  than that for written answers, make it a PDF handout instead
  (`plantoir-handouts`, section 4) and hand it out from the page (section 4
  below). If the room makes it a page longer, accept it and say so.

## 4. Handing out a PDF the teacher already has

Put the PDF in the course's `Media` folder (where Obsidian puts attachments)
and name it by its FILE NAME only - never a path:

```markdown
---
printPdf: "[[Unit 3 Review.pdf]]"
---
```

`printPdf: Unit 3 Review.pdf` works too. The Print button then simply opens
that PDF; it wins over `printable: true`. If the file is missing, is not a
PDF, or is given as a path, Plantoir says so when the site is previewed and
the page falls back to the generated handout (or to no button).

**A suggestion, when a page and a handout carry the same questions.** When
a page of the site and a PDF handout made with the `plantoir-handouts`
skill hold the same or largely the same content, you may offer, once and
in one sentence, to make the page's Print button hand out the PDF: "This
page and the handout carry the same questions. Would you like the page's
Print button to give students the handout's PDF instead of a print of the
page?" It is one way to start, not the only way, and never done unasked.
On a yes, follow the handouts skill's section 2 ("On the class website"):
copy the PDF into `Media`, set `printPdf`, and copy it again after every
later compile. **Before the Print button hands out a file that holds
answers** (a joined `Name - with Answers.pdf`), say plainly that students
who press Print will get the answers, and set it only on the teacher's
yes. An answer key on its own, `Name - Answers.pdf` or
`Name - Solutions.pdf`, is never what the button offers. A quiz's or test's
solutions, its `Name - Full Solutions.pdf` included, are never linked from a
page either.

## 5. Pictures and diagrams

Images, Mermaid diagrams, maths and code all print. Images and figures are
never split across pages, are scaled to the page's width, and a picture
taller than a page is scaled down to fit one; diagrams print in light colours
even when the reader uses dark mode. A displayed formula a little too wide is
set smaller to fit, and a much wider one is broken between its terms; it
cannot be split across pages, so keep one shorter than half a page, and never
put one very long `\text{...}` or matrix on a line of its own. A table of
eight columns or more prints in smaller type; keep tables to about ten
columns of short words. If anything would still be cut off, the page refuses
to print and says so plainly rather than printing a handout with something
missing - the teacher can then try the other orientation.

Graphs (` ```functionplot `), TikZ diagrams (` ```tikz `) and statistical
plots (` ```plot `) print too, in black on white, whole, and each graph at
the bounds the page gives it, whatever a student zoomed to on screen. A
plot's numbers, under its Data line on screen, do not print. How to write all
three is in the `plantoir-math-graphs` skill.

Runnable code blocks (` ```python run ` on a page with `codeRunner: true`)
print as code and nothing else - no buttons, input box or output: the
teacher's code, or the student's own if they changed it before pressing
Print. How to write them is in the `plantoir-runnable-code` skill.

Self-check quizzes (` > [!quiz] ` callouts) are questions too. Each prints
with its choices lettered beside an empty circle or box ("○ a) ..."), and a
line for each blank. It has no number unless it is straight under a heading
such as `### Question 3`, whose question it then is. The answer key gives its
answer under that number ("3. b) ..."), or under the quiz's first line when it
has none, then its explanation, without the explanation's title ("Why"), so
never write the same answer again in an answer callout. How to write
quizzes is in the `plantoir-quizzes` skill.

## 6. The Curriculum connection never prints

Many pages end with a section headed `## Curriculum connection` that
transcludes the curriculum expectations the page addresses (`![[A1.1]]`).
It is for the teacher and the course's Curriculum Coverage map, not for
students, so it is NEVER printed: not on the worksheet, not in the answer
key, and not when the page is printed with the browser's own Print (⌘P or
Control-P). It stays on the page on screen. Plantoir leaves off the heading
and everything under it up to the next heading of the same or a higher level.

A course can have it folded into a box instead, and the box is left off the
same way:

```markdown
> [!INFO]- Curriculum connection
>
> ![[A1.1]]
```

- Write it in the form the course's other pages use, and keep the heading or
  the box's title as it is ("Curriculum connection" or "Curriculum
  connections", any capitals), so the expectations stay off paper and on the
  coverage map.
- Put nothing students need inside the box, or below the heading - no
  questions, answers or instructions - unless a new heading of the same level
  (`##`) comes first.

## 7. Check it

Ask the teacher to preview the section in Plantoir and press Print on the
page, then choose Questions only, Answers only or Both. In Plantoir's own
preview, Print opens the page in their web browser to print. Choose
Landscape in the page's Print menu - the handout is laid out before the
browser's print window opens - and, in Safari, choose Landscape in its print
window too: Safari opens it on Portrait whatever the page asks.
