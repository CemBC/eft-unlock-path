# Weapon Preset / Full-Build Acquisition Audit

Captured from the regular PvP static API on 2026-09-23. The Tarkov Wiki was not
used as production evidence.

## Result

The existing `/regular/items`, `/regular/items_en`, and `/regular/barters`
endpoints are sufficient. Presets have distinct item IDs and expose a direct
scalar base relation at `data.items[presetId].properties.baseItem`, with
`propertiesType: ItemPropertiesPreset`. Their flat `containsItems[]` also
contains the declared base item. Trader sales reference the preset item record's
`buyFromTrader[]`; barters reference the preset ID in `offeredItem.item`.

The current payload contains 497 presets. Every preset resolves a base item and
contains that exact base; none contains another preset. Of these, 399 are weapon
presets over 164 base weapons. Weapon presets currently have 169 sale rows and
134 barter rows; 46 of those offers are quest-gated, and 151 base weapons have at
least one preset trader acquisition. The reverse base-side `properties.presets`
list omits 98 current presets, so it is not the canonical lookup direction.

## NL545 DI

- Base: `68c16b9ab6b75a8a480520a6` — Custom Guns NL545 (DI) 5.45x39 assault rifle.
- Default preset: `68d66850cc802b243f0627a9`.
- Pilad 4x32 preset: `707265736574000000000012`.
- Both presets declare the base through `properties.baseItem` and include it in
  `containsItems[]`.
- The default preset has a normal Skier LL3 money sale for 182,739 RUB, buy limit
  3, restock amount 650,000, with `taskUnlock: null`.
- The Pilad preset has no trader sale or barter in this capture.

The base therefore gains one assembled-preset acquisition method and zero quest
paths in this snapshot. It is not a barter and must not be displayed as a direct
sale of the base item.

## Implemented boundary

`ItemPresets(PresetItemId, BaseItemId)` stores only structured preset relations
whose referenced base item has the `gun` type and whose component list contains
that base. Offers remain owned by the produced preset. Public methods identify
the selected base separately from `producedItem` and use
`selectedItemRelation: AssembledPreset`. Attachments, armor presets, names,
calibers, images, and Wiki data never create the relation.

Preset IDs are treated as upstream external IDs and reconciled each successful
sync. A single capture cannot prove that every ID will survive future game data
updates; normal stale-relation reconciliation handles that limitation.
