---
title: Plots
---
Every kind of statistical plot, one of each look (plantoir-rendered-check-1093).

```plot
type: histogram
title: Getting to school
xLabel: Minutes
yLabel: Students
interval: 10
---
12, 15, 15, 17, 18, 20, 22, 25, 28, 31, 52
```

```plot
type: boxplot
title: Ways to school
xLabel: Minutes
---
Bus: 12, 15, 15, 17, 18, 20, 22, 25, 28, 31, 52
Walking with a younger brother or sister: 4, 6, 7, 9, 10, 12, 12, 15, 18
```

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

```plot
type: residuals
title: What the line missed
xLabel: Hours of study
yLabel: Residual
---
1, 52
2, 58
3, 59
5, 68
7, 70
9, 83
```

```plot
type: dotplot
title: Friday’s quiz
xLabel: Quiz mark out of 10
---
5, 6, 6, 7, 7, 10
```

```plot
type: stemleaf
title: Minutes to school
unit: minutes
---
12, 15, 15, 17, 18, 20, 22, 25, 28, 31, 52
```

```plot
type: normal
title: Seedlings
xLabel: Height of a seedling (cm)
mean: 32
standard deviation: 10.2
shade: 24 to 38
```

```plot
type: histogram
title: Getting to school, a polygon
xLabel: Minutes
yLabel: Students
interval: 10
polygon: yes
---
12, 15, 15, 17, 18, 20, 22, 25, 28, 31, 52
```

```plot
type: bar
title: How we travel
yLabel: Students
---
Bus: 11
Walk: 9
Car: 5
```

```plot
type: bar
title: Two grades, side by side
yLabel: Students
bars: Bus, Walk, Car
---
Grade 9: 11, 9, 5
Grade 12: 6, 4, 10
```

```plot
type: bar
title: Two grades, stacked
yLabel: Percent
bars: Bus, Walk, Car
stacked: yes
---
Grade 9: 11, 9, 5
Grade 12: 6, 4, 10
```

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

```plot
type: bar
title: Two grades, six ways
yLabel: Students
bars: Bus, Walk, Car, Bike, Train, Skateboard
---
Grade 9: 11, 9, 5, 3, 6, 4
Grade 12: 6, 4, 10, 2, 5, 7
```

```plot
type: bar
title: Books borrowed
xLabel: Day of the week
yLabel: Books
---
Monday: 14
Tuesday: 9
Wednesday: 12
Thursday: 8
Friday: 17
```

Before the plot with a mistake (plantoir-before-mistake).

```plot
type: histogram
title: plantoir-mistake-title
interval: 10
---
12, plantoirfifteen, 17
```

After it (plantoir-after-mistake).
