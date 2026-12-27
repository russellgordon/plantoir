---
id: statistical-plots
checked: 2.0.0
covers:
- contracts/shared-rules.json
- scripts/plots.py
- scripts/plot_words.py
- support/agent_guidance/skills/plantoir-math-graphs/SKILL.md
keywords:
- statistical plot
- statistical plots
- statistics
- plot
- histogram
- box plot
- boxplot
- box and whisker
- scatter plot
- scatterplot
- line of best fit
- regression
- residuals
- dot plot
- stem and leaf
- bar chart
- bar graph
- frequency polygon
- normal curve
- bell curve
- probability histogram
- outlier
- quartiles
- CSV
- spreadsheet data
- plot not drawn
description: Put a histogram, a box plot or another statistical plot on a page. Type the data in a short block, or name a CSV file.
---
A page can show a statistical plot of data you type, or of data in a CSV file. You type a short block of text on the page. Plantoir does the counting and the arithmetic, and draws the plot. This page gives the form of the block, and an example of each way to type the data.

No setting turns this on. The block is all a page needs.

> [!note]
> The examples on this page stop before the block's last line. Remember the three backticks that close the block.

## Write the block

1. In Obsidian, start a block with three backticks and the word `plot`.
2. Type the settings, one to a line, each as a name, a colon and a value. Every plot needs a `type:` line.
3. Type a line of three dashes.
4. Type the data under the dashes.
5. End the block with a line of three backticks.

```text wrap
```plot
type: histogram
title: Getting to school
xLabel: Minutes
yLabel: Students
interval: 10
---
12, 15, 15, 17, 18, 20, 22, 25, 28, 31, 52
```

The plot is drawn when the website is made, and it is placed in the page as a picture. It takes the page's colours, in light or dark mode.

{{picture:statistical-plots-1}}
alt: A plot block as typed in Obsidian, beside the histogram it becomes on the class website.

## The kinds of plot

| Plot | On the `type:` line | The data to type |
|---|---|---|
| Histogram | `histogram` | Numbers, with commas between them |
| Frequency polygon | `histogram`, and a line `polygon: yes` | The same |
| Dot plot | `dotplot` | The same |
| Stem-and-leaf plot | `stemleaf` | The same, with no number below 0 |
| Box plots | `boxplot` | A line for each box: a name, a colon and its numbers |
| Scatter plot | `scatter` | A line for each point: the number across, a comma, the number up |
| Residual plot | `residuals` | The points of the scatter plot |
| Bar chart | `bar` | A line for each bar: a name, a colon and its number |
| Probability histogram | `probability` | A line for each value: the value, a colon and its probability |
| Normal curve | `normal` | None |

Write numbers in digits, with no unit and no per cent sign. Leave the comma out of a number in the thousands, as in `1200`. A probability can be a fraction, such as `1/4`.

## Settings for every plot

| Setting | What it is for |
|---|---|
| `title` | The words above the plot |
| `xLabel` | The words under the bottom axis |
| `yLabel` | The words beside the side axis |
| `data: hide` | Leaves out the numbers students can open under the plot |
| `alt` | Your own description, for students who use a screen reader |

## Histograms

`interval` is the width of each bar. Without it, Plantoir picks a round width. The bars start at multiples of the interval. A number on the edge between two bars goes in the bar that starts there.

## Box plots

A single box needs no name.

```text wrap
```plot
type: boxplot
title: Ways to school
xLabel: Minutes
---
Bus: 12, 15, 15, 17, 18, 20, 22, 25, 28, 31, 52
Walking: 4, 6, 7, 9, 10, 12, 12, 15, 18
```

When there is an odd count of numbers, the median is left out of both halves to find the quartiles. A number more than one and a half box widths outside the box is an outlier, and is drawn as a point of its own.

If your class draws the lines out to the lowest and highest numbers, add the line `outliers: no`.

## Scatter plots and residual plots

`line: best fit` draws the line of best fit. Its equation is not written on the page.

```text wrap
```plot
type: scatter
title: Study and marks
xLabel: Hours of study
yLabel: Mark
line: best fit
---
1, 52
2, 58
3, 59
5, 68
7, 70
9, 83
```

For a residual plot, type the same points with `type: residuals`. Plantoir works out the residuals.

## Stem-and-leaf plots

A key is drawn under the plot. To add a unit to it, type a line such as `unit: minutes`.

## Bar charts

For two groups or more, name the bars on a `bars:` line. Each line of data is then one group, with a number for each bar. A group can have up to six bars.

```text wrap
```plot
type: bar
title: How two grades travel
yLabel: Students
bars: Bus, Walk, Car
---
Grade 9: 11, 9, 5
Grade 12: 6, 4, 10
```

The bars of a group stand side by side. With the line `stacked: yes`, each group is one bar that reaches 100 per cent. Type the counts, and Plantoir works out the percentages.

## Probability histograms

```text wrap
```plot
type: probability
title: Heads in two flips
xLabel: Heads
yLabel: Probability
---
0: 1/4
1: 1/2
2: 1/4
```

## Normal curves

A normal curve needs a `mean:` line and a `standard deviation:` line. It has no data, so there are no dashes.

```text wrap
```plot
type: normal
title: Seedlings
xLabel: Height of a seedling (cm)
mean: 32
standard deviation: 10.2
shade: 24 to 38
```

`shade` can also be `below 24` or `above 38`. Without it, nothing is shaded.

## Use data from a CSV file

1. Save the data from your spreadsheet as a CSV file. The first row holds the names of the columns.
2. Put the file beside the page, or in the course's Media folder.
3. In the block, type a `file:` line with the file's name, in place of the dashes and the data.
4. On a line of its own, name the column to use, such as `column: Minutes`. Spell it as it is in the file. The table below gives the lines for each plot.

```text wrap
```plot
type: histogram
file: Commute Survey.csv
column: Minutes
xLabel: Minutes
yLabel: Students
interval: 10
```

| Plot | The lines that name columns |
|---|---|
| Histogram, dot plot, stem-and-leaf plot | `column` |
| Box plots | `column`, and `groupColumn` for a box for each word in that column |
| Scatter plot, residual plot | `xColumn` and `yColumn` |
| Bar chart | `column`, for a column of words to count, and `groupColumn` for a group for each word in that column |

A row with an empty cell in one of these columns is left out. A probability histogram and a normal curve cannot use a file.

Students can see the columns you name, in the numbers under the plot. Do not name a column that holds students' names. The file itself goes to the website only if a page students can see links to it.

## What students see

Under the plot is a line that says {{say:shared-rules#plotFences.dataLine.word}}. A student opens it to see the data you typed, or the columns you named. It never gives the median, the quartiles or the equation of the line. A normal curve has no such line.

If the numbers would answer your question, add the line `data: hide`.

On paper, the plot prints in black on white, without the numbers.

## If you leave the description out

A screen reader then says the kind of plot, its title and its labels. For most plots it adds how many numbers there are, and the lowest and the highest. For a bar chart it adds the names of the bars. For a normal curve it adds which part is shaded.

It never gives the median, the quartiles or the height of a bar. With `data: hide`, it leaves out the lowest and the highest numbers too, and says what is written along the axes.

## Check your work

Preview the section and look at the page. If a preview is already running, choose {{menu:rebuildPreview}}. A plot from a file is drawn again at the next preview or deploy after the file changes.

Plantoir does not draw a plot that has a mistake in its block. Students see this sentence in its place:

{{say:shared-rules#plotFences.errors.whatStudentsSee.words}}

The section's {{control:problemsTab}} tab names the page and the line, and says what to change. A misspelled setting is one reason. A word among the numbers is another. See [The Problems tab](page:problems).

## In Obsidian

Obsidian shows the block as text. No add-on draws it there.

A graph of a function such as `y = x^2` is a different kind of block. See [Diagrams and graphs](page:figures).
