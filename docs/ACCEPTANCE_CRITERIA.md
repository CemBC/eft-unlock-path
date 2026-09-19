# Product Acceptance Criteria

## Item discovery

- User can search by item name.
- Search returns relevant item metadata.
- Search includes `questGatedUnlockCount`, matching distinct quest-gated unlock options.
- An item with no quest-gated trader offer clearly says no supported unlock path was found.

## Offer resolution

- App uses trader offers with a known quest/task unlock relation.
- Quest reward items are not mislabeled as trader-offer unlocks.
- Multiple quest-gated offers are presented as separate choices.

## Graph

- Only prerequisites relevant to the selected target unlock quest are shown.
- Shared prerequisites appear once.
- Every edge has a valid source and target.
- Cycles are detected, logged internally, and their offending edges skipped without infinite recursion.
- Dependency depth is the longest prerequisite-path distance from the target, with shared ancestors taking the maximum.
- Final unlock task is visually identifiable.
- Target item is visually identifiable.

## Quest details

Selecting a quest can show:

- name,
- trader,
- minimum player level,
- trader reputation requirement(s),
- trader loyalty requirement(s),
- prerequisite quest names,
- wiki URL.

## Data resilience

- Public browsing works while upstream is unavailable.
- Failed sync does not erase good data.
- Last successful sync timestamp is visible through backend status.

## Performance

For the expected dataset, unlock path requests should feel immediate.
No upstream network request may occur inside the normal unlock-path request.

## Scope

The MVP is rejected if it expands into a generic Tarkov tracker before the core flow is complete.
