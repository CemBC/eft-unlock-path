# EFT Unlock Path

**Find out how to obtain an item in Escape from Tarkov — and see which quests stand between you and it.**

EFT Unlock Path is an unofficial interactive reference for exploring item acquisition methods and the quest prerequisites connected to them. Search for an item, compare the ways to obtain it, and follow the quest chain behind a trader unlock, barter, or craft.

This project is not affiliated with, endorsed by, or sponsored by Battlestate Games. Escape from Tarkov and its related names, trademarks, and game content belong to their respective owners.

## What you can do

- Search for items and inspect the supported ways to obtain them.
- See whether an item can be bought from a trader, bartered, crafted, received as a quest reward, or provided when a quest starts.
- Follow quest prerequisite relationships in an interactive graph.
- Open a quest to inspect its trader, level and trader requirements, objectives, rewards, and initial equipment when that information is available.
- Browse and compare item information across categories such as ammunition, armor, weapons, medical supplies, food, keys, backpacks, and barter items.
- Switch between the available PvP, Seasonal PvP, and PvE datasets.

## How to use EFT Unlock Path

### 1. Choose a game mode

Use the mode selector in the top bar to choose **PvP**, **Seasonal PvP**, or **PvE**. Each mode uses its own dataset. A mode is selectable only when its data is available in the current deployment; unavailable modes are disabled.

### 2. Find an item

You can find an item in either of two ways:

- **Search:** Start typing an item name in the search field. Use the category filters above the field to narrow the results.
- **Item Browser:** Select **Item Browser** to browse the full item catalogue by category. Search within a category, sort results, and use the available filters to narrow the list.

Select an item from the search results to open its acquisition information. In Item Browser, select an item to inspect its details. Where acquisition data exists, choose **Open node graph** to view its acquisition paths.

### 3. Choose an acquisition method

After selecting an item, review the available methods under **Acquisition method**. Select a method to see its requirements and details.

| Method | What it means |
|---|---|
| **Trader sale** | Buy the item from a trader. The details may include price, trader loyalty level, buy limit, restock amount, and a quest that unlocks the sale. |
| **Trader barter** | Exchange the listed items with a trader. The details show the barter cost, trader loyalty level, and any quest unlock. |
| **Craft** | Produce the item at a Hideout station. The details may include station level, required inputs, crafting duration, and any quest unlock. |
| **Quest completion reward** | Receive the item by completing the listed quest. |
| **Quest start item** | Receive the item when starting the listed quest. |

A **Quest-linked path** label means the selected method has a quest path to explore. **No quest required** means the method does not depend on a quest prerequisite path.

### 4. Read the quest graph

The graph shows the selected item and the quests connected to the chosen acquisition method.

- **Follow the connecting arrows** to understand the prerequisite relationships between quests and the selected acquisition.
- **Hover over or keyboard-focus a quest** to see a short preview.
- **Select a quest node** to pin its details in the quest panel.
- The quest panel can show the quest giver, minimum player level, trader requirements, prerequisite quests, objectives, rewards, and initial equipment. A Wiki link is shown when one is available.
- Use the graph controls to zoom and fit the graph in view. You can also hold **Shift** while scrolling to zoom.

Some quests have additional game-state requirements beyond their visible prerequisite quests. When the source data identifies an additional gate, the interface flags it separately. It does not turn that requirement into a quest-graph connection.

### 5. Browse and compare items

The **Item Browser** is useful when you are comparing items rather than looking for one specific acquisition path.

Available categories include ammunition, armor plates, wearable armor, helmets, headphones, weapons, weapon modifications, medical items, food and drinks, keys, backpacks, containers, barter items, and other items.

Depending on the category, you can:
- compare item statistics in a table or inspect item cards;
- search and sort the results;
- filter by relevant values such as caliber, damage, penetration, armor class, item type, or backpack capacity;
- open an item's details and continue to its acquisition graph when acquisition data is available.

## Seasonal Questline

When the Seasonal Questline feature is enabled in the current deployment, a separate questline shortcut appears in the app header. Open it to explore the seasonal quest chain as its own interactive graph.

Select a quest to view its trader, related quests, objectives, requirements, and rewards. Relationships marked **CHOICE** indicate choice branches in the imported questline data. A source link is provided when available. This feature uses separately reviewed WikiManual data and may not be available in every deployment.

## Data and accuracy

EFT Unlock Path primarily uses structured game data provided through [tarkov.dev](https://tarkov.dev/). The Escape from Tarkov Wiki can be linked as an additional reference for quests, and reviewed Wiki content may be used by the optional Seasonal Questline feature; it is not the application's primary production data source.

Game data can be incomplete, ambiguous, or out of date, especially after patches and wipes. Missing or unreliable values may be omitted rather than guessed. If a quest, requirement, or acquisition method is not shown, that does not necessarily prove it does not exist in the game.

Some values also depend on your in-game situation. Trader prices and crafting durations may vary with seasonal modifiers, trader loyalty, Hideout Management, and Crafting skill. Treat displayed values as reference information, not a live calculation for your character.

You can open **Data information (?)** in the app for a short explanation of the data source and its limitations. The context-sensitive values button explains why some prices and durations may differ from your own game.

## What EFT Unlock Path does not do

- It does not connect to your Escape from Tarkov account.
- It does not track your personal quest progress, trader levels, inventory, or unlock status.
- It does not complete quests or perform actions in the game.
- It is not a flea-market listing or price tracker.
- It does not guarantee that every item, quest, or game-state requirement is represented.

Use it as an acquisition and prerequisite reference, and verify time-sensitive requirements in-game when needed.

## Found an issue?

Use the **Report an issue** button in the app header, or [open an issue on GitHub](https://github.com/CemBC/eft-unlock-path/issues/new). Include the item, game mode, acquisition method, and quest involved, along with a description of what appears incorrect. Do not include passwords, account credentials, or other private information.

## Licensing and attribution

The original project source code and owner-controlled original assets are licensed under the [MIT License](LICENSE), Copyright (c) 2026 Cem Başar Ceylani.

The MIT License does **not** grant rights to Escape from Tarkov game data or text, Battlestate Games names or trademarks, Wiki content, third-party artwork, or external services. Those materials remain subject to the terms and rights of their respective owners. Public availability of an upstream API does not, by itself, grant permission to redistribute all of its content.

EFT Unlock Path is an independent fan-made project. All game-related trademarks and content belong to their respective owners.
