# Formulas and diagrams

Everything on this page is drawn natively by MkTeX and MkMermaid: no browser, no network.

## Formulas

Energy and mass are related by $E = mc^2$, and the roots of $ax^2 + bx + c = 0$ are $x = \frac{-b \pm \sqrt{b^2 - 4ac}}{2a}$.

$$
\int_{-\infty}^{\infty} e^{-x^2}\,dx = \sqrt{\pi}
$$

$$
\sum_{n=1}^{\infty} \frac{1}{n^2} = \frac{\pi^2}{6} \tag{1}
$$

$$
\begin{aligned}
\nabla \cdot \mathbf{E} &= \frac{\rho}{\varepsilon_0} \\
\nabla \times \mathbf{B} &= \mu_0 \mathbf{J} + \mu_0 \varepsilon_0 \frac{\partial \mathbf{E}}{\partial t}
\end{aligned}
$$

$$
A = \begin{pmatrix} \cos\theta & -\sin\theta \\ \sin\theta & \cos\theta \end{pmatrix},
\qquad
f(x) = \begin{cases} x^2 & x \ge 0 \\ -x & x < 0 \end{cases}
$$

$$
\left( \prod_{k=1}^{n} a_k \right)^{1/n} \le \frac{1}{n} \sum_{k=1}^{n} a_k
\qquad
\lim_{h \to 0} \frac{f(x+h) - f(x)}{h} = f'(x)
$$

## Diagrams

```mermaid
flowchart LR
    A[Write] --> B{Ready?}
    B -- yes --> C[Publish]
    B -- no --> A
    C --> D((Done))
```

```mermaid
sequenceDiagram
    participant U as User
    participant A as App
    U->>A: Open note
    A-->>U: Preview
    Note over U,A: Rendered offline
```

```mermaid
classDiagram
    class Note {
        +string Title
        +Save()
    }
    Note <|-- ProtectedNote
    Note "1" --> "*" Attachment
```

```mermaid
stateDiagram-v2
    [*] --> Draft
    Draft --> Saved : save
    Saved --> Locked : lock
    Locked --> Saved : unlock
    Saved --> [*]
```

```mermaid
erDiagram
    NOTE ||--o{ REVISION : keeps
    NOTE ||--o{ ATTACHMENT : embeds
```

```mermaid
gantt
    title Release
    dateFormat YYYY-MM-DD
    section Libraries
    MkTeX     :a1, 2026-10-01, 10d
    MkMermaid :a2, after a1, 12d
    section App
    Integration :after a2, 5d
```

```mermaid
pie title Time spent
    "Writing" : 55
    "Editing" : 30
    "Reading" : 15
```

```mermaid
journey
    title A writing session
    section Morning
      Draft: 4: Me
      Coffee: 5: Me
    section Afternoon
      Review: 3: Me, Editor
```

```mermaid
gitGraph
    commit
    branch feature
    commit id: "math"
    commit id: "diagrams"
    checkout main
    merge feature
    commit id: "release"
```

```mermaid
quadrantChart
    title Priorities
    x-axis Low effort --> High effort
    y-axis Low value --> High value
    Formulas: [0.7, 0.9]
    Themes: [0.2, 0.4]
```

```mermaid
requirementDiagram
    requirement Offline {
    id: 1
    text: render without network
    risk: low
    }
    element Preview {
    type: component
    }
    Preview - satisfies -> Offline
```

```mermaid
C4Context
    title Markdown MkII
    Person(user, "Writer", "Takes notes")
    System(app, "Markdown MkII", "Local note manager")
    Rel(user, app, "Writes in")
```

```mermaid
mindmap
  root((Notes))
    Formulas
      Inline
      Display
    Diagrams
      Flowchart
      Sequence
```

```mermaid
timeline
    title Project
    2025 : Idea
    2026 : MkTeX : MkMermaid
```

```mermaid
sankey-beta
Notes,Formulas,30
Notes,Diagrams,50
Diagrams,Export,20
```

```mermaid
xychart-beta
    title Notes per month
    x-axis [Jul, Aug, Sep, Oct]
    y-axis "Notes" 0 --> 50
    bar [12, 20, 31, 44]
    line [12, 20, 31, 44]
```

```mermaid
block-beta
columns 3
Editor Preview Export
space Archive space
```

```mermaid
packet-beta
title TCP header
0-15: "Source port"
16-31: "Destination port"
32-63: "Sequence number"
```

```mermaid
kanban
  Todo
    t1[Demo notes]
  Doing
    t2[Screenshots]
  Done
    t3[Libraries]
```

```mermaid
architecture-beta
    group app(cloud)[App]
    service ui(server)[Preview] in app
    service db(database)[Archive] in app
    ui:R --> L:db
```

```mermaid
radar-beta
  title Coverage
  axis Math, Flow, Charts, Export
  curve today{0.9, 0.8, 0.7, 0.9}
```

```mermaid
treemap-beta
    title Archive
    "Notes"
        "Work": 40
        "Personal": 25
    "Attachments": 35
```

```mermaid
zenuml
    title Save
    Editor->Archive.save() {
      Archive->Seal.update()
      return ok
    }
```

```plantuml
@startuml
Alice -> Bob : request
Bob --> Alice : response
@enduml
```

```dot
digraph G {
    parse -> layout -> render;
    layout -> export;
}
```
