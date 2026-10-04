# Item Browser data audit

Audit date: 2026-10-03. Source: the live `https://json.tarkov.dev/regular/items`
envelope plus the committed 2026-09-24 three-mode schema capture in
`fixtures/multi-mode-audit/audit-report.json`. The reduced mapping fixture is
`fixtures/item-browser/items.json`.

## Existing pipeline

Before this feature, `Items` persisted only the Tarkov ID, mode, localized name,
localized short name, icon URL, first structured type tag, and update timestamp.
The typed upstream item adapter retained `types`, preset identity, and trader
sales, but reduced `properties` to `propertiesType` and `baseItem`. Description,
weight, dimensions, base value, and all category statistics were therefore
discarded from operational rows. Complete upstream envelopes remained available
only in `SourceSnapshots.Payload` JSONB.

Public browser reads must not expand those snapshots. The feature adds one
relational `ItemBrowserStats` row per `Item`; synchronization populates it from
the already-fetched item envelope in the same transaction.

## Live category and field evidence

The live regular payload contained 5,442 items. Relevant source-backed groups:

| Browser category | Source classification | Live rows | Relevant paths and live types |
| --- | --- | ---: | --- |
| Ammo | `properties.propertiesType == ItemPropertiesAmmo` | 200 | `properties.caliber` string; `damage`, `penetrationPower`, `armorDamage`, `initialSpeed`, `fragmentationChance`, `accuracyModifier`, `recoilModifier` numbers; all present |
| Armor Plates | `types` contains `armorPlate` | 38 | `properties.class` number, `durability` number, `material` string, `bluntThroughput` number; all plate rows use `ItemPropertiesArmorAttachment` |
| Wearable Armor | `types` contains `armor` | 72 | 49 `ItemPropertiesArmor` body armors and 23 armored `ItemPropertiesChestRig` rows; class, durability, material, speed/turn/ergo penalties are source properties |
| Helmets | `types` contains `helmet` | 40 | 39 `ItemPropertiesHelmet` rows and one row without typed properties; typed rows expose class, durability, material, zones, `blocksHeadset`, and numeric `ricochetX/Y/Z` |
| Headphones | `types` contains `headphones` | 28 | all use singular `ItemPropertiesHeadphone`; `distanceModifier` and `ambientVolume` are numbers on all 28 |
| Weapons | `types` contains `gun` | 172 | all use `ItemPropertiesWeapon`; caliber string and ergonomics/recoil/fire-rate numbers are present |
| Weapon Mods | `types` contains `mods` | 2,314 | multiple property subtypes; common top-level accuracy, ergonomics, recoil, velocity, and weight projections are used |
| Medical | `types` contains `meds` | 43 | 8 medical items, 6 painkillers, 6 medkits, 21 stims, and 2 surgical kits; subtype fields are nullable by design |
| Food & Drink | `ItemPropertiesFoodDrink` | 46 | energy, hydration, units, and `stimEffects[]` are present |
| Keys | `types` contains `keys` | 257 | `properties.uses` number is present |
| Backpacks | `types` contains `backpack` | 47 | capacity and grids are present; speed/turn/ergo penalties are numeric |
| Containers | `ItemPropertiesContainer` | 43 | capacity and grids are present; only 31 also carry the `container` tag, so property type is the complete classification |
| Barter Items | first unmatched group whose `types` contains `barter` | 342 total source-tagged rows | basic item fields and base value; more specific categories take precedence |

Common card paths are `description` (nullable; 4,945/5,442 in the three-mode
audit's regular capture), `weight`, `width`, `height`, `basePrice`, and
`iconLink`. Names, short names, and descriptions are resolved through the English
locale dictionary during mapping.

The September audit shows the same field/type families for `regular`,
`pvp-season`, and `pve`. Stats remain stored per mode because item existence and
the application's acquisition semantics are mode-owned.

## Normalization decisions

- `ItemBrowserStats` is a one-to-one dependent of `Items`; it is not EAV.
- Small source string sets (`coverage`, `cures`, structured stim-effect facts) use
  PostgreSQL `text[]`.
- Stim facts are converted during sync to bounded JSON strings containing source
  type or skill, value, percent flag, duration, delay, and chance. The API decodes
  them into typed response fields and safely supports the prior display strings
  during rolling deployment. Public requests never parse `SourceSnapshots`.
- Grid dimensions are stored as the source grids joined as `W×H`; capacity stays
  the upstream value. Backpack External Size is calculated as persisted top-level
  `width * height`; no storage-efficiency metric is calculated in v1.
- Body Armor versus Armored Rig is derived only from the source property type.
- Helmet ricochet has three numeric axes with no source-backed High/Medium/Low
  interpretation. The table omits a synthetic rating; expanded detail exposes
  the three raw numeric axes.
- Headphone comparison uses distance modifier, ambient volume, and weight. Other
  compressor/DSP values are omitted because their user-facing interpretation is
  not established by the source.

## Final presentation

Comparison tables (no pagination):

- Ammo: name, damage, penetration, armor damage, velocity, fragmentation,
  acquisition. Visible filters are caliber plus the three damage/penetration
  ranges; velocity ranges are not exposed. Caliber options come from the
  mode/category/search-scoped normalized browser-stat query.
- Armor Plates: name, armor class, durability, material, weight, blunt
  throughput, acquisition.
- Wearable Armor: name, type, base armor class, durability, material, weight,
  movement penalty, ergo penalty, acquisition.
- Helmets: name, armor class, durability, material, raw ricochet axes, coverage, weight,
  blocks headset, acquisition.
- Headphones: name, distance modifier, ambient volume, weight, acquisition.
- Backpacks: name, capacity, external size, weight, movement penalty, ergo
  penalty, acquisition.

All other categories use server-paginated cards (20 per page), defaulting to
case-stable alphabetical ascending order. Food/Drink adds signed Energy and
Hydration ordering. Medical adds source-backed HP resource, maximum-heal, uses,
and use-time ordering plus subtype-specific details and structured effect groups.
Search state belongs to the browser and is independent of the main item search.
