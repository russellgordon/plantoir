---
title: Every Diagram
---
One of each kind of diagram, to be printed from a dark page (plantoir-every-diagram-1261).

## Flowchart with words on its arrows

```mermaid
graph LR
    A["Read the problem"] --> B["Estimate first"]
    B --> D{"Reasonable?"}
    D -->|yes| E["Communicate it"]
    D -->|no| B
```

## Flowchart with a group and a coloured box

```mermaid
graph TD
    accTitle: Before class
    accDescr: Plan, gather, then teach
    subgraph G["Before class"]
    A["Plan"] --> B["Gather"]
    end
    B -- "then" --> C["Teach"]
    style C fill:#f9d5e5,stroke:#b03060
    classDef warm fill:#8b0000,color:#ffffff
    class A warm
```

## Pie

```mermaid
pie showData title How a class period is spent
    "Warm-up" : 10
    "New idea" : 25
    "Practice" : 40
    "Check-in" : 5
```

## Timeline

```mermaid
timeline
    title Models of the atom
    section Early
    1803 : Dalton
    1897 : Thomson : Plum pudding
    section Later
    1911 : Rutherford
    1913 : Bohr
```

## Timeline without sections

```mermaid
timeline
    1803 : Dalton
    1897 : Thomson
    1911 : Rutherford
    1913 : Bohr
    1926 : Schrodinger
    1932 : Chadwick
```

## Sequence

```mermaid
sequenceDiagram
    actor S as Student
    participant T as Teacher
    S->>T: Asks a question
    activate T
    T-->>S: Gives a hint
    deactivate T
    Note over S,T: Both think
    loop Every day
    S->>S: Practises
    end
    alt Ready
    S->>T: Hands it in
    else Not yet
    S->>T: Asks for time
    end
```

## Class

```mermaid
classDiagram
    Animal <|-- Duck : is a
    Animal "1" --> "many" Leg : has
    Animal : +int age
    Animal : +swim()
    class Duck{
      +String beak
      +quack()
    }
    note for Duck "Can fly"
```

## State

```mermaid
stateDiagram-v2
    [*] --> Draft
    Draft --> Review : hand in
    Review --> Draft : temperature above 28 °C
    Review --> [*] : accept
    state Review {
      Read --> Mark : slowly
    }
    note right of Draft : Take your time
```

## Entity-relationship

```mermaid
erDiagram
    STUDENT ||--o{ BOOK : borrows
    STUDENT {
      int number
      string grade
    }
    BOOK }o--|| SHELF : "sits on"
    BOOK {
      string title
    }
```

## Gantt

```mermaid
gantt
    title Unit plan
    dateFormat YYYY-MM-DD
    section First part
    Read the novel :a1, 2026-09-08, 10d
    Discuss :done, after a1, 5d
    section Second part
    Write an essay :active, 2026-09-20, 8d
    Hand in :crit, 2026-09-28, 2d
    Due :milestone, 2026-09-30, 0d
```

## Mind map

```mermaid
mindmap
  root((Energy))
    Kinetic
      Motion
      Heat
    Potential
      Height
      Springs
    Sources
      Wind
      Sun
```

## Journey

```mermaid
journey
    title A school day
    section Morning
      Arrive: 5: Me
      First class: 3: Me, Friend
    section Afternoon
      Lunch: 5: Friend
      Go home: 2: Me
```

## Git graph

```mermaid
gitGraph
    commit id: "start"
    branch idea
    commit id: "try"
    checkout main
    commit id: "fix" tag: "v1"
    merge idea
```

## Quadrant

```mermaid
quadrantChart
    title Effort and reward
    x-axis Low effort --> High effort
    y-axis Low reward --> High reward
    quadrant-1 Plan it
    quadrant-2 Do it now
    quadrant-3 Drop it
    quadrant-4 Think again
    Review notes: [0.3, 0.8]
    Rewrite notes: [0.8, 0.4]
```

## XY chart

```mermaid
xychart-beta
    title "Rain in a week"
    x-axis [Mon, Tue, Wed, Thu]
    y-axis "Millimetres" 0 --> 20
    bar [5, 12, 18, 3]
    line [5, 12, 18, 3]
```

## Sankey

```mermaid
sankey-beta

Sun,Plant,60
Sun,Ground,40
Plant,Animal,30
Plant,Soil,30
```

## Requirement

```mermaid
requirementDiagram
    requirement bridge {
    id: 1
    text: holds a load
    risk: high
    verifymethod: test
    }
    element model {
    type: straws
    }
    model - satisfies -> bridge
```

## C4

```mermaid
C4Context
    title A library
    Person(s, "Student", "Borrows books")
    System(l, "Library", "Lends books")
    Rel(s, l, "Uses")
```

## Block

```mermaid
block-beta
    columns 3
    a["One"] b["Two"] c["Three"]
    a-- "next" -->b
```

## Packet

```mermaid
packet-beta
    0-15: "Source"
    16-31: "Destination"
    32-63: "Number"
```

## Architecture

```mermaid
architecture-beta
    group api(cloud)[School]
    service db(database)[Marks] in api
    service server(server)[Office] in api
    db:L -- R:server
```
