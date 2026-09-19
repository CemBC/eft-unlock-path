# Frontend instructions

These instructions apply to `frontend/`.

## Stack

- React
- TypeScript
- Vite
- `@xyflow/react` for graph rendering

## UI principles

The app is a single-purpose utility, not a dashboard.

Primary interaction:

1. Search item.
2. Choose quest-gated trader offer if multiple exist.
3. View prerequisite graph.
4. Hover or click a quest for requirement details.

## Graph behavior

- Prerequisite quests flow toward the final unlock quest.
- Target item is visually distinct from quest nodes.
- Hover shows a temporary detail preview on desktop.
- Click pins the detail panel and works on mobile/touch.
- Shared prerequisites must render as shared graph nodes.
- Use badges for minimum player level and presence of trader requirements.
- Keep the graph uncluttered; detailed requirement text belongs in the side panel.

## State

Do not introduce global state management unless needed.
Local component state/query state is preferred for MVP.

## Accessibility

- Every graph node must have an accessible label.
- Do not encode requirement status using color only.
- Keyboard/click interaction must be available where hover is used.
