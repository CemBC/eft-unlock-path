# Quest Graph Specification

## Quest semantic metadata update

Generalized quest nodes now expose typed `requirements` and objective
`presentation` in addition to their compatible raw fields. Positive player
levels remain meaningful; zero/non-positive values become null in the generalized
API. Global/dialogue gates are explicit unresolved metadata with null labels.
Weapon/mod/map/target references and source item grants do not add graph edges.
The existing builder, cycle skipping, longest-path depth and legacy graph remain
unchanged. See [QUEST_SEMANTICS_AUDIT.md](QUEST_SEMANTICS_AUDIT.md).

## Model

Quest prerequisites are represented as a directed graph.

Direction:

```text
prerequisite -> dependent quest
```

Example:

```text
A -> B
A -> C
B -> D
C -> D
```

Target quest: `D`

## Why this is not a linked list

A quest may require multiple earlier quests.
Multiple branches may share an ancestor.

Therefore the data structure is a DAG in normal game data.

The implementation must detect cycles caused by bad source data, produce an
internal diagnostic/log, and stop traversing the offending cycle edge.
A visited set alone cannot distinguish a cycle from a shared ancestor.

## Graph construction

Input:

- target unlock task ID.

Output:

- nodes,
- edges,
- graph metadata.

Pseudo-code:

```text
BuildGraph(target):
    state = map(default = Unvisited)
    nodes = map()
    edges = set()

    visit(task):
        if state[task.id] == Visited:
            return

        state[task.id] = Visiting
        nodes.add(task)

        for req in prerequisites(task):
            if state[req.requiredTaskId] == Visiting:
                logInternalCycleDiagnostic(task.id, req.requiredTaskId)
                continue
            edges.add(req.requiredTaskId -> task.id)
            visit(req.requiredTask)

        state[task.id] = Visited

    visit(target)
    computeLongestPathDepths(target, nodes, edges)
    return nodes + edges
```

An equivalent recursion-stack approach is acceptable. Encountering a `Visiting`
node identifies a cycle: log it internally and omit that edge from the returned
graph. Encountering a `Visited` node is normal shared-ancestor reuse: retain the
edge without traversing that node again. Process prerequisites in stable order
so cycle-edge omission is deterministic. Public requests must never recurse
infinitely; depth calculation operates on the retained acyclic graph.

## Required invariants

- Target quest always appears.
- Every emitted edge references emitted nodes.
- Shared ancestors are emitted once.
- Identical edges are emitted once.
- Actual cycle detection produces an internal diagnostic/log and skips cycle edges.
- Traversal is deterministic enough for stable tests.

## Node metadata

Each quest graph node should expose:

```text
id
name
trader
minPlayerLevel
traderRequirements[]
wikiUrl
dependencyDepth
isUnlockTask
```

Optional:

```text
faction
topologicalRank
```

## Edge metadata

Each edge should expose:

```text
fromTaskId
toTaskId
requiredStatuses[]
```

MVP edges have no `groupKey`. Add grouping only if Phase 0 fixtures prove it is
required; do not invent AND/OR semantics.

## Dependency depth

`dependencyDepth` is the **longest prerequisite-path distance from the target
quest**, following prerequisite references backward from the target:

- target task: depth `0`,
- a direct prerequisite has depth `1` unless it is also reachable through a longer path,
- shared ancestors use the maximum distance across all paths from the target.

For example, if D requires A and B, and B requires A, depths are D = 0, B = 1,
A = 2. The direct D-to-A reference must not leave A at depth 1.

Compute depths after graph construction, processing dependents before their
prerequisites in reverse topological order. For each retained edge
`prerequisite -> dependent`, update the prerequisite depth with
`max(currentDepth, dependentDepth + 1)`. Do not freeze depth at the first visit.
This supports stable DAG layering even when shared ancestors have paths of
different lengths.

Frontend may reverse/transform this for visual layout.

## Topological ordering

Backend may calculate a topological rank for stable layout hints.

The frontend should not assume player minimum level alone is a valid dependency order.

Two dependent quests can have the same minimum player level.

## Multiple unlock options

One item may have more than one quest-gated offer.

Graph generation is performed per selected offer / unlock task.

Do not merge unrelated unlock quests into one graph unless the user explicitly chooses a comparison view later.

## Example test

Given:

```text
D requires B and C
B requires A
C requires A
```

Expected:

Nodes:
- A
- B
- C
- D

Edges:
- A -> B
- A -> C
- B -> D
- C -> D

A appears exactly once.

## Phase 6 implementation

`PrerequisiteGraphBuilder` is a pure in-memory engine. An explicit DFS stack and
Unvisited/Visiting/Visited states avoid runtime call-stack limits. Back edges to
Visiting tasks produce diagnostics and are skipped; edges to Visited tasks remain,
allowing shared ancestors. Reverse DFS finish order propagates maximum distances
through the retained DAG. Depth is not assigned permanently on first discovery.
Status arrays are copied unchanged. Sorting is described in API_CONTRACTS.md.

`GraphQueryService` resolves one item/offer and loads the regular prerequisite
adjacency in one query. The MVP catalog is small; memory is proportional to its
edge count, without arbitrary path truncation. Only reachable task IDs are used
for batched task, trader-requirement, global-variable and dialogue/trader reads.
A populated HTTP request uses eight read queries including readiness, independent
of graph depth. A repeatable-read transaction keeps graph/context/metadata on one
committed dataset. All reads are no-tracking and cancellable; traversal observes
cancellation too. No upstream HTTP or recursive DB queries are involved.

Cycle diagnostics are logged internally with task/offer IDs. The public response
includes the skipped-edge count and marks the graph partial when cycles were
removed or any reachable task has additional gates. No global variable meanings,
dialogue actions, quest grouping, or user availability are inferred.

## Redesign Phase 4 generalized acquisition graph

`GET /api/items/{itemId}/acquisition-path?methodId=...` resolves exactly one
method returned by `acquisition-methods`. It runs in a repeatable-read transaction
and reuses `PrerequisiteGraphBuilder` whenever that method has a quest root.
The compatibility `unlock-path` route and response remain unchanged.

Graph node discriminators are `Item`, `Quest`, `TraderSale`, `TraderBarter`, and
`Craft`. Trader/craft methods get an explicit acquisition node followed by the
single selected item node. Completion and start rewards do not get synthetic
acquisition nodes: their source quest connects directly to the item with a
semantic reward/start edge. The full selected acquisition method remains in the
response, preserving reward state and quantity.

Edge types are:

- `QuestPrerequisite`: explicit persisted task prerequisite, including the exact
  `requiredStatuses` array.
- `QuestUnlocksAcquisition`: task unlock to a sale, barter, or craft node.
- `AcquisitionProducesItem`: sale, barter, or craft node to the selected item.
- `QuestRewardsItem`: finish-reward source task to selected item.
- `QuestProvidesStartItem`: start-reward source task to selected item.

Costs, craft inputs, trader/station levels, global-variable gates, dialogue
gates, trader requirements, objectives, and task item grants never become edges.
Objectives are returned on quest nodes as objective ID, discriminator, and raw
JSON payload; JSON types are preserved and traversal does not interpret them.
Persisted completion rewards and explicit start items are returned as separate
quest-node metadata lists with item summaries and quantities.

Quest dependency depths remain exactly the existing target-relative values:
quest root 0 and prerequisites 1 or greater. For a quest-gated trader/craft
method, the acquisition node is depth 1 and item depth 2. For a non-quest method,
the acquisition is depth 0 and item depth 1. For completion/start methods, the
item is depth 1. Node type and semantic edges disambiguate equal numeric layers;
these values are backend hints, not visual coordinates.

Node IDs are deterministic response identifiers: `quest:{taskId}`,
`acquisition:{methodId}`, and `item:{itemId}`. Quest nodes retain the builder's
depth-descending/task-ID order, followed by the acquisition node when present
and then the item. Prerequisite edges retain builder order, followed by the
method-specific terminal edges. The selected item occurs once.
