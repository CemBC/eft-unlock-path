import type { AcquisitionMethod } from '../api/types'

export function acquisitionTypeLabel(type: AcquisitionMethod['type']): string {
  switch (type) {
    case 'TraderSale': return 'Trader sale'
    case 'TraderBarter': return 'Trader barter'
    case 'Craft': return 'Craft'
    case 'QuestCompletionReward': return 'Quest reward'
    case 'QuestStartItem': return 'Provided at quest start'
  }
}

export function acquisitionLabel(method: AcquisitionMethod): string {
  return acquisitionTypeLabel(method.type)
}

export function acquisitionSummary(method: AcquisitionMethod): string {
  switch (method.type) {
    case 'TraderSale': return `${method.trader.name} · LL${method.minTraderLevel}${method.price === null ? '' : ` · ${method.price} ${method.currencyItem.shortName ?? method.currencyItem.name}`}`
    case 'TraderBarter': return `${method.trader.name} · LL${method.minTraderLevel} · ${method.costs.length} cost${method.costs.length === 1 ? '' : 's'}`
    case 'Craft': return `${method.station.name} · level ${method.stationLevel}`
    case 'QuestCompletionReward': return method.sourceTask.name
    case 'QuestStartItem': return method.sourceTask.name
  }
}

export function minimumPlayerLevel(value: number | null): string | null {
  return value !== null && value > 0 ? `Level ${value}` : null
}

export function traderRequirementLabel(type: string): string {
  if (type === 'level') return 'Loyalty level'
  if (type === 'reputation') return 'Reputation'
  return type.replace(/([a-z])([A-Z])/g, '$1 $2')
}
