# Product Specification

## Problem

Escape from Tarkov players often discover that an item is unlocked through a quest-gated trader offer, then manually open wiki pages repeatedly to learn which prerequisite quests are required before that quest.

The problem is not "show me the whole quest tree."

The problem is:

> I want this specific item. Show me only the quest path I need in order to unlock its trader sale/barter offer.

## Primary user flow

1. User opens the app.
2. User searches for an item.
3. App lists quest-gated trader offers that unlock that item.
4. If several offers exist, user chooses one.
5. App displays the prerequisite quest subgraph for the chosen unlock quest.
6. User hovers/clicks quests to inspect:
   - player level requirement,
   - trader level/reputation requirements,
   - prerequisite quests,
   - trader,
   - wiki link.

## MVP product boundaries

### In

- item search
- quest-gated trader sales
- quest-gated trader barters
- task prerequisite graph
- minimum player level
- trader requirement metadata
- wiki navigation
- static-data synchronization

### Out

- quest walkthroughs
- objective maps
- flea market
- item stats
- hideout
- crafting
- loadouts
- end-user authentication and user accounts
- social/community features
- general Tarkov tracker features

Protection of internal/admin operations is allowed and required in production,
including `POST /api/admin/sync`. This does not introduce end-user authentication.

## Feature-flagged seasonal extension

An explicitly enabled Seasonal Questline view may show a manually reviewed and
imported `WikiManual` quest graph. It is separate from item acquisition and from
the PvP, Seasonal PvP, and PvE data-mode selector. Public visibility is controlled
only by the persisted `seasonalQuestline` feature flag; importing data never
enables it. The product exposes one current seasonal dataset: imported Wiki source
plus reversible admin overrides. It does not provide historical-season browsing,
an active-key selector, or multiple public seasonal questlines.

## Product success criterion

The user should answer:

> "What exactly do I need to do before I can unlock this trader item?"

without opening a chain of wiki pages.

## Terminology

### Trader Offer

A trader transaction in which the reward is an item and the required input may be:

- money/currency, or
- barter items.

For this product, both are modeled as `TraderOffer`.

### Unlock Quest

The task referenced by the offer's quest/task unlock relation.

### Prerequisite Quest

A task required before another task can become available.

### Unlock Path

The prerequisite subgraph terminating at the unlock quest for the selected trader offer.
