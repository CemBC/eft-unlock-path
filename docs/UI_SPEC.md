# UI / UX Specification

## Item Browser

A compact four-cell grid button sits immediately to the left of the existing
category/search surface and is labelled `Browse all items`. It opens a dedicated
Items view without replacing or sharing query state with the main item search.

Ammo, Armor Plates, Wearable Armor, Helmets, Headphones, and Backpacks use
contained, horizontally scrollable comparison tables with sticky headers and no
pagination. Backpack Capacity is usable internal slots; External Size is the
persisted item width multiplied by height (occupied cells). All other categories
use responsive server-paginated cards. Food/Drink offers signed Energy/Hydration
sorting and detail values. Medical detail is subtype-aware and groups structured
effects by numeric sign without guessing gameplay value. Row/card activation
shows details; it does not navigate. `Open node graph` is shown only when the
existing acquisition model reports at least one method and returns to the normal
acquisition workspace with that item selected and the current game mode intact.
For card categories, the selected detail panel is rendered immediately after the
search/sort/filter controls and before the card grid. Its graph action is compact,
content-sized, and aligned to the start of the detail content.

## Core screen

The MVP may be one main application screen:

1. item search,
2. unlock-option selection,
3. quest dependency graph,
4. quest detail side panel.

Do not create many unrelated pages.

## Private Admin Console

`/admin` retains the existing single-operator login and manual sync controls.
Its Seasonal Quest Import section accepts exactly one EFT Wiki quest URL,
displays preview progress, quest counts and compact quest metadata, a complete
From/Type/To edge table, seed/questline identity, crawl duration, full source
URLs, expandable objectives/requirements/rewards, warnings/unresolved links,
and only then an explicit Import Questline action. Preview never imports
automatically.

Relationship type uses source terminology: ordinary links render `normal` and
`Other choices` renders `choice`. The Admin preview must not describe a choice
as failure. Multiple incoming seasonal relations remain reviewable source links;
the preview does not label them as an AND prerequisite group.

The public footer/navigation does not link to the console. `/admin` remains
directly routable and fully protected by the existing authentication/session
boundary; its absence from navigation is presentation only, not a security
control.

Feature Controls shows Seasonal Questline as `ACTIVE` or `INACTIVE`. Enable is
disabled until imported data exists; disabling hides the public entry without
deleting data. Import does not enable the flag.

When the persisted public flag is active, a compact Kord Breach artwork button
appears directly below the game-mode selector. Its visibility is not conditional
on `regular`, `pvp-season`, or `pve`. There is no separate Item acquisition
switch: acquisition is the default view, the artwork button opens the Seasonal
Questline, and selecting an item returns to acquisition while retaining normal
search/category controls. Changing item-data mode does not by itself close the
selected seasonal view.

The artwork keeps its source aspect ratio with contained, centered rendering;
it must not be stretched or cropped. Dark-workspace primary text uses a softer
light-green rather than pure white while retaining accessible contrast.

The DB-backed React Flow graph deduplicates quests, preserves branching and
convergence, labels alternative edges `CHOICE` with muted amber styling, supports
future labelled failure/self edges, and uses the same page-wheel/Shift-wheel
behavior and right-side detail experience. Saved admin positions take precedence
over automatic layout. Known traders and safely exact-matched item rewards use
existing Tarkov data images; unresolved traders and unmatched/non-item rewards
remain graceful text-only content. WikiManual quest links show the exact warning
`Wiki or this source may be outdated`.

The desktop graph gives `Shift + scroll to zoom` a deliberately prominent green
hint. Failure relations use centered top/bottom node-side handles so loops do not
compete with ordinary left/right graph flow. The seasonal detail panel presents
incoming/outgoing quests as arrowed related-quest rows without visible `Previous`
or `Next` headings, and its objective/requirement/reward count pills remain
high-contrast.

### Seasonal Questline Editor

The authenticated `/admin` console includes a Seasonal Questline Editor for the
current imported graph. It displays source versus manual relationships, stages
edge and drag changes until explicit save, supports Normal/Choice/Success/Failure types,
multiple incoming/outgoing relations and self-edges, and can reset relationships
or layout to imported/automatic state. An unresolved imported trader may be
mapped to an existing trader or reset. Public visibility remains controlled only
by Feature Controls. The editor writes overrides and never edits the imported
Wiki rows or makes the public graph editable.

## Game mode selector

The compact header selector exposes `PvP`, `Seasonal PvP`, and `PvE`, backed by
`regular`, `pvp-season`, and `pve`. Regular PvP is the default. Buttons use
`aria-pressed`, visible focus, and remain visible at narrow viewports. The UI
checks `/health/ready` for each mode; a mode is disabled and explicitly labelled
unavailable until its persisted dataset has completed a successful sync.

Changing mode immediately clears methods, graph, and quest detail state. If an
item is selected, resolve its Tarkov ID in the target mode; retain it with the
target mode's internal ID when present, otherwise show a concise unavailable
state. Previous-mode acquisition data must never remain visible during loading.

## Header information actions

Keep compact, independently accessible information and report actions beside the brand:

- `?` explains the source and general reliability model.
- a distinct layers icon explains that purchase prices and craft durations can vary
  with seasonal modifiers, trader loyalty, Hideout Management, and Crafting skill.
- a bug icon opens an issue-report dialog linking to the project's GitHub issue form.

All actions open modal dialogs with a close button, Escape and backdrop dismissal,
focus containment, and focus restoration to the trigger.

## Item search

Opening the empty main search keeps the existing All/category chip behavior.
Ammo, Ammo Box, and Armor use centralized stable-ID priorities, while Armor Plate
uses armor class/durability ordering. These four default previews contain at most
20 items and exclude items without a selected-mode acquisition method/path.
Missing or ineligible configured entries are skipped and filled deterministically;
typed search retains the existing flexible token-aware ranking. Other categories
and All retain their existing empty-query ordering.

Search result should show:

- item image,
- full item name,
- short name if useful,
- quest-gated trader unlock count (`questGatedUnlockCount` from item search).

Selecting an item loads its quest-gated unlock options.

## Multiple unlock options

If an item has more than one quest-gated offer, show a compact choice:

```text
Peacekeeper LL4 — unlocked by Quest X
Mechanic LL3 — unlocked by Quest Y
```

The graph corresponds to one selected unlock option.

## Graph

Preferred library:

- `@xyflow/react`

Graph direction:

```text
prerequisites -> unlock quest -> target item
```

A bottom-to-top visual flow is acceptable if it reads naturally.

### Quest node

Quest card should remain compact.

Suggested visible fields:

```text
Quest Name
Trader
Lv 25   • Trader Req
```

Do not print every reputation condition on the graph node.

### Target item node

The item is not a quest and should look visually different.

Suggested:

- item icon,
- item name,
- label such as `TARGET ITEM`.

When the selected base weapon is acquired through an assembled preset, the same
final node also shows `Receives assembled build`, the produced preset's distinct
name/image, and `Includes selected base weapon`. It must not relabel the preset
offer as a direct sale of the base item or add a decorative preset graph node.

### Unlock task

The final quest before the item should be visually marked as the unlock task.

## Requirement detail panel

Player-level and trader requirements should be visible in a right-side detail panel rather than forcing a complex graph axis in MVP.

### Interaction

Desktop:

- hover quest node -> temporary preview,
- click quest node -> pin/select detail.

Mobile/touch:

- click/tap -> select detail.

Clicking empty graph space may clear the pinned selection.

### Panel content

```text
Quest name
Trader

Requirements
- Player level >= N
- Peacekeeper reputation >= 0.30
- Peacekeeper loyalty level >= 2

Prerequisite quests
- Quest A
- Quest B

Wiki
- Open external wiki page
```

If a quest has no trader requirement, say so cleanly rather than showing an empty block.

## Player-level visualization

Future enhancement:

- horizontal player-level bands.

MVP decision:

- show minimum player level as node badge + detail panel,
- do not constrain graph layout to player-level bands yet.

Reason:

dependency topology is more important than player-level sorting, and same-level quests can still depend on each other.

## Graph layout

Backend sends graph topology and optional layout hints.
Frontend owns pixel positions.
`dependencyDepth` uses the longest prerequisite-path distance from the target
(target = 0, shared ancestors take the maximum), supporting stable DAG layering.

Layout must:

- minimize edge crossing where practical,
- keep the target unlock quest easy to identify,
- preserve shared prerequisites,
- fit view after load,
- support pan/zoom.

A later enhancement may add a dedicated DAG layout library if React Flow manual layout becomes insufficient.

## Visual style

Aim for:

- dark Tarkov-adjacent utility aesthetic,
- high contrast,
- minimal ornament,
- clear functional states.

Do not copy Tarkov.dev UI.
Do not use copyrighted game UI assets beyond permitted item imagery/data sources.

## Accessibility

- text labels for all icons,
- not color-only meaning,
- click alternative to hover,
- keyboard-accessible search,
- visible focus states.
