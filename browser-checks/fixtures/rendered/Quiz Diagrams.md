---
title: Quiz Diagrams
---
The rendered check's drawings in a quiz (plantoir-quiz-diagrams-511). First each one with no quiz around it.

```tikz
% alt: A right triangle with its longest side named
\begin{document}
\begin{tikzpicture}
  \draw[thick] (0,0) -- (4,0) -- (4,3) -- cycle;
  \node at (1.4,1.9) {zebra};
\end{tikzpicture}
\end{document}
```

```tikz
% alt: A battery and a resistor in one loop
\usepackage{circuitikz}
\begin{document}
\begin{circuitikz}
  \draw (0,0) to[battery1] (0,3) to[R, l={giraffe}] (3,3) -- (3,0) -- (0,0);
\end{circuitikz}
\end{document}
```

```functionplot
---
bounds: [-5, 5, -5, 10]
alt: A line going up
---
y = 2x + 3.25
```

```plot
type: dotplot
title: Pets
xLabel: Pets at home
---
5, 6, 6, 7, 7, 10
```

```mermaid
graph LR
  A[Seed] --> B[Plant]
```

```mermaid
pie title What the students in our class like to read at home in the winter
  "Stories" : 6
  "Comics" : 4
```

> [!quiz] Which of these goes in the soil first?
>
> ```tikz
> % alt: A right triangle with its longest side named
> \begin{document}
> \begin{tikzpicture}
>   \draw[thick] (0,0) -- (4,0) -- (4,3) -- cycle;
>   \node at (1.4,1.9) {zebra};
> \end{tikzpicture}
> \end{document}
> ```
>
> ```tikz
> % alt: A battery and a resistor in one loop
> \usepackage{circuitikz}
> \begin{document}
> \begin{circuitikz}
>   \draw (0,0) to[battery1] (0,3) to[R, l={giraffe}] (3,3) -- (3,0) -- (0,0);
> \end{circuitikz}
> \end{document}
> ```
>
> ```functionplot
> ---
> bounds: [-5, 5, -5, 10]
> alt: A line going up
> ---
> y = 2x + 3.25
> ```
>
> ```plot
> type: dotplot
> title: Pets
> xLabel: Pets at home
> ---
> 5, 6, 6, 7, 7, 10
> ```
>
> ```mermaid
> graph LR
>   A[Seed] --> B[Plant]
> ```
>
> ```mermaid
> pie title What the students in our class like to read at home in the winter
>   "Stories" : 6
>   "Comics" : 4
> ```
>
> - [x] The seed
> - [ ] The plant

> [!quiz] Which one is the circuit?
> - [ ] Drawing 1
>
>   ```tikz
>   % alt: A right triangle with its longest side named
>   \begin{document}
>   \begin{tikzpicture}
>     \draw[thick] (0,0) -- (4,0) -- (4,3) -- cycle;
>     \node at (1.4,1.9) {zebra};
>   \end{tikzpicture}
>   \end{document}
>   ```
>
> - [x] Drawing 2
>
>   ```tikz
>   % alt: A battery and a resistor in one loop
>   \usepackage{circuitikz}
>   \begin{document}
>   \begin{circuitikz}
>     \draw (0,0) to[battery1] (0,3) to[R, l={giraffe}] (3,3) -- (3,0) -- (0,0);
>   \end{circuitikz}
>   \end{document}
>   ```
>
> - [ ] Drawing 3
>
>   ```functionplot
>   ---
>   bounds: [-5, 5, -5, 10]
>   alt: A line going up
>   ---
>   y = 2x + 3.25
>   ```
>
> - [ ] Drawing 4
>
>   ```plot
>   type: dotplot
>   title: Pets
>   xLabel: Pets at home
>   ---
>   5, 6, 6, 7, 7, 10
>   ```
>
> - [ ] Drawing 5
>
>   ```mermaid
>   graph LR
>     A[Seed] --> B[Plant]
>   ```
>
> - [ ] Drawing 6
>
>   ```mermaid
>   pie title What the students in our class like to read at home in the winter
>     "Stories" : 6
>     "Comics" : 4
>   ```

> [!quiz] How many sides has a triangle?
> - [x] Three
> - [ ] Four
>
> > [!explain]- Why
> > Here is each drawing again.
> >
> > ```tikz
> > % alt: A right triangle with its longest side named
> > \begin{document}
> > \begin{tikzpicture}
> >   \draw[thick] (0,0) -- (4,0) -- (4,3) -- cycle;
> >   \node at (1.4,1.9) {zebra};
> > \end{tikzpicture}
> > \end{document}
> > ```
> >
> > ```tikz
> > % alt: A battery and a resistor in one loop
> > \usepackage{circuitikz}
> > \begin{document}
> > \begin{circuitikz}
> >   \draw (0,0) to[battery1] (0,3) to[R, l={giraffe}] (3,3) -- (3,0) -- (0,0);
> > \end{circuitikz}
> > \end{document}
> > ```
> >
> > ```functionplot
> > ---
> > bounds: [-5, 5, -5, 10]
> > alt: A line going up
> > ---
> > y = 2x + 3.25
> > ```
> >
> > ```plot
> > type: dotplot
> > title: Pets
> > xLabel: Pets at home
> > ---
> > 5, 6, 6, 7, 7, 10
> > ```
> >
> > ```mermaid
> > graph LR
> >   A[Seed] --> B[Plant]
> > ```
> >
> > ```mermaid
> > pie title What the students in our class like to read at home in the winter
> >   "Stories" : 6
> >   "Comics" : 4
> > ```
