import { loyaltyLevelIcons } from './loyaltyLevelIcons'

export function LoyaltyLevelIcon({ level, className }: { level: number; className?: string }) {
  const src = loyaltyLevelIcons[level]
  if (!src) return null
  return <img src={src} alt={`Loyalty level ${level}`} className={className ?? 'loyalty-level-icon'} />
}
