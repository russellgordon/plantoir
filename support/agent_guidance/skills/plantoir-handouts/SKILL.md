---
name: plantoir-handouts
description: Use when a teacher asks for help making something to print and hand out - a worksheet, warmup, review sheet, practice set, quiz, test, task cards, answer key or solutions - or asks for one to be made, in any course. Offers the house style (a LaTeX source compiled to a PDF, with its answer key from the same file), says where the files go (and remembers the folder for the course), how the page looks, how tables are bordered and aligned, how far a graph is drawn, how the answer key keeps the question copy's layout, worked examples with substituted values and side notes, a hints sheet from the same source, the finite-difference scaffold, double-sided task cards, coloured code (Swift, Python), lesson materials (warmups, summaries, exercises) and plain wording, how working is set out in a key, what each colour means, a package for a student working alone, how quizzes and tests differ, and how every answer is checked, every page rendered and looked at, and the checker run before handing over.
---

# Making a printed handout in the house style

This working folder holds courses for Plantoir, which turns each course
(`courses/<CODE>/`, an Obsidian vault of Markdown pages) into a class
website. Paper handed out in class can come from two places, and they are
meant to look the same: a page of the site printed with its Print button,
and a PDF made in this house style. This file is managed by Plantoir and is
replaced when Plantoir updates; do not edit it.

## 1. Offer the house style first

"Handout" here means anything that will be printed: a worksheet, a warmup,
a review sheet, a practice set, a quiz, a test, an answer key, or a
solutions set. When a teacher asks for one, in any course, offer the house
style below as the starting point, in one or two sentences:

- **A PDF in the house style** (this skill): a LaTeX source compiled to
  `Name.pdf`, with the answer key `Name - Answers.pdf` made from the same
  source. Best for paper that is only ever printed. A quiz or test for
  marks is usually printed this way; whether it also goes on the class
  website is the teacher's call - ask.
- **A page on the class website that prints**: the `plantoir-printing` skill
  (`.claude/skills/plantoir-printing/SKILL.md`, the same file is at
  `.agents/skills/plantoir-printing/SKILL.md`). Best when students should
  also see it online.

Do not build it as HTML, a Word file or anything else unless the teacher
asks for that. If the teacher has already said which they want, do that
without asking again.

Before writing anything, check that the two programs it needs are on the
computer (section 8). Before saying a handout is done, go through
**"Before you hand over"** at the end of section 8, every line of it.

**The starters are finished sheets to imitate, not empty templates.**
`starters/Handout.tex` is three pages: worked examples in peach boxes with
the substituted values in red and a note beside each step, a table and a
graph inside a box, a table with negatives, a line drawn to the grid's
edge with arrowheads, a graph of a situation that stops at its end points,
fill-in blanks, a hints sheet, and an answer key on the same tables and
grids. Make every handout at least that finished: keep those forms, and
change the content to what the teacher asked for.

A unit plan's assessments are made here too, and copied into the plan by
the `plantoir-unit-planning` skill (`.claude/skills/plantoir-unit-planning/SKILL.md`,
the same file is at `.agents/skills/plantoir-unit-planning/SKILL.md`).

## 2. Before writing anything

- **Start from an existing source.** Ask whether the teacher has a handout
  in this style already (a `.tex` file with `\qa` in it), or look beside
  where this one will go. Copy the closest one and reuse its preamble,
  macros and look rather than writing a new preamble. With nothing to start
  from, copy the starters beside this file: `starters/Handout.tex` with
  `starters/Handout - Answers.tex`, or `starters/Quiz.tex` with
  `starters/Quiz - Solutions.tex` for a quiz or test, or
  `starters/Task Cards.tex` with `starters/Task Cards - Answers.tex` for
  task cards (section 11). A paper with code on it also takes a block from
  `patterns/code.tex` (section 18). Copy them, never edit them here.
- **Where the files go: never inside `courses/`.** A file in a course
  folder that is not a page goes on the class website as soon as a page
  students can see links to it or shows it, so a `.tex` source or an answer
  key kept there is one link away from being one students can download. The sources, their `- Answers` wrappers and every PDF live in
  one folder per course, outside the course, and the course remembers it:
  - **Read `courses/<CODE>/.internal/handouts/handouts.json` first.** Its
    `folder` is this course's folder: a full path, or a name to find from
    the working folder (the folder that holds `courses`). If that folder
    exists, use it.
  - **If the file is missing, or has no `folder`, use the default without
    asking:** a folder named `<CODE> Materials` in the working folder,
    beside `courses` (`ICS3U Materials` for the course in `courses/ICS3U`).
    Make it only when you save the first file in it, and write the
    file below at the same time - creating the `handouts` folder inside
    `.internal`:

    ```json
    {"folder": "ICS3U Materials", "recorded": "2026-10-31"}
    ```

  - **If the file names a folder that is not there** (renamed, moved, or
    another computer), do not make it again: ask the teacher where to keep
    this course's materials, and write their answer.
  - **Say the folder back every time** ("I'll keep this in ..."), the
    default too, so a folder from last school year is noticed rather than
    reused unseen.
  - **If the teacher wants another folder,** write it: a folder inside the
    working folder from there (`Paper/ICS3U`), any other as its full path,
    never one inside `courses/`, and on a Mac only one inside their home
    folder. Put their own words in `teacherSaid` and today's date in
    `recorded`. A new answer replaces the file. What is already in the old
    folder stays there.

    The teacher can also choose the folder in Plantoir, under Materials in
    the course's settings, which writes this same file without
    `teacherSaid`. Inside the folder they may keep a folder per unit and
    per day (`Unit 2/Day 3/`); follow what is there. The places under a folder
    whose name starts with a dot that a Plantoir skill may write are two:
    `.internal/handouts/handouts.json` (this skill's) and `.internal/planning/`
    (the `plantoir-unit-planning` skill's); leave everything else under
    `.internal` alone. It lives there because
    it travels with the course (a backup, an archive, a restore) and is
    never copied to the class website.
- **On the class website, only the PDF a page hands out.** Copy it into
  the course's `Media` folder and follow section 4 of `plantoir-printing`:
  - `Name.pdf` - the default.
  - A joined `Name - with Hints.pdf` (the questions, then the hints) for
    an exercise whose page gives hints (section 13).
  - A joined `Name - with Answers.pdf` (the questions, then the answer
    key, as one file) for a worksheet or handout whose page gives the
    answers as well, when the teacher wants that; never while an exercise
    is in its hints period (section 13). How to join two PDFs is in
    section 3.
  - A quiz or test may go on the website if the teacher wants it there;
    its **solutions never do**, at any time, even after every student has
    written it. That is the marking key and the full solutions alike
    (section 6): never copied into `Media`, never linked from a course page,
    never a page's `printPdf`. They may go in the unit's plan, in the
    `Answer Keys` folder the `plantoir-unit-planning` skill keeps. A practice
    test is different: students do get its full solutions.
  - Never a `.tex`. After every change to the source, compile again and
    copy the PDF into `Media` again, so the site never hands out an old
    copy. Before saying it is done, compare the copy in `Media` with the
    one in the handouts folder, byte for byte, and say so if they differ.
- **A suggestion: the page's Print button hands out the PDF.** When a page
  of the site and a handout carry the same or largely the same content,
  you may offer, once, in one sentence, to make the page's Print button
  give students the handout's PDF instead of a print of the page ("This
  page and the handout carry the same questions. Would you like its Print
  button to hand out the PDF?"). It is a starting point a teacher can take
  or leave, never done unasked. On a yes, copy the PDF into `Media` and set
  the page's `printPdf` to it (`plantoir-printing`, section 4); the button
  then opens the PDF. **Before the Print button hands out a file that
  holds answers** (a joined `Name - with Answers.pdf`), say plainly that
  students who press Print will get the answers, and set it only on the
  teacher's yes. An answer key on its own (`Name - Answers.pdf`,
  `Name - Solutions.pdf`) is never what the button offers.
- **The names.** `Name.tex` and `Name - Answers.tex` for a worksheet or
  handout; `Name.tex` and `Name - Solutions.tex` for a quiz or test. Check
  that a new name does not differ from an existing file in that folder only
  by capital letters: on most computers that is the same file, and the
  compile would overwrite it.
- **The corners: read the course's print settings.** They are in
  `courses/<CODE>/course_config.json`, and the class website lays out its
  printed pages from them (section 5 says how):
  - `print_school_name` - the school's name. If it is missing or empty,
    ask the teacher for it, and mention that putting it in Course
    Settings, under Printing, makes the website's printed pages carry it
    too. **The school's name comes only from the course's settings or from
    the teacher in this conversation**, never from anywhere else (another
    file, another course, your own memory). If the teacher gives none,
    leave the corner empty (`\newcommand{\schoolname}{}`): never a
    placeholder such as "School Name".
  - `print_school_name_at` - where the school's name goes: `header_left`
    (top left, also when the key is missing), `footer_left` (bottom left)
    or `none` (not printed).
  - `print_course_code_at` - where the course code goes: `footer_left`
    (also when missing), `header_left` or `none`.
  - `print_blanks` - the blanks a student fills in: any of `name`, `date`,
    `class_number`, always printed in that order. Missing (or `null`) means
    Name and Date only; an empty list means none.
  - `class_noun` - when it is `meeting` (a club), the `class_number` blank
    prints as Meeting #, on the website's paper and on yours. In every
    other course it prints as Class #.

  The course code is the folder's code (`course_code` if a reference
  course's folder has a year after it), in capitals. Do not edit
  `course_config.json` yourself unless the teacher asks.

## 3. One source, two or three outputs

`Name.tex` holds the questions and the answers together, behind a switch
defined in its preamble (the starters have it):

```latex
\newif\ifanswers
\ifdefined\showanswers \answerstrue \fi
\newcommand{\qa}[2]{\ifanswers #2\else #1\fi}   % question, or its answer
\newcommand{\onlyq}[1]{\ifanswers\else #1\fi}   % questions only
\newcommand{\onlya}[1]{\ifanswers #1\fi}        % answers only
```

`Name - Answers.tex` (or `Name - Solutions.tex`) is two lines:

```latex
\def\showanswers{}
\input{Name.tex}
```

Compile both, so `Name.pdf` and `Name - Answers.pdf` sit beside the
source.

An exercise with hints (section 13) has a third wrapper,
`Name - Hints.tex`, copied from `starters/Handout - Hints.tex`:

```latex
\def\showhints{}
\input{Name.tex}
```

It makes `Name - Hints.pdf`: the hints alone, titled "Hints", one item per
question ("Question 1", "Question 2", ...). In the source they are one
block right after `\begin{document}`, inside `\ifhints`, ending with its
own `\end{document}`; each hint is `\hint{3}{...}` for question 3 (the
starter's `Handout.tex` defines `\hint` and `\ifhints`, and its block has
a hint for every question). Nothing else in the file changes, so the
question copy and the answer key compile exactly as they would without
hints. One source, so the hints never drift from the worksheet.

**Joining two PDFs into one**, for a page's Print button or to hand out
on one sheet: `Name - with Hints.pdf` is the questions then the hints,
`Name - with Answers.pdf` the questions then the answers. With Poppler
(the program that renders pages, section 8):

```bash
pdfunite "Name.pdf" "Name - Hints.pdf" "Name - with Hints.pdf"
pdfunite "Name.pdf" "Name - Answers.pdf" "Name - with Answers.pdf"
```

Without `pdfunite`, `tectonic` joins them: write `join.tex` beside them,
compile it, rename `join.pdf`, and delete `join.tex`. Write each file name
as it is, spaces and all, with no quotation marks (measured: quotation
marks around a name with spaces fail to load):

```latex
\documentclass{article}
\usepackage{pdfpages}
\begin{document}
\includepdf[pages=-]{Name.pdf}
\includepdf[pages=-]{Name - Hints.pdf}
\end{document}
```

A joined file is made again every time either part is compiled again.

**The answer key keeps the question copy's layout.** A student holds the
two side by side, so what they wrote on and what they check against must
look the same:

- A table is the same table in both: the same orientation (vertical in
  both, or horizontal in both - section 9), the same columns, the same
  alignment, the same row pitch.
- A graph is the same grid in both: the same axis ranges, the same scale
  and the same printed size. The question copy shows the empty grid the
  student draws on; the key shows the same grid with the answer on it.
- So author each table and each graph ONCE, outside the switch, and switch
  only what changes: the cell contents (`$1$ & \qa{}{$-2$} \\`) and the
  plotted answer (`\onlya{\addplot ...;}` inside the `axis`). The starter's
  questions 4, 6 and 7 do exactly this.
- Never a vertical table in the question copy with a horizontal one in the
  key, never a smaller, more compressed or differently scaled grid in the
  key, and never a table that appears only in the key. The checker
  (section 8) finds a table inside an answers-only branch, and axis
  options or a column spec that switch between the copies.
- **A graph only in the key is allowed where it serves the topic**: for
  example, when students graph on their own grid paper, the question copy
  has no grid and the key draws each answer on a grid of its own. Decide
  it by the topic and what the teacher asked; where students draw on the
  sheet, the grid is in both copies. The checker prints each graph found
  only in the key as a note, never a problem, so it is a judgement you can
  name to the teacher.
- **The key's instructions line says equivalent forms are fine**, with an
  example from the sheet: "Final answers only. Equivalent forms are fine
  (for example, $(0, 3)$ or "the $y$-intercept is 3")." The starter's key
  says it.
- **On a warmup or a quiz, which leave room for the working, the key's pages
  match the question copy's.** Keep each answer in a slot exactly as tall as the room the question copy
  leaves: `\answerroom{4cm}{...}` in the starters, blank on the question
  copy and holding the answer in the key. One source gives both the same
  page breaks, so the key never ends half a page early. Put the key's notes
  beside the answers they explain.
- **How working is set out**, in a key or in solutions, is in section 15.

## 4. The look

- `\documentclass[11pt]{article}`, letter paper (a test may use legal
  paper), 0.75in margins with 0.9in at the bottom, `lmodern` with
  `\usepackage[T1]{fontenc}`, no paragraph indent.
- A bold sans title (`{\LARGE\bfseries\sffamily \doctitle}`), then a grey
  subtitle line of instructions.
- A handout that draws on a textbook carries a grey line under its title:
  `Adapted from <book>, <pages>`. An assessment (a quiz or test) never does.
  A source line on a quiz tells students where to look the questions up,
  so leave it off unless the teacher's own quizzes carry one.
- `tasks` columns for short a), b), c) parts side by side. The answer key
  keeps the worksheet's column count unless the answers need the room (a
  long answer that would wrap in a narrow column); the checker prints a
  changed count as a note, for your judgement, not a problem. On a quiz or test, a part that runs
  to more than one line hangs under its first word (section 6).
- `pgfplots` for graphs. How far a graph is drawn, and when it has
  arrowheads, is in section 12.
- **A blank students write on is about two lines tall.** Any line that
  carries a fill-in blank gets the room, so a prompt that wraps still
  leaves a full line of writing above the blank. The blank macro carries
  an invisible strut, so nothing is spaced by hand - the starters'
  `\fillin`:

  ```latex
  \newcommand{\fillin}[2][3.2cm]{\ \qa{\rule[-0.2em]{#1}{0.4pt}}{\makebox[#1]{#2}\llap{\rule[-0.2em]{#1}{0.4pt}}}\rule[-0.2em]{0pt}{2.1em}}
  ```

  `its slope is \fillin[2cm]{$2$}` draws the blank on the student copy and
  writes the answer on the same line in the key, at the same height
  (section 3). Never fake the room with blank lines, `\vspace` or
  `\\[1em]` typed between prompts, and never a row of underscores. If the
  room makes the sheet a page longer, accept it and tell the teacher it
  grew. (The Name, Date and Class # blanks in the header, Meeting # in a
  club, are not prompts and keep their own one-line `\fillblank`.)
- Tables: full borders, alignment by column, decimals and tables side by
  side are in section 9; the finite-difference scaffold in section 10;
  task cards in section 11.
- **Worked examples** in peach `tcolorbox` boxes with dark-red sans titles,
  one before each group of questions it teaches. The answer key hides the
  worked examples behind a `\strand` heading of the same name and gives
  final answers only, with a graph where the answer is a graph. A good
  example teaches the WHOLE method a question below it needs, in the order
  a student does it:
  - the steps aligned on `=`, in an `align*` or `alignat*`;
  - each value put in marked in red with `\sv` ("$2(\sv{-3})^2$");
  - a blue note beside the step a student gets wrong, with `\sidenote`
    after `&&` in an `alignat*` ("Expand the brackets.");
  - a small heading for a second part of the method, with `\method`
    ("Check");
  - for a graphical method, the table of values and its graph INSIDE the
    box, side by side in two `[t]` minipages (the right one starting with
    `\vspace{0pt}`), the graph's label on a peach patch;
  - where it helps, a small framed note beside it (`notebox`), or two
    short workings side by side.
  A grey box of instructions before a group of questions is `groupnote`.
  `patterns/worked_examples.tex` shows each of these, compiled; the
  starter's three examples use them.

## 5. Header and footer

All four corners `\small\sffamily\color{gray}`, no rule under the header,
with `fancyhdr` and `lastpage`, laid out as the course's print settings
do (section 2), so paper from the website and from here looks the same.
With the school's name top left, the course code bottom left and all three
blanks, that is:

```latex
\pagestyle{fancy}
\fancyhf{}
\renewcommand{\headrulewidth}{0pt}
\newcommand{\fillblank}[2]{#1 \rule[-0.15em]{#2}{0.4pt}}
\fancyhead[L]{\small\sffamily\color{gray}\schoolname}
\fancyhead[R]{\small\sffamily\color{gray}\fillblank{Name}{3.2cm}\quad\fillblank{Date}{2.2cm}\quad\fillblank{Class \#}{1.4cm}}
\fancyfoot[L]{\small\sffamily\color{gray}\doctitle\ $\cdot$ \coursecode}
\fancyfoot[R]{\small\sffamily\color{gray}Page \thepage\ of \pageref{LastPage}}
```

- **Top left**: whatever `print_school_name_at` and `print_course_code_at`
  put at `header_left` - by default the school's name. Two in one corner
  read `\schoolname\ $\cdot$ \coursecode`, school first.
- **Top right**: the blanks `print_blanks` lists, in the order Name, Date,
  Class #, at the widths above. Leave out the `\fillblank` of any it does
  not list (by default Class # is left out, as in the starters). When
  `class_noun` is `meeting`, the last one is
  `\fillblank{Meeting \#}{1.4cm}`, never Class #.
- **Bottom left**: the handout's title, then whatever is placed at
  `footer_left` - by default the course code of the course it is for
  (`MPM2D`, `ICS3U`, `SCH3U`, ...). With nothing placed there, the title
  alone.
- **Bottom right**: `Page 1 of 3`.

## 6. Quizzes and tests

- **The marks stand in a column of their own, at the left.** `\pagemarks`
  prints its underlined heading, Marks, once at the top of each page.
  `\score{K 4}`, straight after a question's number, prints that question's
  marks in the column, in bold, level with its first line.
- **Each category's total is beside the title, under a slash.**
  `\slashtotal{K 10}` prints one, with room above the slash for the mark the
  student earned. The totals are the sums of the questions' marks: add them
  up again after every change, with the number of marks under the title. The
  checker compares all three.
- **A test is in parts.** `\parthead{Part A: Multiple choice}{...}` prints
  the part's name, then a grey line with its category and what to do. One
  category to a part, and one part to a page, where the questions allow it.
- **Multiple choice**: `\ch{a}{...}` is an option and `\rch{b}{...}` the right
  one, which the solutions ring. `\optsrow` sets four options in a row,
  `\optsgrid` two by two, and `\optsstack` one under another.
- **Every question has the same room in both copies** (`\answerroom`,
  `\partbox`), so a page of the solutions lies over its page of the test.
- A longer test may be on legal paper: write `legalpaper` for `letterpaper`.
- A second version is a separate source with parallel questions, never a
  switch inside one file.
- A unit test with versions, a marking guide and a marking kit is
  the `plantoir-test-authoring` skill
  (`.claude/skills/plantoir-test-authoring/SKILL.md`, the same file is at
  `.agents/skills/plantoir-test-authoring/SKILL.md`). It makes each
  version from `starters/Quiz.tex` in this house style.
- In the solutions, working is dark blue and balancing steps (what is done
  to both sides) light red, so they stay distinct when printed in greyscale.
  Each step is on its own line (section 15).
- **The marking key is printed in grey on the Solutions copy.** A small grey
  flag, `\markflag{K}`, stands beside each line of working that earns a
  mark. Under the answer, a short grey italic note, `\markernote{...}`,
  tells the marker what earns each mark, what earns half, and what follows
  through from an earlier slip. The answer itself stays in the answer
  colour. The starter's questions 3 to 5 show it.
- **A lettered part hangs under its first word.** When a part a), b), c)
  runs to more than one line, every line after the first starts under the
  part's first word, and the letter stands alone to the left, as a numbered
  question's does. Write each part with `\qpart{b}{...}`, or with
  `\partbox{4cm}{c}{...}{answer}` when the part needs a slot of fixed height
  to write in. The slot is the same height in the solutions, so the two
  copies line up, and the answer sits at the part's edge (write it inline,
  not as a centred display, which ignores the edge). If an answer does not
  fit its slot, raise the height; it is one source, so both copies change.
  Never type a part as "b) ..." at the start of a paragraph, where its
  second line returns under the letter. Short parts side by side stay in
  `tasks` columns, which already hang, and whose letters line up with
  `\qpart`'s (both 1.8em in, `\partindent`).
- **Questions are worded in plain English**, as section 14 says.

`starters/Quiz.tex` has all of these; its question 5 is a worked example
of hanging parts. The four part macros (`\partindent`, `\qlabel`, `\qpart`
and `\partbox`) are a starting point, not a rule about their shape: if the
teacher's own quizzes set parts another way, or their house style differs,
adjust the macros to match, and keep what the rule asks (a part hangs, and
the two copies line up).

### Solutions are two files, never one

- **`Name - Solutions`** is the marking key, for whoever marks: the marks,
  the methods accepted, the notes to the marker.
- **`Name - Full Solutions`** is for students. It is a source of its own,
  copied from the paper's `.tex` with the answers always on (`\answerstrue`
  in place of the `\ifdefined\showanswers` line) and "Full Solutions" in its
  title. Take out "Marking key." and every `\markflag` and `\markernote`,
  then write the answers as below. Never make it by rewriting the marking key.

**Full solutions are the paper itself, filled in the way a student who earns
full marks would fill it in.**

- The same paper size, pages, title block and marks column, every question
  where it was, and every answer inside the space the student had
  (`\partbox`, or `\answerroom`). It has exactly as many pages as the blank
  paper; the checker compares them. If an answer is too long, cut words.
  Never shrink the type below the paper's small size, make a space taller or
  add a page.
- Answer the question fully, then stop. The working is always shown. There
  is no teaching, no check the question did not ask for, no second method,
  no example, no added table, and nothing written to a marker. An "Explain"
  gets one to three short plain sentences, in the terms the class was taught.
- The mathematics is vertical, one step per line, aligned on the equals
  signs (section 15). Units appear only in the closing sentence.
- Side notes beside a line of working ("substitute $(2, -1)$", "divide by 4")
  are all red, every one: write each with `\stepnote`, which `starters/Quiz.tex`
  defines, after `&&`. The blue `\sidenote` is only for the worked examples on
  a handout.

  ```latex
  \work{$\begin{alignedat}{2}
    4 + 2k &= 20 \qquad && \stepnote{subtract 4} \\
    2k &= 16 && \stepnote{divide by 2} \\
    k &= 8
  \end{alignedat}$}
  ```

- A step pattern counted on a graph is drawn as a staircase, in a colour that
  contrasts with the curve (red on blue), never described in a sentence.
- A printed blank keeps its rule, with the answer written on it (`\fillin`
  does this).
- Each question ends, inside its own space, with a small grey line that names
  the lesson summary where the idea was taught, linked straight to that
  summary's PDF on the class website. A class that does not use the website
  gets the title with no link. Where a question draws on two summaries, write
  "parts a), b), and c) of this question", never "parts a) to c)", which
  reads as parts of the linked page.
- One writer for each version, working from a model the teacher has approved;
  a separate reviewer solves every answer again; and every page is compared
  beside the blank paper's.

## 7. Answers are checked, and new questions are reviewed

- **Verify every answer independently**, by solving it again a different
  way or by substituting it back. An answer key with one wrong answer costs
  the teacher a class.
- **A newly written question set** (a new test, a rewrite, a practice
  set, a lesson's materials) has three roles, each a separate agent, and
  goes through these steps:
  1. **The writer** builds it.
  2. **A checker** solves every answer again from scratch, checks every
     hint, and compares the copies with each other.
  3. **An adversarial reviewer** attacks it, for fit to what the teacher
     asked: one idea per card, nothing given away early, every answer
     explains why, and wording plain enough for a student who is learning
     English. The same reviewer runs the question-and-answer audit below.
  4. You, the lead, make a coherence pass against what the teacher asked
     (where the set has task cards and a summary, the cards lead where the
     teacher wants them to and the summary is accurate and complete; an
     exercise stays on its topic); then any question that changed goes back
     to the reviewer.

  Fix what each finds before the final compile. If you cannot start another
  agent, say plainly that the questions have not had these checks.
- **Adapting a textbook page**: renumber the questions that are kept.

### The question-and-answer audit

This is a second pass, separate from solving the answers again. Every answer
can be right and the set still be wrong, because an answer does not match
its question. Someone other than the writer does it, before the teacher sees
the set. Go one question at a time: list what the question asks, list what
the answer shows, and match the two lists. Flag each of these:

1. **An answer that shows what the question never asked for**: a check, an
   extra point, a second method, a comparison with another equation. Either
   the question gains a line asking for it, or it leaves the answer.
2. **A part with no answer**, or an answer that states a result without the
   reason.
3. **A word, term or object not yet introduced** on that card, an earlier
   card or an earlier lesson, or a term used in two senses.
4. **A step the question gives no way into.** The question gets a hint in its
   wording.
5. **A giveaway across questions**: something printed on one card (a marked
   point, a number, a term, a warmup's title) that answers a later card or a
   teacher's prompt. Also a later card that needs a card the group no longer
   holds: print the graph again on the later card.
6. **Copies that do not match**: a card and its discussion page, a summary and
   its page, or a question paper and its key, not saying the same thing in
   the same words.

The audit covers the short answers in the teacher's set too, and its prompts
for groups that are stuck or fast. Put this in the brief you give the
reviewer:

```text wrap
You did not write this set. Your job is to find what is wrong with it. First attack the sequence: is there one idea per card, is anything given away early, does every answer explain why, and could a student who is learning English follow every sentence? Then run the question-and-answer audit in section 7 of the plantoir-handouts skill, all six checks, on every question, the teacher's short answers and the teacher's prompts. For each question, write what it asks, what its answer shows, and whether the two match. That the answers are correct is not enough.
```

## 8. Compile, look at every page, check, leave the folder clean

### The two programs, checked before writing anything

A handout needs two free programs: **Tectonic**, which makes the PDF, and
**Poppler**, whose `pdftoppm` turns each page into a picture you can look
at (and whose `pdfunite` joins two PDFs). Check for both FIRST, before
planning or writing, so a missing one is found before the work rather
than after it:

```bash
tectonic --version
pdftoppm -v
```

Where Plantoir has set these programs up for the teacher, the commands
find them. If one is missing, say in one sentence which one and what it
is for ("Tectonic, the free program that turns the handout into a PDF, is
not on this computer"), offer the way to get it below, and run it only on
the teacher's yes. Never switch to another format without asking.

- **A Mac with Homebrew**: `brew install tectonic` and `brew install poppler`.
- **A Mac without Homebrew, Tectonic**: its own installer, run INSIDE a
  folder of its own, never the working folder or a course (the installer
  puts the program in the folder it is run from):
  `mkdir -p ~/.local/bin && cd ~/.local/bin && curl --proto '=https' --tlsv1.2 -fsSL https://drop-sh.fullyjustified.net | sh`,
  then use `~/.local/bin/tectonic`.
- **Windows, Tectonic**: its own installer, in PowerShell, inside a folder
  of its own (`mkdir $HOME\tools; cd $HOME\tools`, never the working
  folder): `[System.Net.ServicePointManager]::SecurityProtocol = [System.Net.ServicePointManager]::SecurityProtocol -bor 3072; iex ((New-Object System.Net.WebClient).DownloadString('https://drop-ps1.fullyjustified.net'))`,
  then use `$HOME\tools\tectonic.exe`. Before the teacher says yes, tell them
  what this line does: it runs Tectonic's own installer from the internet,
  which also downloads and runs a small unzipping program and does not check
  either download. Windows may refuse to run `tectonic.exe`, because it is
  not signed; if it does, say so in one plain sentence.
- **Poppler without Homebrew, or on Windows**: there is no installer of
  its own. On Windows, `scoop install poppler` where Scoop is set up, or
  the builds at https://github.com/oschwartz10612/poppler-windows/releases
  unpacked into a folder of their own. Otherwise go on without it: see
  "Looking at the pages" below.

The first `tectonic` run downloads what it needs, once, so it needs the
internet that first time and can take a minute or two. Joining PDFs with
`tectonic` (section 3) downloads a few more files the first time. If a run
stops with "this bundle isn't cached", or with an "unrecoverable error" after
trying again to download files, the network is the likely cause: say so
plainly, and suggest trying at home if the school's network blocks it. On
Windows every run prints `Fontconfig error: Cannot load default config file`;
it is harmless.

### Compile

```bash
tectonic "Name.tex"
tectonic "Name - Answers.tex"
tectonic "Name - Hints.tex"      # only when the exercise has hints
```

`tectonic` writes only the PDF beside the source.

**A paper with coloured code needs one thing more** (section 18): Pygments, the
free program that colours the code, and leave for the page to run it. Plantoir's
`typeset_pdf` tool, where you have it, does both: use it. Only where you do not
have it, and `pygmentize -V` answers, write:

```bash
tectonic -Z shell-escape "Name.tex"
```

Without `-Z shell-escape`, or without Pygments, the page stops and says so.
**If you have neither `typeset_pdf` nor Pygments, install nothing.** Tell the
teacher in one sentence that this computer cannot print code in colour yet, leave
the source in its folder, and ask whether to wait or to make the paper without
coloured code.

### Looking at the pages

Render every page of every PDF into a temporary folder OUTSIDE the working
folder, and look at each picture before handing over: a column that ran
off the page, a box split across two pages, a graph in the wrong place or
an answer showing on the student copy are only found this way.

```bash
mkdir -p /tmp/handout-check
pdftoppm -png -r 80 "Name.pdf" /tmp/handout-check/Name
pdftoppm -png -r 80 "Name - Answers.pdf" /tmp/handout-check/Answers
```

On Windows the temporary folder is `$env:TEMP\handout-check`. If writing
there is refused, render into a folder named `.handout-check` inside the
handouts folder (never inside `courses/`) and delete that folder when you
have looked. If deleting is refused, tell the teacher the name of every
file left behind.

Without `pdftoppm`: if you can open a PDF's pages yourself (some
assistants can read a PDF directly), look at every page that way. If you
cannot look at the pages at all, tell the teacher plainly that they have
not been looked at. Render and look at everything you make, except
anything in a teacher-only folder, which is never opened.

### The checker

`tools/check_handout.py` beside this file reads the source, its wrappers,
its PDFs and its folder, and names every problem it can decide from them: a
column with a negative value or mixed whole numbers and decimals that is not
an `N` column, a table without its full border, a blank without its strut, a
table or graph only in the key, a relation with arrowheads that stops short
of the grid's edge or runs past it, a context graph with arrowheads, a
placeholder or a wrong corner, a missing wrapper, a hints block in the wrong
place, build files or pictures left in the folder, a PDF older than its
source, the wrong paper, and (with `--course-config`) an answer key in the
course's `Media` folder, an answers file there while the hints page is
published, an "- Answers" copy of an exercise page that would publish beside
its hints page, and any page of the course that links to, shows or prints a
quiz's or test's solutions. It also finds full solutions with a different
number of pages from the blank paper. It finds coloured code in a multiple-choice
option set with `\ch` or `\rch` (look at options set with `\task` yourself), marks
that do not add up to their totals, a paper whose code has lost its width check, and a task card that is on no
sheet or missing from the teacher set. Code set as a plain listing, a graph found
only in the key, and a key whose `tasks` column count differs are printed as notes, for your
judgement, and never count as problems. Run it, never import it, from the
working folder, when Python is on the computer:

```bash
python3 .claude/skills/plantoir-handouts/tools/check_handout.py "path/to/Name.tex" --course-config "courses/CODE/course_config.json"
```

(the same file is at `.agents/skills/plantoir-handouts/tools/`; on Windows
write `python` or `py` in place of `python3`). It exits
1 and prints one line per problem (a note, starting `note:`, is not one); fix each, compile again and run it
again until it finds nothing. It changes nothing. It also prints what it
cannot check, which is what you look for on the rendered pages. The size and
number of a PDF's pages are among those where Poppler's `pdfinfo` is missing.
Without Python, check each line of the list below by looking.

### Leave no build files

Of THIS handout's files, only `Name.tex`, its wrappers (`Name - Answers.tex`
or `Name - Solutions.tex`, and `Name - Hints.tex`), a test's `Name - Full
Solutions.tex` and their PDFs stay, with a joined `Name - with Hints.pdf` or
`Name - with Answers.pdf` if one was made; the rendered pictures and any
`join.tex` are deleted. The folder holds the course's other handouts too,
and perhaps folders for units and days: leave every file you did not make in
this session exactly as it is.

### Before you hand over

Go through every line, on the rendered pages of every copy:

- The checker found nothing (or, without Python, each item below was
  checked by eye).
- Every table has its top edge at 80 dpi; every column holding a negative,
  or mixing whole numbers and decimals, is right-aligned in a centred box
  (no small red "use N" anywhere); every other number column is centred
  (section 9).
- Every relation without a context reaches the grid's edge with both
  arrowheads showing; every graph with a context stops at its end points
  with none; no curve runs through a label (section 12).
- Every blank is two lines tall (section 4).
- The key's tables and grids are the same as the question copy's, and no
  answer shows on the student copy (section 3); a graph only in the key
  is one the topic needs. The hints give no answer away (section 13).
- Every worked example teaches its method in full, with the value put in
  marked and a note beside the step that needs one (section 4).
- All working is vertical, one step per line, with an equals sign starting
  its first line (section 15). Every colour that means something means one
  thing, and every tinted part has its label (section 16).
- No page is less than a third full except the last, nothing is clipped,
  no box is split across pages, no question is parted from its parts. In a
  summary, no page but the last has a large blank space, no heading sits
  alone at the foot of a page, and no page opens with a stray sentence or two
  (section 13).
- Every block of code is on pale yellow and in colour, no option's code is
  coloured, and every program was run (section 18).
- Each card's answer is on the back of its own card (section 11): the backs
  page shows each row the other way round.
- The corners come from the course's settings, with no placeholder left
  (section 5).
- Every answer was solved again independently, and new questions had their
  reviewer and the question-and-answer audit (section 7); if not, say so.
- No file is left but the ones listed above, and nothing was written in
  `courses/` except `handouts.json` and a PDF a page hands out. No page links
  to or prints a quiz's or test's solutions (section 2). No answer
  key is in the course's `Media` folder, and no answers file is there
  while an exercise is in its hints period.

## 9. Tables

`patterns/tables.tex` beside this file holds the five patterns, A to E,
compiled and checked, with what was measured in its opening comment. The
starters carry the preamble lines (`nicematrix`, the `tablehead` colour,
`\headstrut`, `\valuepitch` and `\rowstrut`, `\valuecol` with
`\setvaluecol`, and the column types `C` and `N`). Copy a pattern into the
handout; never edit it here.

- **A full outer border on every table**: fill-in tables students
  complete, tables built by a macro, tables on task cards and tables drawn
  in TikZ. In a `NiceTabular`, `[hvlines]`; in a `tabular`, `|` at both
  ends of the column spec and `\hline` above the heading row and below the
  last row; in TikZ, a closing rectangle. Never an open or top-less table.
- **A shaded heading row: `NiceTabular` for every new table** (pattern A),
  with `\CodeBefore \rowcolor{tablehead}{1} \Body`. It paints the colour
  first and every rule after it. A heading shaded with `\cellcolor` (also
  through a small heading macro that wraps it) and one shaded with a bare
  `\rowcolor` draw exactly the same thing: the fill lands on top of the
  rule above it and the rule on its left, and at 80 dpi - the check in
  section 8, and about what a screen shows - the table looks open at the
  top. Switching one for the other fixes nothing.
- **An existing `tabular` that stays a `tabular`** (pattern B):
  `\rowcolor{tablehead}[\dimexpr\tabcolsep-0.5pt\relax][\dimexpr\tabcolsep-0.5pt\relax]`
  at the START of the heading row, with both of those arguments and no
  `\cellcolor` in any cell. That keeps the side rules, but NOT always the
  top one: at 80 dpi the top rule vanishes at about half of the places a
  table can sit on the page (6 of 12 measured), exactly as with a bare
  `\rowcolor`, and a 600 dpi look never shows it. So look at the table's
  top edge in the 80 dpi pages of section 8; if it is gone, rewrite the
  table as pattern A. The one thing that closes pattern B is a preamble
  that redraws every `tabular`'s outer frame last - a teacher's own
  worksheet template may carry one, such as a block headed "Outer border,
  drawn last" - so if the preamble you copied has that block, keep it and
  pattern B is whole (0 of 12 positions lost, measured). Do not add that
  block to a handout that lacks it; use pattern A. A table being rewritten
  anyway becomes pattern A. Never mix the two kinds in one table.
- **Alignment is decided per column, by that column's values:**
  - A column holding **any negative value**, or **mixing whole numbers
    and decimals**, sets each value **right-aligned inside a box as wide
    as the column's widest value measured WITHOUT its sign, and centres
    that box in the column**:
    `\makebox[\widthof{$18$}][r]{$-6$}` in every cell (`\widthof` needs
    `\usepackage{calc}`), which the starters' column type `N{$18$}` does
    for you. The digits share one trailing edge, so units digits and
    decimal points line up, and they sit centred in the column; a minus
    sign juts out to the left of the box. That includes a column of zeros
    and negatives (0, -3, -4, -3, 0), an all-negative one (-6, -10, -14),
    and one such as 9.0, 10.5, 12.0. (This replaces a fixed 0.25 cm of
    trailing padding: the digits ended up hard against the right side of
    the column instead of in its middle.) **The x column counts too**: x
    from -2 to 2 holds negatives, so it is an `N` column as well.
  - A `C` cell holding a minus sign prints a small red "use N" beside it,
    so a centred column of negatives shows on the rendered page (it shows
    in the copy whose cells hold the negative: an answer written only in
    the key shows it in the key). An `N` column never does. The checker
    (section 8) finds these from the source as well, with `c`, `w{c}`,
    `p{}` and `r` columns too.
  - Any other column of numbers - no negative value, and all whole
    numbers or all decimals - is centred: `C` (or `c`). Zero is not
    negative.
  - The heading over an `N` column is centred:
    `\multicolumn{1}{c}{$y$}` in a `NiceTabular`; in a `tabular` it repeats
    the rules, `\multicolumn{1}{|c|}{$x$}` over the first column and
    `\multicolumn{1}{c|}{$y$}` over the others.
  - A Power column of expressions such as $2^{-3}$ stays centred; its
    Value column follows the two rules above. Word columns are left as
    they are.
- **The x and y columns are the same width**, and so are the first- and
  second-difference columns. The width comes from the widest value in
  EITHER column: `\setvaluecol{$-18$}` (inside the table's group, with that
  table's widest value) sets `\valuecol` to it plus 0.5 cm, and `C` and `N`
  are both `\valuecol` wide. A heading wider than every value (`$h$ (m)`)
  counts as the widest. A column students write in may be set wider for
  room (`\setlength{\valuecol}{1.6cm}`), but the x and y columns still
  share it.
- **Every value is centred in a row of one pitch.** The gap above the first
  value (below the heading rule) and below the last (above the bottom rule)
  is HALF the distance between neighbouring values: if values are 20 pt
  apart, the first sits 10 pt below the heading rule and the last 10 pt
  above the bottom rule. `C` and `N` put a strut of equal height and depth
  about the middle of a digit in every cell (`\rowstrut{\valuepitch}`,
  1.5em), so every row is one pitch with its value in the middle. A
  **tall row** with room to write - a skeleton difference table - takes a
  taller pitch for the whole table, `\renewcommand{\valuepitch}{3em}`
  inside its group (pattern D), never a large `\arraystretch`, which sets
  each value low in its row (TeX's own strut puts the line 70% of the way
  down). Measured at 600 dpi, pitch 16.76 pt: first value 8.1-8.2 pt below
  the heading rule, last 8.5-8.6 pt above the bottom rule, against 8.38;
  with `\arraystretch` 2.0 the same values sat 15.6 and 11.9 pt from the
  rules against 13.7.
- **Which way a table runs.** A table of values may be horizontal - two
  rows, $x$ across the top and $y$ below - wherever students are NOT asked
  to compute finite differences from it. **Any table used for finite
  differences is vertical** ($x$ and $y$ as columns), so the differences
  can sit beside the rows they come from (section 10). Whichever way the
  question copy's table runs, the answer key's runs the same way
  (section 3).
- **Decimals**: in a column that mixes whole numbers and decimals, write
  every value to the same places - 31.0 beside 18.5, 0.0 beside 0.5, 1.00
  beside 0.80 - and make it an `N` column. Never a bare whole number and
  never an invisible `\phantom{.5}`. A column of whole numbers gets no
  decimals. The padded zeros exist only to match the other values in that
  column: **running text never pads** - a sentence beside a table that
  reads 0.80 says 0.8 m, and 9 s, not 9.0 s.
- **Tables side by side** (pattern C: three fill-in tables across a
  warmup, a scaffold beside two tables, a), b), c) of one question) share
  a top edge and, where they list the same x values, the same row height,
  so rows line up across the page: each in a `[t]` minipage that starts
  with `\vspace{0pt}`, `[t]` on the table, one `\valuepitch` for the
  row, and `\headstrut` in every heading row (inside the `\multicolumn`
  where the heading cell is one), so a one-line heading is as tall as a
  two-line `\Block{}{First\\differences}`.
- **Look at every table at 80 dpi and at 600 dpi.** At 80 dpi (section
  8's pages) the top edge of a shaded heading must be there - that is
  where a fill covering a rule shows, and 600 dpi hides it. At 600 dpi,
  render the page holding the table and look at its edges up close: every
  outer rule one continuous line, no notch where a row's rule meets a side
  rule.

  ```bash
  pdftoppm -png -r 600 -f 2 -l 2 "Name.pdf" /tmp/handout-check/table-page-2
  ```

## 10. Finite-difference scaffold

Whenever first or second differences come up on a given day, the **first**
table of that day carries a scaffold figure; later tables that day are
plain. `patterns/finite_differences.tex` beside this file is a complete
example to copy and change the numbers in (it needs nothing but LaTeX);
`patterns/finite_differences.py` writes the same picture for any table
when Python is available. Run it, never import it - from the working
folder, where this skill is at `.claude/skills/plantoir-handouts` (the same
files are at `.agents/skills/plantoir-handouts`):

```bash
python3 .claude/skills/plantoir-handouts/patterns/finite_differences.py --x -2 -1 0 1 2 --y 1 -2 -3 -2 1
```

It prints a `tikzpicture` that uses the handout's own `\qa` switch, so one
source makes both copies. The figure:

- The x, y table on the left, vertical (as every table used for finite
  differences is), bordered and aligned as section 9 says, its x and y
  columns one width and each value centred in its row. The two columns of
  differences are one width too, so their lines sit at the same offset
  in each.
- Between consecutive rows, a curved arrow that **starts at the lower
  value and points up** to the one above, labelled with the whole
  subtraction, **lower minus upper**, negatives in parentheses:
  `1 - (-2) = 3`. The lines of a column line up on their equals signs.
- A second column of arrows and subtractions for second differences, such
  as `2 - (-2) = 4`.
- The headings "First differences" and "Second differences" over the
  columns, and under the figure a small grey caption: "Each difference is
  the lower value minus the one above it."
- **The student copy**, where students compute the differences: the first
  **two** first differences worked and the first second difference worked,
  so every value a worked line uses is already on the sheet; the rest are
  short blank rules that stop clear of the next column's arrows. The
  answer key has every line. Where the y values themselves are what
  students compute, nothing is worked (`--nothing-worked`).
- The first time differences appear in a unit (a warmup that only uses
  first differences), the first-difference column only (`--columns 1`).
- **Never on a quiz, a test or a practice test.**

The same figure goes on a page as a ` ```tikz ` fence:
`plantoir-math-graphs` section 4E, or `--page --alt "..."` to print one.

## 11. Task cards

These rules hold whenever a teacher asks for task cards. How the cards are
used in class (alone, in pairs, in groups, at desks or at whiteboards) is
the teacher's (section 13). The rules for cards done at whiteboards with
four empty grids each are part of the template at the end of section 13.

**Start from `starters/Task Cards.tex`.** One source makes two PDFs:

- `Name.pdf`, for students: two cards across and three down, each in a
  rounded grey frame to cut along. A page of fronts is followed by the page of
  their backs, and each answer is on the back of its own card. Tell the teacher
  to print it double-sided, flipping on the long edge.
- `Name - Answers.pdf`, the teacher set: single-sided, each card with its
  answer in red and a grey note under it. The note says what to listen for, a
  question for a group that is stuck, and a question for a group that is fast.

Each card is written once:
`\definecard{key}{label}{face}{answer}{note to the teacher}`. Then place
it by its key:

- `\cardsheet{1}{2}{3}{4}{5}{6}` is a sheet of six cards, its backs
  included. Write `none` for an empty place.
- `\widesheet{1}{2}{3}{4}{5}` starts with one card as wide as the page, for a
  picture or for three short steps.
- `\teacherpage{what these cards are for}{1}{2}` is a page of the teacher set,
  and `\teacherwide{...}{1}` is one with a wide card.

**Never place a back by hand.** The sheets set the backs in mirrored order, so
that each answer lands behind its card. Print the first sheet and check one card
before printing a class set. A sheet is always two pages. The title of the cards is
one line: a title too long for it stops the page with the amount to cut. So does
anything that makes a sheet run on to a third page.

A card that holds too much stops the page with "too tall for its card". Cut
words, or make it a wide card; never shrink the type.

Playing cards are ready to use: `\suit{h}` prints a suit (`h`, `s`, `d` or `c`)
in a sentence, and `\playingcard{0}{7}{h}`, inside a `tikzpicture`, draws a card.

`patterns/planning_grid.tex` is a planning sheet to go with cards: a grid with
numbered rows and columns over a table to fill in, two copies to a letter sheet
with a cut line between them. Set `\gridrows` and `\gridcolumns`, up to 12 and 32:
the squares shrink to fit, and a half that is too full stops the page. Students plan a picture, a map or any layout on it
before they write or build it.

- A table on a card has a full border, as every table does (section 9).
- Where a card's graph compares width or steepness, it is printed with the
  same unit length on both axes (`x=0.42cm, y=0.42cm` on the `axis`, as the
  starter's graph does), so a narrower parabola looks narrower.
- How the cards are written (one ask each, core before extension) is in
  section 13.
- A page that discusses the cards repeats each card's wording word for
  word.

## 12. Graphs: how far the line goes, and arrowheads

Decide it per graph, by one question: **does the relation have a
context?**

- **An abstract relation** - no context: $y = -x^2 + 6x - 5$, a line such
  as $y = 2x - 1$, a parent parabola. The relation goes on past the points
  that were plotted, so the graph does too: it is drawn **to the edge of
  the grid, with an arrowhead at each end**. The plotted points stay on it.
  In `pgfplots`, `<->, >=latex` on the `\addplot` and a `domain` that ends
  where the curve meets the edge of the grid - here a grid from $x = -1$ to
  7 and $y = -6$ to 5:

  ```latex
  % \begin{axis}[gridgraph, xmin=-1, xmax=7, ymin=-6, ymax=5]
  \addplot[thick, <->, >=latex, domain=-0.16:6.16, samples=50] {-x^2 + 6*x - 5};
  \addplot[only marks, mark=*] coordinates {(1,0) (2,3) (3,4) (4,3) (5,0)};
  ```

  Find each end by solving the relation against **every** edge of the
  grid - left, right, top and bottom - and stop the domain, on each side,
  at the FIRST edge the curve crosses, so both arrowheads stay inside. On
  the grid above, this parabola meets the bottom edge $y = -6$ at
  $x = 3 \pm \sqrt{10}$, about -0.16 and 6.16, both inside $-1$ to 7, so
  the bottom edge comes first on both sides. On a grid from -6 to 6 both
  ways it reaches the right edge $x = 6$ (at $y = -5$) before the bottom,
  so the domain ends at 6 there: `-0.16:6.16` on that grid draws only the
  left arrowhead (measured). A line likewise: on a grid from -6 to 6,
  $y = 2x - 1$ leaves through the bottom and top at $x = -2.5$ and 3.5.
  **Do not let the domain run past the edge**: the axis clips the curve there and the
  arrowheads are cut off with it (measured: `domain=-1:7` above draws no
  arrowheads at all). Stopping a little short of the edge is fine; past
  it is not.
- **A relation that models a context** - a bridge arch, a ball in flight,
  supply and demand, a cost that starts at zero items. The situation gives
  the graph its end points (the two points where the arch meets the ground,
  the ball leaving the hand
  and landing, zero and the most that can be bought), so the graph **stops
  at those end points, with no arrowheads**:

  ```latex
  \addplot[thick, domain=0:40, samples=50] {-0.05*(x - 20)^2 + 20};   % the arch, from one end to the other
  ```

  Mark an end point with a dot where it matters (`\addplot[only marks,
  mark=*] coordinates {(0,0) (40,0)};`).

**Every axis has an arrowhead at both ends**, x and y, on a grid and on a
rough sketch:

- In `pgfplots`, `axis line style={latex-latex}`; the starters' `gridgraph`
  style has it. `axis lines=middle` with no arrow setting, or
  `axis line style={-latex}`, draws one arrowhead only.
- In plain TikZ, `\draw[<->, >=latex]` for each axis.
- **Every curve of an abstract relation has its two arrowheads however small
  the picture is**, a tiny parabola in a table cell included.
- A sketch that labels a vertex with its coordinates shows both axes, with
  the y-axis on the correct side of the vertex. A sketch with only an x-axis
  is acceptable only where no coordinates are shown.
- A graph that models a context and starts at the origin is the one case
  with no settled rule: ask the teacher how its axes should end. The
  starters' `contextgraph` draws an arrowhead at the far end of each.

The same rules hold on a page of the class website: `plantoir-math-graphs`
section 4 says how. Whatever the graph, the answer key draws it on the
same grid the question copy gives (section 3).

**How a graph looks** (the starters' `gridgraph` and `contextgraph`
styles carry it): tick labels on a layer above the curves, on a white
patch, so no curve runs through a digit; axes that run 0.25 cm past the
grid at both ends, so an arrowhead at the edge is clear of the axis arrow;
a grid unit of at least 0.35 cm, the same on both axes where a graph
compares steepness; a tick label left out where an arrowhead ends on it
(`yticklabels={$-6$,$-4$,$-2$,,$2$,$4$,}`); several relations on one grid
in `lineA` to `lineD` with an `answerlegend`, whose keys show no
arrowheads; a vertical line drawn with `\draw`, since it is not a
function of $x$. A graph with a context uses `contextgraph`: axes from
zero at the bottom left, each labelled with what it measures and its
units. `patterns/graphs.tex` shows each of these, compiled, with the
working for every domain in a comment above it. The checker (section 8)
finds a relation with arrowheads whose ends stop short of the grid's edge
or run past it, and a context graph with arrowheads.

## 13. Lesson materials: warmups, task cards, summaries, exercises

A teacher may ask for a warmup, task cards (and a Discussion page that
mirrors them), a summary, an exercise, or any mix of these. Make what they
ask for. When you make one of these, the rules below hold, and each one
applies only when the lesson has the thing it names. How the lesson is RUN
(the shape of a warmup, whether there are task cards at all, whether
students work in groups and where, whether an exercise has hints, what the
homework is) belongs to the teacher.

### Whose way of teaching

1. **The course's How I Teach page comes first.** If
   `courses/<CODE>/How I Teach.md` exists, read it before writing any
   lesson material (with Plantoir's tools connected, `read_how_i_teach`
   reads it). Where it says how this teacher runs a warmup, groups, hints
   or homework, do it their way.
2. **Otherwise, do what the teacher asks.** Do not bring a lesson structure
   of your own, and do not use the template at the end of this section
   unasked.
3. **The template is offered, never applied.** The template is the one
   at the end of this section. Offer it, in one or two sentences, only to
   a teacher who has shown an interest in both things it bridges:
   lessons built from students' own thinking (constructivist practice,
   Thinking Classrooms, vertical whiteboards, random groups), AND the
   reality of a school where students often miss class (sports and team
   travel, weather days, illness, field trips and other school
   activities). One without the other is not enough. The interest may be
   in what they ask, in what they say about their students, or on their
   How I Teach page. Say it is one teacher's template, use it only after
   they say yes, and only where their How I Teach page does not say
   otherwise. If they say no, do not offer it again in this conversation.
   If you cannot tell whether they have shown that interest, do not offer
   it. Nothing in the template is a rule for anyone else.

### Task cards

When a lesson uses task cards, every card serves the idea the teacher wants
students to reach. One ask per card: a card never holds four or
five parts, and a short "check it" line is the most it may add. Core cards
come first, then extension cards, marked as extensions. Section 11 has the
rules for graphs and tables on cards.

- **When a card asks students to search, it shows what the search must
  satisfy.** Where students could stop at the first pair that multiplies
  correctly, print that attempt as an imagined student's, to be tested
  ("Would the whole area be right with Delia's numbers?"). The next card
  asks the same thing without help, with numbers whose most tempting pair
  fails.
- **Choose numbers that make students decide**: with $10x^2$ and $30x$, the
  greatest common factor is not the only common factor.
- **A hint on a card is labelled "HINT:"**, in bold, and comes after the
  questions. It never gives the key idea away.
- **A card may print a small empty table for students to copy**: its
  headings, the first row done if that helps, empty rows, and "Add
  rows until you find a pair of integers that fits." Print a few rows,
  never the exact number of rows the answer needs. Nobody writes on a card.
- **A notation or a layout is taught directly** (the cross method, for
  example), never worked out backwards from a finished example. Explain each
  trial in a paragraph of its own, and keep one question that ties the
  layout to an earlier idea.
- **Where an answer ties one figure to another, the picture shows the
  link**: the two drawn side by side with matching marks, not only
  described in words.
- **Partly fill the first part** of a layout students have not met. Two
  short parts may sit side by side, so a question stays whole on its page.
  A shape drawn inside another is clipped to it.
- **A new idea is met on a graph first**, then in a table, then in algebra
  alone. Students can see where $y = 0$ by looking at a graph before they can
  find it in a table.
- **A "Which one fits?" card asks students to show that their choice is
  correct**, not only to rule out the others. Reasons against the wrong
  choices go in the teacher's prompt for fast groups.

An answer to a card:

- **gives the reason first**, in plain words, without a term that a later
  card introduces, and then the result in a full statement: "The equation of
  the axis of symmetry is $x = 3$", never "The axis is $x = 3$";
- **answers the question as printed.** When the answer shows a check, the card
  asks for that check and gives what students need to do it, such as a second
  point that really tests the equation. The mirror image of the point used to
  find $a$ always passes, so it tests nothing;
- **stays inside the card's own situation.** Where a step would come from
  nowhere, such as a comparison with an equation the card never mentions, the
  card carries a hint toward it;
- **uses no word that was never introduced.** Say "the two points where the
  arch meets the ground", never its "feet", which beside a measurement also
  reads as a unit. A term keeps one meaning throughout: a zero is an x-value,
  never a point, and the coefficient $a$ is "$a$" or "the $a$ value";
- **may draw the case beside a near miss, at one scale**, where a name comes
  from a shape: the area of a perfect square trinomial is a square, and its
  neighbour's is not. Each result sits under its own drawing.

### Warmup

When a lesson has a warmup, its last question may lead to the day's cards:
expand four products, then ask how the constant term and the coefficient of
the first degree term are linked to the constant terms of the binomials.
No number on a warmup repeats a card's question that day; check the earlier
days too before choosing numbers.

- **Room comes before page count.** A warmup may take two pages to give
  students room to work. Below a scaffold, leave extra space for more
  attempts instead of making the scaffold larger.
- **A type of question that comes back looks the same each day**: the size,
  spacing and labels of the earlier day's sheet.
- **The key's pages match the question copy's** (section 3, `\answerroom`).

### Summary

When a lesson has a summary, it states what the lesson built (its core
cards, when it has them): accurately, completely, and nothing the lesson
did not reach. Where a picture explains better than algebra, use the
picture: for example, why the steps of $y = x^2$ go 1, 3, 5, shown as a
staircase on the graph beside squares that grow by L-shaped layers. Never
write "(Card 5)" or any other card number in a summary.

- **A summary is short.** Each idea is said once, in a sentence or two, with
  one worked example; a second only when it shows what the first cannot.
  Neighbouring cards share a section, never a section for each card. An answer
  has one check, by one method. To make it fit, cut content; never shrink the
  type, the spacing or the drawings.
- **Aim for two pages, or four.** Printed on both sides, three pages leave a
  blank back, so a third page may as well become four. Three is accepted,
  never aimed for.
- **No large blank spaces; a section may run over a page.** Only the last page
  may end with open space. The faults are a heading alone at the foot of a
  page, a stray sentence or two or a table alone at the top of the next, and a
  conclusion parted from the drawings it is drawn from. Put `\roomfor{9\baselineskip}`
  before each heading (the starters' form of `\needspace`), and no
  `\newpage`.
- **A graph keeps its table of values whenever the table fits**, because
  students should see a relation in more than one form. Never cut a table to
  save room. Two relations fit side by side on letter paper with a narrow
  table to the left of each graph. Tint the zeros and the vertex the same way
  in the table and on the graph (section 16).
- **Vary the numbers.** Do not use one coefficient for every example of a
  kind. Where a summary repeats a comparison from a card, it uses a different
  pair, so students do not think the card's was a special case.
- **A sentence beside a drawing names what it speaks of**: "Both terms are
  squares", not "Both are squares".

### Exercise

Unless the teacher asks for something else (a review across several
lessons, say), an exercise stays on the topic of the lesson it belongs to
and needs nothing from a later lesson.

- **An exercise is sized by its work, never by its pages.** This holds for a
  practice set, homework or an opportunity to learn. What counts is how
  much work is on it and how difficult the work is, not how the layout
  falls.
- When you plan one, or brief another agent to write one, give no page
  target. Say how much routine practice of the day's idea is wanted, and
  that the questions then climb to demanding ones (application, thinking
  and inquiry, communication), all following from that day's lesson.
- When you tell the teacher about one, describe its questions, their kinds
  and their difficulty, not its number of pages.
- Graphs, tables and writing room add pages without adding work. A sheet
  that gains a page for them is fine; say that it grew.
- A page limit belongs only where the page itself is the point: a poster, a
  test with a time limit.
- A single skill question (a simple expanding or factoring item) may match
  a textbook's; never copy a whole run of questions.

### Hints

Whether an exercise has hints is the teacher's choice. When it has them:

- **A hint never gives the answer.** How much more a hint gives (a first
  step, a reminder of a method, a pointer to a worked example) is the
  teacher's; follow their How I Teach page or ask. A hint that names
  something names it the way the student sees it (a worked example by its
  title, a page by its title), never by an internal label such as a day
  number.
- When the teacher wants the hints on paper, they come as
  `Name - Hints.pdf` beside `Name.pdf` and `Name - Answers.pdf`, from the
  same source (section 3, `\hint`).
- Hints are reviewed like answers (section 7): the separate reviewer
  re-solves each question, checks each hint for anything that gives the
  answer away, and checks that the idea it points at was taught. A
  rewrite that would itself give the answer away is softened. Nothing can
  check this from the files (the checker says so), so this review is the
  only check a hint gets.

### A suggestion: hints first, then the answers

Offer this, once, in one or two sentences, to a teacher making an exercise
whose questions each have one right answer, where handing out the answers
with the exercise gives the questions away. It is one teacher's way of
working, a starting point to take or leave; the teacher decides topic by
topic, and other topics keep their answers from the start.

- **The idea.** The homework goes out with HINTS. At the start of the next
  class the teacher checks that it was done; then the answers replace the
  hints.
- **What a hint is here.** It never gives the answer away, not even
  through a pointed first step. It points back to that day's key ideas, in
  the words the lesson itself used (a worked example by its title, a
  summary by its title). Where the teacher uses hints at all, offer a hints
  sheet for every exercise as the default.
- **On paper**: one source, three outputs, `Name.pdf`, `Name - Hints.pdf`
  and `Name - Answers.pdf` (section 3), and the two joined files
  `Name - with Hints.pdf` and `Name - with Answers.pdf`. Adding hints
  changes nothing in the question copy or the key.
- **On the class website** (with `plantoir-page-authoring` and
  `plantoir-printing`), for an exercise page titled, say, "Practice":
  1. The page students see first folds a hint under each question, where
     an answers page folds an answer (`> [!hint]- Hint`). Its opening says
     to try each question before opening its hint, and that the answers
     come at the start of next class. Its `printPdf` (and any link to the
     PDF) is `Name - with Hints.pdf`.
  2. At the same time, make a second copy named "Practice - Answers" (its
     file name and its `title`), the same page with folded answers, and
     make sure it is UNPUBLISHED in every section. **A copy of a published
     shared page still carries its `publishForSection1: true`,
     `publishForSection2: true` (one line per section) from the page it was
     copied from, and a section's own line wins over `publish:`**, so a
     `publish: false` added beside them hides nothing (measured: the build
     publishes such a copy to every section). Use `unpublish_pages` on the
     copy for every section; or, without Plantoir's tools, set EVERY
     `publishForSection<N>` line on the copy to `false`, for every section
     the course has, and remove any `publish: true`. Then confirm it before
     you tell the teacher the page is hidden: `plan_unpublish_pages` on the
     copy, for each section, must say it is already not published (without
     the tools, preview each section and search for its title). Do not
     give the copy a `printPdf` yet. A page hidden this way is dropped by
     the build before it writes anything, so its text is on no page, in no
     search and in no link of the site, and a file only it uses is not on
     the site either; but a file in `Media` goes on the site as soon as ANY
     page students can see links to it. So **`Name - with Answers.pdf` stays in the handouts folder,
     outside the course, for the whole hints period**: copying it into
     `Media` is a step of the swap, below. Only `Name - with Hints.pdf`
     goes into `Media` now.
- **The swap**, when the teacher asks for it. An exercise page is shared
  by every section of the course, so renaming it changes what EVERY
  section's link opens, at the same moment. Say so plainly, and swap
  ONCE, after the LAST section has had its homework checked. A section
  that is ready sooner gets the answers on paper, or as the answers PDF
  handed out in class. Back up the course first (`back_up_course`). Show
  the teacher the whole plan and wait for their yes before changing
  anything; say plainly that the answers page TAKES the plain title, so
  the exercise keeps its address and every class page that links to it
  opens the answers with no link changed (naming the page by its old
  title makes it read as if a new address were being made). The answers
  page's Print button will hand out a file that holds answers, so the
  plan says that students who press Print will get the answers (section
  2's alert): that is the point of the swap, and it is still said. Then,
  in this order:
  1. unpublish "Practice" for every section (`plan_unpublish_pages`, then
     `unpublish_pages`; by hand, EVERY `publishForSection<N>` line set to
     `false`, as in step 2 above, and confirmed the same way);
  2. rename "Practice" to "Practice - Hints": its file name and its
     `title`;
  3. rename "Practice - Answers" to "Practice": its file name and its
     `title`;
  4. copy `Name - with Answers.pdf` into the course's `Media` folder and
     set the answers page's `printPdf` (and any link to the PDF) to it;
     take `Name - with Hints.pdf` out of `Media` (it stays in the handouts
     folder) and clear the `printPdf` of "Practice - Hints", which is no
     longer on the site;
  5. publish "Practice" for every section (`plan_publish_pages`, then
     `publish_pages`; by hand, every `publishForSection<N>` line set to
     `true`);
  6. preview the course again, and say what changed. Never deploy on the
     teacher's behalf; deploying is theirs.
  Plantoir has no tool that renames a page, so steps 2 and 3 are file
  edits you make yourself, and `undo_last_change` does not undo them: the
  backup does. Touch only the exercise page and its copy, never a warmup,
  discussion, summary or class page. A unit plan's page that lists a
  day's files lists Worksheet, Hints and Answers.

### When the length is not given, go shorter

When the teacher has not said how long a piece should be, drop what is not
essential rather than fill the class. (An exercise is sized by its work, as
"Exercise" above says.)

### The offered template

**The template is called "Lessons students can catch up on".** It is one
teacher's template: how one teacher brings constructivist, Thinking
Classrooms practice into a school where students are often away. Offer it as that, as "Whose way of teaching"
says, and never as Plantoir's rule. A teacher who asks for it by its name
has said yes.

- **Warmup.** Two or three short questions students answer at their desks.
  They touch ideas from the class before; the last one is a small lead-in
  to today's idea, like a movie trailer: it asks, and it never teaches or
  names the new idea. No "recap" or "preview" labels, no bold run-in labels
  on the questions, and never a full recap of the last class.
- **One big idea per class.** The day's task cards are a progression of
  small steps that lead groups to it, and the summary states what the core
  cards built.
- **Task cards** are done in groups of three or four, chosen visibly at
  random, at vertical whiteboards with four empty Cartesian-plane templates
  each. One set of groups for the whole class, never re-grouped part way
  through.
- **Each graph on its own grid.** A card never says "on the same axes",
  "on the same grid" or "on one grid": every relation it asks students to
  plot or sketch goes on its own grid, and comparing is side by side ("put
  it beside your graph of $y = x^2$ and compare"). A card set asks a group
  for **at most four graphs in total**, counting the sketch prompts for a
  group that finishes early.
- **The exercise follows from that day's cards and summary.**
- **Every exercise has hints**, on the page and on paper (`Name.pdf`,
  `Name - Hints.pdf` and `Name - Answers.pdf`), so a student who missed the
  class can work through it alone. A hint here never gives a pointed first
  step: it points back to where the idea was built, a card from the same
  day by its number ("Look back at Card 4.") or an earlier day's summary by
  its title.
- **Finishing the exercise is the only homework.**

## 14. Wording and contexts

Write so that a student who is still learning English can follow.

- Around the terms the class was taught, use short sentences in the present
  tense, and name the thing rather than writing "it" or "this".
- Say what the student sees, then what to do: "The graph shows a parabola.
  Write its equation." Never "is given as a graph".
- No idioms ("use good form", "in plain sight", "for free", "convince them
  otherwise") and no hypotheticals ("If this graph showed ...").
- Choose contexts students anywhere can picture, and give each one a plain
  sentence saying what it is. When many of the class are learning English
  or come from many countries (ask, or read How I Teach), avoid a sport or
  pastime known in one region only, such as a winter sport.
- Contexts you invent never involve firearms or ammunition: a dice game, a
  race or a treasure hunt will do. A teacher's own material, and a course
  whose subject requires the topic, are the teacher's.
- **Use the exact mathematical words**: "the constant term of each
  binomial", "the coefficient of the first degree term", "two integers that
  multiply to 18 and add to 11", "the simplified expression". Never "the two
  numbers", "the number in the bracket" or "the answer". "Brackets" means
  only the symbols. A factor in front is "a constant factor in front".
- **A value is stated, never described by its sign.** Write "the constant
  terms of the binomials are $-3$ and $7$", never "the 3 is negative". In a
  sentence, a positive value has no plus sign in front: "The product, 18, is
  positive."
- **A convention is stated as a convention**, not as an instruction for one
  part: "By convention, the first term inside the brackets of a factored
  expression is positive."
- **No sentence that reads as a rule to memorise** where the working already
  shows the idea.
- **No "harder" or "easier" labels** on sets or questions. Write "Mixed
  practice", or name what the set holds.
- Use plain words, not a made-up name ("the products along the arms", never
  "arm products"), and keep the name the unit already uses for a figure
  ("area drawing").

## 15. How working is set out, in keys and solutions

These hold wherever working is shown: a worked example, an answer key,
solutions to a quiz or a test, and an answer on a page of the class website.

- **Working is always vertical, one step per line.** Never
  $5(x + 2) = 5x + 10$ along one line. A line that is itself an equation or
  a formula is the only exception.
- **An equals sign starts the first line of the working** written under the
  question's expression, even when there is only one line: $= 2x + 7$, never
  a bare $2x + 7$.
- **The equals sign hangs to the left.** When working sits directly under
  the question's own expression, every line starts at the same left edge as
  that expression, and the equals sign sticks out to the left of it. The
  starter's `\eqout` does it:

  ```latex
  $\begin{aligned}
    & 2(x + 3) - (x - 4) \\
    & \eqout 2x + 6 - x + 4 \\
    & \eqout x + 10
  \end{aligned}$
  ```

  Working with a left side of its own ($y = \ldots$) stays aligned on its
  equals signs.
- **Where a formula starts the work, state it first**: $A = lw$, then
  $= 5(x + 2)$, then $= 5x + 10$, each on its own line.
- **Show the substitution.** When an answer comes from putting values into a
  general form (the zeros into $y = a(x - r)(x - s)$, a vertex into vertex
  form, numbers into a formula), show the general form, then the values put
  in, with brackets round the negatives ($y = 2(x - 4)(x - (-1))$), then the
  result.
- **State the formula first for a solid too**, as the course's formula sheet
  writes it, and call the solid by its correct name.
- **Show a method's layout, never describe it in words**, even inside a
  table's cell. Each result sits under the drawing it belongs to.
- **Supporting notes look the same in every question**: the answer in the
  answer colour, the note small and grey under it. Never grey in one question
  and the answer colour in the next.
- **The part letters a), b), c) sit at the left** of their part, never
  centred above a drawing, a table or a grid.
- **Every mark that carries meaning is explained** in a short note where it
  appears: a dashed frame round the negative parts of an area drawing, for
  example.
- **A key with answers in sentences carries this note, word for word**:
  "Answers in sentence form are exemplars; your wording may vary so long as the meaning is equivalent."
- **A key adds no closing remark that only repeats its working.** Separate
  claims at the end of an answer each start on a line of their own.
- **Division notes on a factoring answer come after the answer**, set apart,
  in the grey of the instructions line (`why` in the starter).
- **An answer that lists trial pairs uses the table of pairs** (the two
  integers, their product, their sum), and it includes the pairs that fail
  for the reason the words give, such as positive pairs with the right
  product and the wrong sum.
- **The cross method**: an implied 1 is in red, the middle term is circled,
  and a failed trial has a line under it. In the trial that works, each row
  has a band of one colour behind it and its binomial has the matching tint,
  with no underlines. The entries of the right column share a left edge; two
  entries with the same number of digits and one minus sign are
  right-aligned instead, so the digits line up.

## 16. Colour that means something

Colour helps a student match a term to its part of a picture. It is never
the only thing that says so.

- **Three colours are reserved, and each means one thing.** They hold across
  all of a unit's cards, keys, summaries and pages, and nothing else uses
  them. Both starters, `Handout.tex` and `Quiz.tex`, define them:
  - pale blue (`squaredtint`, `#BED7F5`): the squared term and its part of
    an area drawing;
  - pale orange (`firsttint`, `#FFDDB2`): the first degree term and the
    parts that make it;
  - pale green (`constanttint`, `#DEF5D6`): the constant term and its part.

  The shade behind a table's heading row (`tablehead`, a fainter grey-blue)
  is not one of the three: it never marks a term.
- **Anything else that needs marking takes a tint with no other meaning**,
  the same one wherever that thing is shown: the rows of a table of values
  and the matching points on the graph (a ring round the point and a tinted
  label), or the two rows of a cross and the two binomials they give. Never
  mark a vertex or a zero in one of the three.
- **A term is tinted to match its part of the drawing** wherever a drawing
  sits beside the expression, in the question as well as in the answer. In a
  table of pairs, the row that fits is tinted the same way: the product in
  the constant term's colour, the integers and the sum in the first degree
  term's.
- **A negative term keeps its sign inside the tint**, as one piece. The
  starter's `\tint` does it: `\:\tint{firsttint}{-\:11x}`. A plus sign
  stays outside.
- **In the text, name a part by its colour**: "the blue region", "the orange
  parts", never "the part 20". Every part still carries its label, so a
  black and white copy can be followed.
- **Marks that tie two figures together are letters** (white, on dark
  circles), never colour alone.
- The three tints differ in lightness, so they can be told apart in
  greyscale; a tint you add should differ from its neighbours too.
- **A class page uses the sheets' blue.** The pale blue above marks the
  squared term and its part of a drawing on a page of the class website too:
  on the plain page, inside an answer box, and in light and dark appearance.
  Never give a page a lighter blue of its own. The orange and the green are
  the same on a page as well. On a page the letters on a tint stay dark in
  both appearances: `\color{black}` in maths, `text=black!80` in a diagram.
- **A tint must still show inside an answer box.** Any other tint, chosen for
  paper, is not automatically right for a page. Before you settle one for a
  page, check it against every background it will sit on: the plain page, and
  the inside of each callout the page uses (answer, tip, example), in the
  light theme and the dark theme. A pale tint needs a clear step away from the
  callout's background, not only from white. Then look at the built page with
  its folded callouts open.

## 17. A package for working alone

When a teacher asks for something a student can work through alone, for a day
they missed, make one PDF from the day's pieces, in this order: a cover
page, the warmup, the warmup's answers, the summary, the exercise, its
hints, its answers, then, if there is any, extra practice and its solutions.
Task cards are left out, because they need discussion.

The cover page has:

- a peach box: "Print in colour if you can";
- one paragraph saying that the summary takes the place of the discussion;
- a table of three columns, Step, Part and What to do, with no page numbers.

Join the pieces as section 3 says. The package holds answers, so before a
page's Print button hands it out, say so, as section 2 does.

## 18. Code on a printed page

Code on paper, in any course, is set as `patterns/code.tex` sets it: on a pale
yellow box, in the colours Xcode uses, so that it stands apart from the words
of the question. Swift and Python are shown there. Any other language Pygments
knows works the same way, by its name: `java`, `javascript`, `html`, `sql`, `c`.

Copy the whole block between "Coloured code" and "End of the coloured code" into
the preamble of a copy of `starters/Handout.tex`, `starters/Quiz.tex` or
`starters/Task Cards.tex`. Section 8 says how the page is then typeset.

- **A block of code** goes in `codebox`, with its language:

  ```latex
  \begin{codebox}{python}
  for name in names:
      print(name)
  \end{codebox}
  ```

- **All code is coloured, in a sentence and in a table too**: `\cd{let score = 4}`.
  Set the language once for the paper (`\renewcommand{\codelanguage}{python}`),
  or for one piece (`\cd[python]{...}`).
- **The options of a multiple-choice question are never coloured.** Their code is
  plain and black, with `\cdplain{...}`, so that no option stands out.
- **Inside `\cd` and `\cdplain`**, write `\{`, `\}`, `\%`, `\&` and `\#` for those
  signs, and `\\` for a backslash. Every other sign is typed as itself, an
  underscore too: `\cdplain{total_score}`.
- **An answer in the key is never coloured either.** It keeps the answer's own
  dark blue. A short one is `\cdplain{...}` where the answer goes
  (`\work{\cdplain{...}}` on a test). Lines of code are saved by name
  above the question, exactly as they are typed in an editor, and shown by that
  name in the key:

  ```latex
  \begin{saveanswer}{twice}
  func twice(number: Int) -> Int {
      return 2 * number
  }
  \end{saveanswer}
  \answerroom{3cm}{\answercode{twice}}
  ```

- **A blank inside code** goes between two `~` signs, with the name of its saved
  answer and its width: `while ~\codeblank{again}{3cm}~:`. Save the answer above
  the block, as `\begin{saveanswer}{again}`. Never type the answer itself in the
  block. The key writes the answer on the blank, and the students' copy has the
  blank alone. A blank can go in a comment, but not inside quotation
  marks: make the blank the whole string, and put the quotation marks in the saved
  answer. The
  page stops if a blank was not made, or if its answer is wider than it.
- **Code inside another macro** (`\qa`, `\answerroom`, a task card) is saved
  first and shown by its name: `\begin{savecode}{loop}{python}` above it, and
  `\showcode{loop}` inside. On a card, make it smaller:
  `\renewcommand{\codesize}{\fontsize{8pt}{10pt}\selectfont}`.
- **No line of code is wider than its box.** TeX says nothing when a line runs
  past the edge, so the block measures every line and stops the page with "A line
  of code is ... wider than its yellow box". Break the line where a programmer
  would, or give the box more room. Never make the type smaller so that a line
  fits, and never take the check out.
- **No block is longer than a page**, about 45 lines. Split a long program into
  two blocks, with a sentence between them; the page stops if you do not.
- **Run every program on the page** before you hand over, and copy what it prints
  into the key from what it really printed. Where you cannot run it, say so to the
  teacher.
- A test on code is printed in colour. Say so to the teacher.
