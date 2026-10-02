import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { ReactFlowProps } from '@xyflow/react'
import type { AcquisitionFlowEdge, AcquisitionFlowNode } from '../graph/toAcquisitionFlowGraph'
import type { AcquisitionMethod, AcquisitionPathResponse } from '../api/types'
import { AcquisitionGraph } from './AcquisitionGraph'
import { AcquisitionQuestNode, ItemTargetNode } from './AcquisitionNodes'

afterEach(cleanup)
vi.mock('@xyflow/react', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@xyflow/react')>()
  return { ...actual,
    ReactFlow: ({ nodes = [], edges = [], onPaneClick, zoomOnScroll, panOnScroll, zoomActivationKeyCode, preventScrolling }: ReactFlowProps<AcquisitionFlowNode, AcquisitionFlowEdge>) => <div data-testid="flow">
      {nodes.map((node) => {
        const props = { id: node.id, data: node.data, selected: node.selected ?? false, dragging: false, draggable: false, selectable: true, deletable: false, isConnectable: false, zIndex: 0, positionAbsoluteX: node.position.x, positionAbsoluteY: node.position.y }
        if (node.type === 'quest') return <AcquisitionQuestNode key={node.id} type="quest" {...props} />
        return <ItemTargetNode key={node.id} type="item" {...props} />
      })}
      <output data-testid="edge-count">{edges.length}</output>
      <output data-testid="edge-state">{JSON.stringify(edges.map((edge) => ({ strokeWidth: edge.style?.strokeWidth, filter: edge.style?.filter, markerEnd: edge.markerEnd })))}</output>
      <output data-testid="wheel-config">{JSON.stringify({ zoomOnScroll, panOnScroll, zoomActivationKeyCode, preventScrolling })}</output>
      <button type="button" onClick={onPaneClick}>Graph background</button>
    </div>, Background: () => null, Controls: () => null, Handle: () => null,
  }
})

const item = { id: '1', tarkovId: 'item-1', name: '.300 Blackout AP', shortName: 'AP', iconUrl: '/item.png' }
const trader = { id: '2', tarkovId: 'trader-2', name: 'Mechanic' }
const task = { id: '9', tarkovId: 'task-9', name: 'The Worst Job in the World', dependencyDepth: 0, minPlayerLevel: 24, trader, traderRequirements: [{ sourceRequirementId: 'rep', type: 'reputation', compareMethod: '>=', value: .3, trader }, { sourceRequirementId: 'loyalty', type: 'level', compareMethod: '>=', value: 2, trader }], wikiUrl: 'https://example.com/quest', isUnlockTask: true, additionalRequirements: { hasAdditionalGates: true, globalVariableRequirements: [{ sourceConditionId: 'condition', variableId: 'opaque', compareMethod: '>=', value: 2 }], dialogueRequirements: [{ sourceConditionId: 'dialogue', traders: [trader] }] }, hasTraderRequirements: true }
const craft = { id: 'craft:1', type: 'Craft' as const, itemId: item.id, itemName: item.name, producedItem: item, selectedItemRelation: 'Direct' as const, hasQuestPath: true, taskUnlock: { id: task.id, tarkovId: task.tarkovId, name: task.name, trader, minPlayerLevel: task.minPlayerLevel, wikiUrl: task.wikiUrl }, externalCraftId: 'craft-live', outputQuantity: 120, station: { id: '3', tarkovId: 'workbench', name: 'Workbench' }, stationLevel: 3, durationSeconds: 7200, inputs: [] }
const response: AcquisitionPathResponse = { item, acquisitionMethod: craft, nodes: [
  { nodeType: 'Quest', id: 'quest:9', dependencyDepth: 0, quest: task, objectives: [
    { objectiveId: 'objective-1', type: 'giveItem', rawPayload: { id: 'objective-1', count: 3, items: [item.tarkovId] }, referencedItems: [item], presentation: { label: 'Hand over items', instruction: null, isPartial: false, count: 3, optional: false, foundInRaid: false, shotType: null, distance: null, bodyParts: null, items: [{ sourceId: item.tarkovId, name: item.name, resolved: true, item }], maps: null, targets: null, weapons: null, weaponModGroups: null, wearingGroups: null, notWearing: null, zoneIds: null, constraints: [], sourceFields: [], unhandledFields: [] } },
    { objectiveId: 'objective-2', type: 'futureVariant', rawPayload: { id: 'objective-2', variant: { opaque: true } }, referencedItems: [] },
  ], completionRewards: [{ item, quantity: 2 }], startItems: [{ item, quantity: 1 }] },
  { nodeType: 'Craft', id: 'acquisition:craft:1', dependencyDepth: 1, acquisition: craft },
  { nodeType: 'Item', id: 'item:1', dependencyDepth: 2, item },
], edges: [
  { id: 'unlock', fromNodeId: 'quest:9', toNodeId: 'acquisition:craft:1', type: 'QuestUnlocksAcquisition', requiredStatuses: [] },
  { id: 'produce', fromNodeId: 'acquisition:craft:1', toNodeId: 'item:1', type: 'AcquisitionProducesItem', requiredStatuses: [] },
], metadata: { hasQuestPath: true, hasAdditionalGates: true, isPartial: true, skippedCycleEdgeCount: 1 } }

describe('AcquisitionGraph', () => {
  it('renders a unified final item/acquisition node and preserves the quest path', () => {
    render(<AcquisitionGraph result={response} />)
    const finalNode = within(screen.getByLabelText('Selected item: .300 Blackout AP'))
    expect(finalNode.getByText('Craft')).toBeDefined()
    expect(finalNode.getByText('Workbench')).toBeDefined()
    expect(finalNode.getByText((_, element) => element?.tagName === 'SPAN' && element.textContent === 'Duration: 2h')).toBeDefined()
    expect(finalNode.queryByText(/7200|seconds/)).toBeNull()
    expect(screen.queryByLabelText('Craft acquisition')).toBeNull()
    expect(screen.getByRole('button', { name: /The Worst Job in the World, quest/ })).toBeDefined()
    expect(screen.getByTestId('edge-count').textContent).toBe('1')
    expect(screen.getByText(/additional game-state requirement/)).toBeDefined()
    expect(screen.queryByText(/cycle-causing/)).toBeNull()
  })

  it('supports hover, focus, keyboard pinning, and human-readable quest details', () => {
    render(<AcquisitionGraph result={response} />)
    const quest = screen.getByRole('button', { name: /The Worst Job in the World, quest/ })
    fireEvent.mouseEnter(quest)
    expect(screen.getByRole('status', { name: 'Quest preview' }).textContent).toContain('Mechanic')
    expect(screen.getByRole('note', { name: 'Additional requirement' }).textContent).toContain('Additional requirement')
    expect(quest.textContent).not.toContain('extra gate')
    fireEvent.mouseLeave(quest); fireEvent.focus(quest)
    expect(screen.getByRole('status', { name: 'Quest preview' }).textContent).toContain('Player Level 24')
    fireEvent.keyDown(quest, { key: 'Enter' })
    expect(quest.getAttribute('aria-pressed')).toBe('true')
    const panel = within(screen.getByRole('complementary', { name: 'Quest details' }))
    expect(panel.getByRole('heading', { name: task.name })).toBeDefined()
    expect(panel.getByText((_, element) => element?.tagName === 'STRONG' && element.textContent === 'Hand over 3 × .300 Blackout AP')).toBeDefined()
    expect(screen.getByRole('complementary', { name: 'Quest details' }).querySelector('.objective-primary img')).not.toBeNull()
    expect(panel.getByText('Complete this quest objective')).toBeDefined()
    expect(panel.queryByText('Source objective details')).toBeNull()
    expect(panel.getByRole('heading', { name: 'Rewards' })).toBeDefined()
    expect(panel.getByRole('heading', { name: 'Initial equipment' })).toBeDefined()
    expect(panel.queryByText('opaque')).toBeNull()
    expect(panel.queryByText('condition')).toBeNull()
    expect(panel.queryByText('dialogue')).toBeNull()
    expect(panel.getByRole('img', { name: 'Loyalty level 2' }).getAttribute('src')).toContain('loyalty-2.png')
    expect(panel.getByText(/Reputation >= 0.3/)).toBeDefined()
    expect(panel.queryByRole('heading', { name: 'Additional availability requirements' })).toBeNull()
    expect(panel.getByRole('link', { name: /Open quest wiki/ }).getAttribute('rel')).toContain('noopener')
    expect(panel.getByRole('note').textContent).toBe('Wiki or this source may be outdated')
    fireEvent.click(screen.getByRole('button', { name: 'Graph background' }))
    expect(panel.queryByRole('heading', { name: task.name })).toBeNull()
  })

  it('leaves normal wheel scrolling to the page and reserves Shift + scroll for graph zoom', () => {
    render(<AcquisitionGraph result={response} />)
    expect(JSON.parse(screen.getByTestId('wheel-config').textContent ?? '{}')).toEqual({ zoomOnScroll: false, panOnScroll: false, zoomActivationKeyCode: 'Shift', preventScrolling: false })
    fireEvent.keyDown(document, { key: 'Shift', code: 'ShiftLeft' })
    expect(JSON.parse(screen.getByTestId('wheel-config').textContent ?? '{}')).toEqual({ zoomOnScroll: false, panOnScroll: false, zoomActivationKeyCode: 'Shift', preventScrolling: true })
    fireEvent.keyUp(document, { key: 'Shift', code: 'ShiftLeft' })
    expect(JSON.parse(screen.getByTestId('wheel-config').textContent ?? '{}')).toEqual({ zoomOnScroll: false, panOnScroll: false, zoomActivationKeyCode: 'Shift', preventScrolling: false })
    expect(screen.getByText('Shift + scroll to zoom').className).toContain('graph-zoom-hint')
  })

  it('hides every empty quest-detail section', () => {
    const emptyTask = { ...task, traderRequirements: [], additionalRequirements: { hasAdditionalGates: false, globalVariableRequirements: [], dialogueRequirements: [] }, hasTraderRequirements: false }
    const emptyResponse: AcquisitionPathResponse = { ...response, metadata: { ...response.metadata, hasAdditionalGates: false }, nodes: response.nodes.map((node) => node.nodeType === 'Quest' ? { ...node, quest: emptyTask, objectives: [], completionRewards: [], startItems: [], requirements: { minimumPlayerLevel: 24, traderRequirements: [], prerequisiteQuests: [], additionalGates: [] } } : node) }
    render(<AcquisitionGraph result={emptyResponse} />)
    fireEvent.click(screen.getByRole('button', { name: /The Worst Job in the World, quest/ }))
    const panel = within(screen.getByRole('complementary', { name: 'Quest details' }))
    for (const heading of ['Trader requirements', 'Prerequisite quests', 'Additional availability requirements', 'Objectives', 'Rewards', 'Initial equipment']) {
      expect(panel.queryByRole('heading', { name: heading })).toBeNull()
    }
    expect(panel.queryByText('0')).toBeNull()
  })

  it('does not present a source zero sentinel as player level zero', () => {
    const zeroLevel = { ...task, name: 'Shady Contractor', minPlayerLevel: 0 }
    const zeroResponse: AcquisitionPathResponse = { ...response, nodes: response.nodes.map((node) => node.nodeType === 'Quest' ? { ...node, quest: zeroLevel } : node) }
    render(<AcquisitionGraph result={zeroResponse} />)
    const quest = screen.getByRole('button', { name: /Shady Contractor, quest/ })
    expect(quest.textContent).not.toContain('Level 0')
    fireEvent.focus(quest)
    expect(screen.getByRole('status', { name: 'Quest preview' }).textContent).not.toContain('Minimum level')
    fireEvent.click(quest)
    expect(screen.queryByText('Not specified by the structured source')).toBeNull()
  })

  it('puts sale, barter, reward, and start-item semantics inside the final item node', () => {
    const currency = { ...item, id: 'rub', tarkovId: 'rub', name: 'Roubles', shortName: 'RUB' }
    const sourceTask = { id: task.id, tarkovId: task.tarkovId, name: task.name, trader, minPlayerLevel: 24, wikiUrl: task.wikiUrl }
    const methods: { method: AcquisitionMethod; expected: string[] }[] = [
      { method: { id: 'sale:1', type: 'TraderSale', itemId: item.id, itemName: item.name, producedItem: item, selectedItemRelation: 'Direct', hasQuestPath: false, taskUnlock: null, trader, minTraderLevel: 2, currencyItem: currency, price: 203190, outputQuantity: 1, buyLimit: 2, restockAmount: 380000 }, expected: ['Trader sale', '203,190 RUB', 'Buy limit: 2'] },
      { method: { id: 'barter:1', type: 'TraderBarter', itemId: item.id, itemName: item.name, producedItem: item, selectedItemRelation: 'Direct', hasQuestPath: false, taskUnlock: null, externalBarterId: 'barter', trader, minTraderLevel: 2, outputQuantity: 1, buyLimit: null, restockAmount: null, costs: [{ item: currency, quantity: 1 }] }, expected: ['Trader barter', 'Requires', 'Roubles'] },
      { method: { id: 'reward:1', type: 'QuestCompletionReward', itemId: item.id, itemName: item.name, producedItem: item, selectedItemRelation: 'Direct', hasQuestPath: true, sourceTask, rewardState: 'Finish', quantity: 1 }, expected: ['Quest reward', 'Reward from', task.name, 'Quantity: 1'] },
      { method: { id: 'start:1', type: 'QuestStartItem', itemId: item.id, itemName: item.name, producedItem: item, selectedItemRelation: 'Direct', hasQuestPath: true, sourceTask, rewardState: 'Start', quantity: 30 }, expected: ['Provided at quest start', 'Provided by', task.name, 'Quantity: 30'] },
    ]
    for (const { method, expected } of methods) {
      const direct: AcquisitionPathResponse = { item, acquisitionMethod: method, nodes: [{ nodeType: 'Item', id: 'item:1', dependencyDepth: 0, item }], edges: [], metadata: { hasQuestPath: method.hasQuestPath, hasAdditionalGates: false, isPartial: false, skippedCycleEdgeCount: 0 } }
      const view = render(<AcquisitionGraph result={direct} />)
      const finalNode = within(screen.getByLabelText('Selected item: .300 Blackout AP'))
      for (const text of expected) expect(screen.getByLabelText('Selected item: .300 Blackout AP').textContent).toContain(text)
      if (method.type === 'TraderSale') expect(finalNode.queryByText(/Restock/)).toBeNull()
      view.unmount()
    }
  })

  it('keeps an assembled preset product distinct from the selected base weapon', () => {
    const producedItem = { ...item, id: 'preset-1', tarkovId: 'preset-1', name: 'NL545 DI assembled build' }
    const assembled: AcquisitionMethod = {
      id: 'sale:preset', type: 'TraderSale', itemId: item.id, itemName: item.name,
      producedItem, selectedItemRelation: 'AssembledPreset', hasQuestPath: false, taskUnlock: null,
      trader, minTraderLevel: 3, currencyItem: { ...item, id: 'rub', name: 'Roubles', shortName: 'RUB' },
      price: 182739, outputQuantity: 1, buyLimit: 3, restockAmount: null,
    }
    const direct: AcquisitionPathResponse = { item, acquisitionMethod: assembled,
      nodes: [{ nodeType: 'Item', id: 'item:1', dependencyDepth: 0, item }], edges: [],
      metadata: { hasQuestPath: false, hasAdditionalGates: false, isPartial: false, skippedCycleEdgeCount: 0 } }

    render(<AcquisitionGraph result={direct} />)

    const finalNode = within(screen.getByLabelText('Selected item: .300 Blackout AP'))
    expect(finalNode.getByText('Receives assembled build')).toBeDefined()
    expect(finalNode.getByText('NL545 DI assembled build')).toBeDefined()
    expect(finalNode.getByText('Includes selected base weapon')).toBeDefined()
    expect(finalNode.getByText('182,739 RUB')).toBeDefined()
  })

  it('keeps edge widths and arrowhead sizes stable while highlighting a hovered path', () => {
    render(<AcquisitionGraph result={response} />)
    const before = screen.getByTestId('edge-state').textContent
    fireEvent.mouseEnter(screen.getByRole('button', { name: /The Worst Job in the World, quest/ }))
    const after = screen.getByTestId('edge-state').textContent
    expect(after).toContain('brightness(1.25)')
    expect(JSON.parse(after ?? '[]')[0].strokeWidth).toBe(JSON.parse(before ?? '[]')[0].strokeWidth)
    expect(JSON.parse(after ?? '[]')[0].markerEnd).toEqual(JSON.parse(before ?? '[]')[0].markerEnd)
  })

  it('keeps broad any-item objectives compact and omits zero-distance constraints', () => {
    const firstNode = response.nodes[0]!
    if (firstNode.nodeType !== 'Quest') throw new Error('Expected quest fixture')
    const basePresentation = firstNode.objectives[0]!.presentation!
    const broadItems = Array.from({ length: 120 }, (_, index) => ({ sourceId: `item-${index}`, name: `Item ${index}`, resolved: true, item: { ...item, id: `${index}`, tarkovId: `item-${index}`, name: `Item ${index}` } }))
    const broadResponse: AcquisitionPathResponse = { ...response, nodes: response.nodes.map((node) => node.nodeType === 'Quest' ? { ...node, objectives: [
      { objectiveId: 'sell', type: 'sellItem', rawPayload: {}, referencedItems: broadItems.map((entry) => entry.item), presentation: { ...basePresentation, instruction: 'Sell any items to Ragman / Prapor / Peacekeeper', count: 50, items: broadItems } },
      { objectiveId: 'shoot', type: 'shoot', rawPayload: {}, referencedItems: [], presentation: { ...basePresentation, instruction: null, label: 'Eliminate targets', count: 5, items: null, distance: { compareMethod: '>=', value: 0 } } },
    ] } : node) }
    render(<AcquisitionGraph result={broadResponse} />)
    fireEvent.click(screen.getByRole('button', { name: /The Worst Job in the World, quest/ }))
    const panel = within(screen.getByRole('complementary', { name: 'Quest details' }))
    expect(screen.getByRole('complementary', { name: 'Quest details' }).textContent).toContain('Sell any 50 items to Ragman / Prapor / Peacekeeper')
    expect(panel.queryByText('Item 119')).toBeNull()
    expect(panel.queryByText('From at least 0 meters')).toBeNull()
  })

  it('renders one card for a duplicated source objective and prefers its localized instruction', () => {
    const firstNode = response.nodes[0]!
    if (firstNode.nodeType !== 'Quest') throw new Error('Expected quest fixture')
    const baseObjective = firstNode.objectives[0]!
    const localizedObjective = {
      ...baseObjective,
      objectiveId: 'chemical-evidence',
      type: 'findItem',
      presentation: { ...baseObjective.presentation!, instruction: 'Find any evidence on Customs that could help with the investigation' },
    }
    const duplicateResponse: AcquisitionPathResponse = { ...response, nodes: response.nodes.map((node) => node.nodeType === 'Quest' ? { ...node, objectives: [localizedObjective, { ...localizedObjective }] } : node) }
    render(<AcquisitionGraph result={duplicateResponse} />)
    fireEvent.click(screen.getByRole('button', { name: /The Worst Job in the World, quest/ }))
    const panelElement = screen.getByRole('complementary', { name: 'Quest details' })
    expect(panelElement.querySelectorAll('.objective-card')).toHaveLength(1)
    expect(within(panelElement).getByText('Find any evidence on Customs that could help with the investigation')).toBeDefined()
    expect(panelElement.textContent).not.toContain('the required item')
  })

  it('preserves source order and distinct objectives that reference the same item', () => {
    const firstNode = response.nodes[0]!
    if (firstNode.nodeType !== 'Quest') throw new Error('Expected quest fixture')
    const baseObjective = firstNode.objectives[0]!
    const orderedObjectives = [
      { ...baseObjective, objectiveId: 'find-evidence', type: 'findItem', presentation: { ...baseObjective.presentation!, instruction: 'Find the evidence' } },
      { ...baseObjective, objectiveId: 'handover-evidence', type: 'giveItem', presentation: { ...baseObjective.presentation!, instruction: 'Hand over the evidence to Skier' } },
    ]
    const orderedResponse: AcquisitionPathResponse = { ...response, nodes: response.nodes.map((node) => node.nodeType === 'Quest' ? { ...node, objectives: orderedObjectives } : node) }
    render(<AcquisitionGraph result={orderedResponse} />)
    fireEvent.click(screen.getByRole('button', { name: /The Worst Job in the World, quest/ }))
    const panelElement = screen.getByRole('complementary', { name: 'Quest details' })
    const cards = Array.from(panelElement.querySelectorAll('.objective-card'))
    expect(cards).toHaveLength(2)
    expect(cards[0]?.textContent).toContain('Find the evidence')
    expect(cards[1]?.textContent).toContain('Hand over the evidence to Skier')
  })

  it('keeps initial equipment separate from objective rows', () => {
    render(<AcquisitionGraph result={response} />)
    fireEvent.click(screen.getByRole('button', { name: /The Worst Job in the World, quest/ }))
    const panelElement = screen.getByRole('complementary', { name: 'Quest details' })
    expect(panelElement.querySelectorAll('.objective-card')).toHaveLength(response.nodes[0]!.nodeType === 'Quest' ? response.nodes[0]!.objectives.length : 0)
    expect(within(panelElement).getByRole('heading', { name: 'Initial equipment' })).toBeDefined()
  })

  it('keeps a six-weapon objective structured and readable in the narrow detail panel', () => {
    const firstNode = response.nodes[0]!
    if (firstNode.nodeType !== 'Quest') throw new Error('Expected quest fixture')
    const basePresentation = firstNode.objectives[0]!.presentation!
    const weaponNames = ['Colt M4A1', 'ADAR 2-15', 'Lone Star TX-15 DML', 'Radian Weapons Model 1', 'Colt M16A1', 'Colt M16A2']
    const weapons = weaponNames.map((name, index) => ({ sourceId: `weapon-${index}`, name, resolved: true, item: { ...item, id: `weapon-${index}`, tarkovId: `weapon-${index}`, name, shortName: name, iconUrl: `/weapon-${index}.png` } }))
    const worstJobResponse: AcquisitionPathResponse = { ...response, nodes: response.nodes.map((node) => node.nodeType === 'Quest' ? { ...node, quest: { ...node.quest, minPlayerLevel: 37 }, objectives: [{
      objectiveId: 'worst-job', type: 'shoot', rawPayload: {}, referencedItems: weapons.map((weapon) => weapon.item), presentation: { ...basePresentation, label: 'Eliminate targets', instruction: null, count: 30, items: null, maps: ['Reserve', 'Lighthouse', 'Shoreline', 'Ground Zero 21+', 'Ground Zero'].map((name, index) => ({ sourceId: `map-${index}`, name, resolved: true, item: null })), weapons, distance: { compareMethod: '>=', value: 100 } },
    }] } : node) }
    render(<AcquisitionGraph result={worstJobResponse} />)
    fireEvent.click(screen.getByRole('button', { name: /The Worst Job in the World, quest/ }))
    const panelElement = screen.getByRole('complementary', { name: 'Quest details' })
    const panel = within(panelElement)
    expect(panel.getByText((_, element) => element?.tagName === 'STRONG' && element.textContent === 'Eliminate 30 targets')).toBeDefined()
    expect(panelElement.querySelector('.level-value')?.textContent).toBe('Level 37')
    expect(panelElement.querySelectorAll('.location-value')).toHaveLength(5)
    expect(panelElement.querySelector('.distance-value')?.textContent).toBe('100m+')
    expect(panelElement.querySelector('.allowed-weapons > strong')?.textContent).toBe('Allowed weapons (6)')
    const weaponList = panelElement.querySelector('.allowed-weapon-list')!
    expect(weaponList.querySelectorAll('li')).toHaveLength(6)
    expect(weaponList.querySelectorAll('img')).toHaveLength(6)
    expect(weaponNames.every((name) => weaponList.textContent?.includes(name))).toBe(true)
    expect(panel.queryByText(/Using one of:/)).toBeNull()
    expect(panelElement.querySelector('.objective-primary img')).toBeNull()
  })

  it('renders completed prerequisite status as a check icon', () => {
    const prerequisiteTask = { ...task, id: '8', tarkovId: 'task-8', name: 'Shady Contractor', isUnlockTask: false, additionalRequirements: { hasAdditionalGates: false, globalVariableRequirements: [], dialogueRequirements: [] } }
    const prerequisiteResponse: AcquisitionPathResponse = { ...response, nodes: [
      { nodeType: 'Quest', id: 'quest:8', dependencyDepth: 1, quest: prerequisiteTask, objectives: [], completionRewards: [], startItems: [] },
      ...response.nodes,
    ], edges: [{ id: 'prerequisite', fromNodeId: 'quest:8', toNodeId: 'quest:9', type: 'QuestPrerequisite', requiredStatuses: ['complete'] }, ...response.edges] }
    render(<AcquisitionGraph result={prerequisiteResponse} />)
    fireEvent.click(screen.getByRole('button', { name: /The Worst Job in the World, quest/ }))
    const panel = within(screen.getByRole('complementary', { name: 'Quest details' }))
    expect(panel.getByLabelText('Completed').textContent).toBe('✓')
    expect(panel.queryByText('Completed')).toBeNull()
  })

  it('clears a pinned quest when the acquisition method changes', () => {
    const { rerender } = render(<AcquisitionGraph result={response} />)
    fireEvent.click(screen.getByRole('button', { name: /The Worst Job in the World, quest/ }))
    expect(screen.getByRole('heading', { name: task.name })).toBeDefined()
    const next = { ...response, acquisitionMethod: { ...craft, id: 'craft:2' }, nodes: response.nodes.map((node) => node.nodeType === 'Craft' ? { ...node, id: 'acquisition:craft:2', acquisition: { ...craft, id: 'craft:2' } } : node) }
    rerender(<AcquisitionGraph result={next} />)
    expect(screen.queryByRole('heading', { name: task.name })).toBeNull()
  })
})
