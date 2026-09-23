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
  const assembled = method.selectedItemRelation === 'AssembledPreset' ? ` · ${method.producedItem.name}` : ''
  switch (method.type) {
    case 'TraderSale': return `${method.trader.name}${method.price === null ? '' : ` · ${method.price} ${method.currencyItem.shortName ?? method.currencyItem.name}`}${assembled}`
    case 'TraderBarter': return `${method.trader.name} · ${method.costs.length} cost${method.costs.length === 1 ? '' : 's'}${assembled}`
    case 'Craft': return `${method.station.name} · level ${method.stationLevel}`
    case 'QuestCompletionReward': return method.sourceTask.name
    case 'QuestStartItem': return method.sourceTask.name
  }
}

export function minimumPlayerLevel(value: number | null): string | null {
  return value !== null && value > 0 ? `Level ${value}` : null
}

export function shouldDisplayRestock(value: number | null): value is number {
  return value !== null && value >= 0 && value <= 100
}

export function formatCraftDuration(durationSeconds: number): string {
  const total = Math.max(0, Math.floor(durationSeconds))
  const hours = Math.floor(total / 3600)
  const minutes = Math.floor((total % 3600) / 60)
  const seconds = total % 60
  const units: string[] = []
  if (hours > 0) units.push(`${hours}h`)
  if (minutes > 0) units.push(`${minutes}m`)
  if (seconds > 0) units.push(`${seconds}s`)
  return units.join(' ') || '0s'
}

export function traderRequirementLabel(type: string): string {
  if (type === 'level') return 'Loyalty level'
  if (type === 'reputation') return 'Reputation'
  return type.replace(/([a-z])([A-Z])/g, '$1 $2')
}
