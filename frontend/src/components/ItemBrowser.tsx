import { Fragment, useEffect, useMemo, useState } from 'react'
import { ApiClientError, getItemBrowser } from '../api/client'
import { errorMessage } from '../api/errorMessage'
import type { GameMode, ItemBrowserCategory, ItemBrowserEntry, ItemBrowserRequest, ItemBrowserResponse, ItemSearchEntry } from '../api/types'
import { formatCaliberLabel } from './caliberLabel'

type ItemBrowserProps = {
  gameMode: GameMode
  onClose: () => void
  onOpenAcquisition: (item: ItemSearchEntry) => void
  cardDetailId?: string | null
  onCardDetailChange?: (itemId: string | null) => void
}

const categories: [ItemBrowserCategory, string][] = [
  ['all', 'All Items'], ['ammo', 'Ammo'], ['armor-plates', 'Armor Plates'], ['wearable-armor', 'Wearable Armor'],
  ['helmets', 'Helmets'], ['headphones', 'Headphones'], ['weapons', 'Weapons'], ['weapon-mods', 'Weapon Mods'],
  ['medical', 'Medical'], ['food-drink', 'Food & Drink'], ['keys', 'Keys'], ['backpacks', 'Backpacks'],
  ['containers', 'Containers'], ['barter-items', 'Barter Items'], ['other', 'Other'],
]

const comparisonCategories = new Set<ItemBrowserCategory>(['ammo', 'armor-plates', 'wearable-armor', 'helmets', 'headphones', 'backpacks'])
const labels = Object.fromEntries(categories) as Record<ItemBrowserCategory, string>

type FilterState = Pick<ItemBrowserRequest, 'minDamage' | 'maxDamage' | 'minPenetration' | 'maxPenetration' | 'minArmorDamage' | 'maxArmorDamage' | 'minArmorClass' | 'maxArmorClass' | 'itemType' | 'minCapacity' | 'maxCapacity'>

const emptyFilters: FilterState = {}
const numberText = (value: number | undefined, suffix = '') => value === undefined ? '—' : `${value.toLocaleString()}${suffix}`
const signedNumberText = (value: number | undefined, suffix = '') => value === undefined ? '—' : `${value > 0 ? '+' : ''}${value.toLocaleString()}${suffix}`
const percentText = (value: number | undefined) => value === undefined ? '—' : `${(value * 100).toLocaleString()}%`
const signedEffectPercentText = (value: number) => `${value > 0 ? '+' : ''}${value.toLocaleString()}%`
const categoryText = (value: string) => labels[value as ItemBrowserCategory] ?? value.replaceAll('-', ' ')
const externalSizeText = (width?: number, height?: number, cells?: number) => width === undefined || height === undefined
  ? '—' : `${width}×${height}${cells === undefined ? '' : ` (${cells} cells)`}`

const cardSortOptions = (category: ItemBrowserCategory): [string, string][] => {
  const options: [string, string][] = [['name:asc', 'Alphabetical (A → Z)'], ['name:desc', 'Alphabetical (Z → A)']]
  if (category === 'food-drink') options.push(
    ['energy:desc', 'Energy (highest)'], ['energy:asc', 'Energy (lowest)'],
    ['hydration:desc', 'Hydration (highest)'], ['hydration:asc', 'Hydration (lowest)'])
  if (category === 'medical') options.push(
    ['hitpoints:desc', 'HP resource (highest)'], ['hitpoints:asc', 'HP resource (lowest)'],
    ['maxHealPerUse:desc', 'Max heal/use (highest)'], ['maxHealPerUse:asc', 'Max heal/use (lowest)'],
    ['uses:desc', 'Uses (highest)'], ['uses:asc', 'Uses (lowest)'], ['useTime:asc', 'Use time (fastest)'])
  return options
}

function acquisitionItem(item: ItemBrowserEntry): ItemSearchEntry {
  return { id: item.id, tarkovId: item.tarkovId, name: item.name, shortName: item.shortName, iconUrl: item.iconUrl,
    category: item.category, acquisitionMethodCount: item.acquisitionMethodCount, questPathCount: item.questPathCount,
    questGatedUnlockCount: item.questPathCount }
}

function AcquisitionAction({ item, onOpen }: { item: ItemBrowserEntry; onOpen: (item: ItemSearchEntry) => void }) {
  return item.hasAcquisitionData
    ? <button type="button" className="browser-acquisition-button" onClick={(event) => { event.stopPropagation(); onOpen(acquisitionItem(item)) }}>Open node graph <span aria-hidden="true">→</span></button>
    : <span className="no-acquisition">No acquisition data</span>
}

function DetailPanel({ item, onOpen, onClose }: { item: ItemBrowserEntry; onOpen: (item: ItemSearchEntry) => void; onClose?: () => void }) {
  const s = item.stats
  const details = ([
    ['Type', s.itemType ?? categoryText(item.category)], ['Caliber', item.category === 'ammo' ? '' : s.caliber ?? ''], ['Damage', numberText(s.damage)],
    ['Penetration', numberText(s.penetrationPower)], ['Armor damage', numberText(s.armorDamage)], ['Velocity', numberText(s.initialSpeed, ' m/s')],
    ['Armor class', numberText(s.armorClass)], ['Durability', numberText(s.durability)], ['Material', s.material ?? ''],
    ['Weight', numberText(s.weight, ' kg')], ['Blunt throughput', percentText(s.bluntThroughput)],
    ['Movement penalty', percentText(s.speedPenalty)], ['Turn penalty', percentText(s.turnPenalty)], ['Ergo penalty', percentText(s.ergoPenalty)],
    ['Ricochet X', numberText(s.ricochetX)], ['Ricochet Y', numberText(s.ricochetY)], ['Ricochet Z', numberText(s.ricochetZ)],
    ['Accuracy modifier', percentText(s.accuracyModifier)], ['Recoil modifier', percentText(s.recoilModifier)],
    ['Ergonomics', numberText(s.ergonomics)], ['Vertical recoil', numberText(s.recoilVertical)],
    ['Horizontal recoil', numberText(s.recoilHorizontal)], ['Use time', numberText(s.useTime, ' s')], ['Uses', numberText(s.uses)],
    ['Painkiller duration', numberText(s.painkillerDuration, ' s')], ['Medical HP', numberText(s.hitpoints)],
    ['Max heal per use', numberText(s.maxHealPerUse)], ['Light bleed cost', numberText(s.hpCostLightBleeding)],
    ['Heavy bleed cost', numberText(s.hpCostHeavyBleeding)], ['Restored limb health', s.minLimbHealth === undefined ? '' : `${s.minLimbHealth}–${s.maxLimbHealth ?? s.minLimbHealth}%`],
    ['Energy impact', signedNumberText(s.energyImpact)], ['Hydration impact', signedNumberText(s.hydrationImpact)],
    ['Energy', signedNumberText(s.energy)], ['Hydration', signedNumberText(s.hydration)], ['Units', numberText(s.units)],
    ['Capacity', numberText(s.capacity, ' slots')], ['External size', item.category === 'backpacks' ? externalSizeText(s.width, s.height, s.externalSize) : ''],
    ['Internal grid layout', s.gridDimensions ?? ''], ['Distance modifier', numberText(s.distanceModifier)], ['Ambient volume', numberText(s.ambientVolume)],
  ] satisfies [string, string][]).filter(([, value]) => value !== '' && value !== '—')
  const effectGroups = [
    ['positive', 'Positive effects'], ['negative', 'Negative effects'], ['other', 'Other effects'],
  ] as const
  return <section className="browser-detail" aria-label={`${item.name} details`}>
    {onClose && <button type="button" className="browser-detail-close" aria-label="Close item details" onClick={onClose}>×</button>}
    <div className="browser-detail-identity">{item.iconUrl && <img src={item.iconUrl} alt="" />}<div><span>{categoryText(item.category)}</span><h3>{item.name}</h3>{item.shortName && <small>{item.shortName}</small>}</div></div>
    {item.description && <p>{item.description}</p>}
    {details.length > 0 && <dl>{details.map(([label, value]) => <div key={label}><dt>{label}</dt><dd>{value}</dd></div>)}</dl>}
    {s.coverage.length > 0 && <p><strong>Coverage:</strong> {s.coverage.join(', ')}</p>}
    {s.cures.length > 0 && <p><strong>Cures:</strong> {s.cures.join(', ')}</p>}
    {s.effects.length > 0 && <div className="browser-effects">{effectGroups.map(([classification, heading]) => {
      const effects = s.effects.filter((effect) => effect.classification === classification)
      return effects.length > 0 && <section key={classification} className={`browser-effect-group ${classification}`}><h4>{heading}</h4><ul className="browser-effect-list">{effects.map((effect, index) => <li key={`${effect.name}-${index}`}><strong>{effect.name}</strong>{effect.value !== null && <span>{effect.percent ? signedEffectPercentText(effect.value) : signedNumberText(effect.value)}</span>}<small>{[
        effect.durationSeconds !== null ? `Duration: ${effect.durationSeconds}s` : null,
        effect.delaySeconds !== null ? `Delay: ${effect.delaySeconds}s` : null,
        effect.chance !== null && effect.chance !== 1 ? `Chance: ${(effect.chance * 100).toLocaleString()}%` : null,
      ].filter(Boolean).join(' · ')}</small></li>)}</ul></section>
    })}</div>}
    {s.effects.length === 0 && s.stimEffects.length > 0 && <div className="browser-effect-group other"><h4>Other effects</h4><ul className="browser-effect-list">{s.stimEffects.map((effect, index) => <li key={`${effect}-${index}`}>{effect}</li>)}</ul></div>}
    <div className="browser-detail-action"><AcquisitionAction item={item} onOpen={onOpen} /></div>
  </section>
}

function SortHeader({ label, field, sort, direction, onSort }: { label: string; field: string; sort: string; direction: 'asc' | 'desc'; onSort: (field: string) => void }) {
  return <button type="button" className="table-sort" onClick={() => onSort(field)}>{label}{sort === field ? <span aria-hidden="true"> {direction === 'asc' ? '↑' : '↓'}</span> : null}</button>
}

function RangeFilter({ label, minimum, maximum, onMinimum, onMaximum }: { label: string; minimum?: number; maximum?: number; onMinimum: (value?: number) => void; onMaximum: (value?: number) => void }) {
  const change = (callback: (value?: number) => void) => (event: React.ChangeEvent<HTMLInputElement>) => callback(event.target.value === '' ? undefined : Number(event.target.value))
  return <fieldset className="browser-range"><legend>{label}</legend><input aria-label={`${label} minimum`} type="number" placeholder="Min" value={minimum ?? ''} onChange={change(onMinimum)} /><span>–</span><input aria-label={`${label} maximum`} type="number" placeholder="Max" value={maximum ?? ''} onChange={change(onMaximum)} /></fieldset>
}

function CaliberFilter({ calibers, selected, onChange }: { calibers: string[]; selected: string[]; onChange: (values: string[]) => void }) {
  const summary = selected.length === 0 ? 'All' : selected.length === 1 ? formatCaliberLabel(selected[0]!) : `${selected.length} calibers`
  return <div className="browser-caliber-filter" role="group" aria-labelledby="ammo-caliber-label">
    <span id="ammo-caliber-label" className="browser-caliber-label">Caliber</span>
    <details>
      <summary aria-labelledby="ammo-caliber-label ammo-caliber-value"><span id="ammo-caliber-value">{summary}</span></summary>
      <div className="browser-caliber-menu">
        {calibers.length === 0 ? <span className="browser-caliber-empty">No caliber data</span> : <>
          <label className="browser-caliber-option"><input type="checkbox" checked={selected.length === 0} onChange={() => onChange([])} /><span>All</span></label>
          {calibers.map((caliber) => <label className="browser-caliber-option" key={caliber}><input type="checkbox" value={caliber} checked={selected.includes(caliber)} onChange={() => onChange(selected.includes(caliber) ? selected.filter((value) => value !== caliber) : [...selected, caliber])} /><span>{formatCaliberLabel(caliber)}</span></label>)}
        </>}
      </div>
    </details>
  </div>
}

function ComparisonTable({ response, expanded, onExpand, sort, direction, onSort, onOpen }: { response: ItemBrowserResponse; expanded: string | null; onExpand: (id: string) => void; sort: string; direction: 'asc' | 'desc'; onSort: (field: string) => void; onOpen: (item: ItemSearchEntry) => void }) {
  const category = response.category
  const commonName = <th><SortHeader label="Name" field="name" sort={sort} direction={direction} onSort={onSort} /></th>
  const acquisition = <th>Acquisition</th>
  let columns: React.ReactNode
  let cells: (item: ItemBrowserEntry) => React.ReactNode
  if (category === 'ammo') {
    columns = <>{commonName}<th><SortHeader label="Damage" field="damage" sort={sort} direction={direction} onSort={onSort} /></th><th><SortHeader label="Penetration" field="penetration" sort={sort} direction={direction} onSort={onSort} /></th><th><SortHeader label="Armor Damage" field="armorDamage" sort={sort} direction={direction} onSort={onSort} /></th><th><SortHeader label="Velocity" field="velocity" sort={sort} direction={direction} onSort={onSort} /></th><th><SortHeader label="Fragmentation" field="fragmentation" sort={sort} direction={direction} onSort={onSort} /></th>{acquisition}</>
    cells = (item) => <><td className="browser-name-cell">{item.iconUrl && <img src={item.iconUrl} alt="" />}<strong>{item.name}</strong></td><td>{numberText(item.stats.damage)}</td><td>{numberText(item.stats.penetrationPower)}</td><td>{numberText(item.stats.armorDamage)}</td><td>{numberText(item.stats.initialSpeed, ' m/s')}</td><td>{percentText(item.stats.fragmentationChance)}</td><td><AcquisitionAction item={item} onOpen={onOpen} /></td></>
  } else if (category === 'armor-plates') {
    columns = <>{commonName}<th><SortHeader label="Armor Class" field="armorClass" sort={sort} direction={direction} onSort={onSort} /></th><th><SortHeader label="Durability" field="durability" sort={sort} direction={direction} onSort={onSort} /></th><th><SortHeader label="Material" field="material" sort={sort} direction={direction} onSort={onSort} /></th><th><SortHeader label="Weight" field="weight" sort={sort} direction={direction} onSort={onSort} /></th><th>Blunt Throughput</th>{acquisition}</>
    cells = (item) => <><td className="browser-name-cell">{item.iconUrl && <img src={item.iconUrl} alt="" />}<strong>{item.name}</strong></td><td>{numberText(item.stats.armorClass)}</td><td>{numberText(item.stats.durability)}</td><td>{item.stats.material ?? '—'}</td><td>{numberText(item.stats.weight, ' kg')}</td><td>{percentText(item.stats.bluntThroughput)}</td><td><AcquisitionAction item={item} onOpen={onOpen} /></td></>
  } else if (category === 'wearable-armor') {
    columns = <>{commonName}<th><SortHeader label="Type" field="itemType" sort={sort} direction={direction} onSort={onSort} /></th><th><SortHeader label="Base Armor Class" field="armorClass" sort={sort} direction={direction} onSort={onSort} /></th><th><SortHeader label="Durability" field="durability" sort={sort} direction={direction} onSort={onSort} /></th><th><SortHeader label="Material" field="material" sort={sort} direction={direction} onSort={onSort} /></th><th><SortHeader label="Weight" field="weight" sort={sort} direction={direction} onSort={onSort} /></th><th><SortHeader label="Movement Penalty" field="speedPenalty" sort={sort} direction={direction} onSort={onSort} /></th><th><SortHeader label="Ergo Penalty" field="ergoPenalty" sort={sort} direction={direction} onSort={onSort} /></th>{acquisition}</>
    cells = (item) => <><td className="browser-name-cell">{item.iconUrl && <img src={item.iconUrl} alt="" />}<strong>{item.name}</strong></td><td>{item.stats.itemType ?? '—'}</td><td>{numberText(item.stats.armorClass)}</td><td>{numberText(item.stats.durability)}</td><td>{item.stats.material ?? '—'}</td><td>{numberText(item.stats.weight, ' kg')}</td><td>{percentText(item.stats.speedPenalty)}</td><td>{percentText(item.stats.ergoPenalty)}</td><td><AcquisitionAction item={item} onOpen={onOpen} /></td></>
  } else if (category === 'helmets') {
    columns = <>{commonName}<th><SortHeader label="Armor Class" field="armorClass" sort={sort} direction={direction} onSort={onSort} /></th><th><SortHeader label="Durability" field="durability" sort={sort} direction={direction} onSort={onSort} /></th><th><SortHeader label="Material" field="material" sort={sort} direction={direction} onSort={onSort} /></th><th>Ricochet</th><th>Coverage</th><th><SortHeader label="Weight" field="weight" sort={sort} direction={direction} onSort={onSort} /></th><th><SortHeader label="Blocks Headset" field="blocksHeadset" sort={sort} direction={direction} onSort={onSort} /></th>{acquisition}</>
    cells = (item) => <><td className="browser-name-cell">{item.iconUrl && <img src={item.iconUrl} alt="" />}<strong>{item.name}</strong></td><td>{numberText(item.stats.armorClass)}</td><td>{numberText(item.stats.durability)}</td><td>{item.stats.material ?? '—'}</td><td>{[item.stats.ricochetX, item.stats.ricochetY, item.stats.ricochetZ].some((value) => value !== undefined) ? [item.stats.ricochetX, item.stats.ricochetY, item.stats.ricochetZ].map((value) => numberText(value)).join(' / ') : '—'}</td><td>{item.stats.coverage.length > 0 ? item.stats.coverage.join(', ') : '—'}</td><td>{numberText(item.stats.weight, ' kg')}</td><td>{item.stats.blocksHeadset === undefined ? '—' : item.stats.blocksHeadset ? 'Yes' : 'No'}</td><td><AcquisitionAction item={item} onOpen={onOpen} /></td></>
  } else if (category === 'backpacks') {
    columns = <>{commonName}<th><SortHeader label="Capacity" field="capacity" sort={sort} direction={direction} onSort={onSort} /></th><th><SortHeader label="External Size" field="externalSize" sort={sort} direction={direction} onSort={onSort} /></th><th><SortHeader label="Weight" field="weight" sort={sort} direction={direction} onSort={onSort} /></th><th><SortHeader label="Movement Penalty" field="speedPenalty" sort={sort} direction={direction} onSort={onSort} /></th><th><SortHeader label="Ergo Penalty" field="ergoPenalty" sort={sort} direction={direction} onSort={onSort} /></th>{acquisition}</>
    cells = (item) => <><td className="browser-name-cell">{item.iconUrl && <img src={item.iconUrl} alt="" />}<strong>{item.name}</strong></td><td>{numberText(item.stats.capacity, ' slots')}</td><td>{externalSizeText(item.stats.width, item.stats.height, item.stats.externalSize)}</td><td>{numberText(item.stats.weight, ' kg')}</td><td>{percentText(item.stats.speedPenalty)}</td><td>{percentText(item.stats.ergoPenalty)}</td><td><AcquisitionAction item={item} onOpen={onOpen} /></td></>
  } else {
    columns = <>{commonName}<th><SortHeader label="Distance Modifier" field="distanceModifier" sort={sort} direction={direction} onSort={onSort} /></th><th>Ambient Volume</th><th><SortHeader label="Weight" field="weight" sort={sort} direction={direction} onSort={onSort} /></th>{acquisition}</>
    cells = (item) => <><td className="browser-name-cell">{item.iconUrl && <img src={item.iconUrl} alt="" />}<strong>{item.name}</strong></td><td>{numberText(item.stats.distanceModifier)}</td><td>{numberText(item.stats.ambientVolume)}</td><td>{numberText(item.stats.weight, ' kg')}</td><td><AcquisitionAction item={item} onOpen={onOpen} /></td></>
  }
  const columnCount = category === 'ammo' ? 7 : category === 'armor-plates' ? 7 : category === 'wearable-armor' ? 9 : category === 'helmets' ? 9 : category === 'backpacks' ? 7 : 5
  return <div className="browser-table-scroll"><table className="browser-table"><thead><tr>{columns}</tr></thead><tbody>{response.items.map((item) => <Fragment key={item.id}>
    <tr className={expanded === item.id ? 'expanded' : ''} tabIndex={0} aria-expanded={expanded === item.id} onClick={() => onExpand(item.id)} onKeyDown={(event) => { if (event.key === 'Enter' || event.key === ' ') { event.preventDefault(); onExpand(item.id) } }}>{cells(item)}</tr>
    {expanded === item.id && <tr className="browser-expanded-row"><td colSpan={columnCount}><DetailPanel item={item} onOpen={onOpen} /></td></tr>}
  </Fragment>)}</tbody></table></div>
}

function CardStats({ item }: { item: ItemBrowserEntry }) {
  const s = item.stats
  const values: string[] = []
  if (item.category === 'food-drink') {
    if (s.energy !== undefined) values.push(`${signedNumberText(s.energy)} Energy`)
    if (s.hydration !== undefined) values.push(`${signedNumberText(s.hydration)} Hydration`)
    if (s.units !== undefined) values.push(`${s.units} units`)
    return <div className="browser-card-stats">{values.map((value) => <span key={value}>{value}</span>)}</div>
  }
  if (item.category === 'medical') {
    if (s.itemType) values.push(s.itemType)
    if (s.hitpoints !== undefined) values.push(`${s.hitpoints} HP resource`)
    if (s.uses !== undefined) values.push(`${s.uses} uses`)
    if (s.useTime !== undefined) values.push(`${s.useTime}s use`)
    return <div className="browser-card-stats">{values.slice(0, 3).map((value) => <span key={value}>{value}</span>)}</div>
  }
  if (s.caliber) values.push(s.caliber)
  if (s.ergonomics !== undefined) values.push(`Ergo ${s.ergonomics}`)
  if (s.recoilVertical !== undefined) values.push(`V-recoil ${s.recoilVertical}`)
  if (s.recoilModifier !== undefined) values.push(`Recoil ${percentText(s.recoilModifier)}`)
  if (s.useTime !== undefined) values.push(`${s.useTime}s use`)
  if (s.uses !== undefined) values.push(`${s.uses} uses`)
  if (s.energy !== undefined) values.push(`Energy ${signedNumberText(s.energy)}`)
  if (s.hydration !== undefined) values.push(`Hydration ${signedNumberText(s.hydration)}`)
  if (s.capacity !== undefined) values.push(`Capacity ${s.capacity}`)
  if (s.weight !== undefined && values.length < 3) values.push(`${s.weight} kg`)
  return <div className="browser-card-stats">{values.slice(0, 3).map((value) => <span key={value}>{value}</span>)}</div>
}

export function ItemBrowser({ gameMode, onClose, onOpenAcquisition, cardDetailId, onCardDetailChange }: ItemBrowserProps) {
  const [category, setCategory] = useState<ItemBrowserCategory>('all')
  const [query, setQuery] = useState('')
  const [search, setSearch] = useState('')
  const [sort, setSort] = useState('name')
  const [direction, setDirection] = useState<'asc' | 'desc'>('asc')
  const [page, setPage] = useState(1)
  const [filters, setFilters] = useState<FilterState>(emptyFilters)
  const [selectedCalibers, setSelectedCalibers] = useState<string[]>([])
  const [response, setResponse] = useState<ItemBrowserResponse | null>(null)
  const [expanded, setExpanded] = useState<string | null>(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<ApiClientError | null>(null)
  const [retry, setRetry] = useState(0)

  useEffect(() => {
    const timeout = window.setTimeout(() => { setSearch(query.trim()); setPage(1) }, 250)
    return () => window.clearTimeout(timeout)
  }, [query])

  useEffect(() => {
    if (cardDetailId !== undefined) setExpanded(cardDetailId)
  }, [cardDetailId])

  useEffect(() => {
    const controller = new AbortController()
    setLoading(true); setError(null)
    void getItemBrowser({ gameMode, category, search, sort, direction, page, pageSize: 20, ...filters }, controller.signal).then((result) => {
      if (!controller.signal.aborted) setResponse(result)
    }).catch((reason: unknown) => {
      if (!controller.signal.aborted) setError(reason instanceof ApiClientError ? reason : new ApiClientError({ type: 'about:blank', title: 'Item Browser failed to load', status: 0, code: 'request_failed' }))
    }).finally(() => { if (!controller.signal.aborted) setLoading(false) })
    return () => controller.abort()
  }, [gameMode, category, search, sort, direction, page, filters, retry])

  const updateFilter = (name: keyof FilterState, value: string | number | boolean | undefined) => {
    setFilters((current) => ({ ...current, [name]: value === '' || value === undefined ? undefined : value })); setPage(1); setExpanded(null); onCardDetailChange?.(null)
  }
  const changeCategory = (next: ItemBrowserCategory) => {
    setCategory(next); setQuery(''); setSearch(''); setSort('name'); setDirection('asc'); setPage(1); setFilters(emptyFilters); setSelectedCalibers([]); setExpanded(null); onCardDetailChange?.(null)
  }
  const changeSort = (next: string) => {
    if (sort === next) setDirection((current) => current === 'asc' ? 'desc' : 'asc')
    else { setSort(next); setDirection(next === 'name' ? 'asc' : 'desc') }
    setPage(1)
  }
  const visibleResponse = useMemo(() => {
    if (!response || response.category !== 'ammo' || selectedCalibers.length === 0) return response
    const selected = new Set(selectedCalibers)
    const items = response.items.filter((item) => item.stats.caliber !== undefined && selected.has(item.stats.caliber))
    return { ...response, items, totalItems: items.length }
  }, [response, selectedCalibers])
  const selected = useMemo(() => visibleResponse?.items.find((item) => item.id === expanded) ?? null, [visibleResponse, expanded])
  const comparison = comparisonCategories.has(category)

  return <section className="item-browser" aria-busy={loading}>
    <header className="browser-heading"><div><button type="button" className="browser-back" onClick={onClose}>← Back to acquisition</button><h1>Items</h1><p>Browse and compare Escape from Tarkov items.</p></div></header>
    <nav className="browser-categories" aria-label="Item Browser categories">{categories.map(([value, label]) => <button type="button" key={value} aria-pressed={category === value} className={category === value ? 'active' : ''} onClick={() => changeCategory(value)}>{label}</button>)}</nav>
    <div className="browser-section-heading"><div><h2>{labels[category]}</h2><p>{comparison ? 'Compare item statistics. All matching items are shown.' : 'Browse items. Select a card for details.'}</p></div>{!comparison && <label className="browser-sort">Sort by<select value={`${sort}:${direction}`} onChange={(event) => { const [nextSort, nextDirection] = event.target.value.split(':'); setSort(nextSort); setDirection(nextDirection as 'asc' | 'desc'); setPage(1); setExpanded(null); onCardDetailChange?.(null) }}>{cardSortOptions(category).map(([value, label]) => <option key={value} value={value}>{label}</option>)}</select></label>}</div>
    <div className="browser-controls"><label className="browser-search"><span className="sr-only">Search this category</span><input type="search" value={query} onChange={(event) => { setQuery(event.target.value); setExpanded(null); onCardDetailChange?.(null) }} placeholder={`Search ${labels[category].toLowerCase()}…`} /></label>
      {category === 'ammo' && <><CaliberFilter calibers={response?.filters.calibers ?? []} selected={selectedCalibers} onChange={(values) => { setSelectedCalibers(values); setExpanded(null) }} /><RangeFilter label="Penetration" minimum={filters.minPenetration} maximum={filters.maxPenetration} onMinimum={(value) => updateFilter('minPenetration', value)} onMaximum={(value) => updateFilter('maxPenetration', value)} /><RangeFilter label="Damage" minimum={filters.minDamage} maximum={filters.maxDamage} onMinimum={(value) => updateFilter('minDamage', value)} onMaximum={(value) => updateFilter('maxDamage', value)} /><RangeFilter label="Armor Damage" minimum={filters.minArmorDamage} maximum={filters.maxArmorDamage} onMinimum={(value) => updateFilter('minArmorDamage', value)} onMaximum={(value) => updateFilter('maxArmorDamage', value)} /></>}
      {category === 'armor-plates' && <RangeFilter label="Armor Class" minimum={filters.minArmorClass} maximum={filters.maxArmorClass} onMinimum={(value) => updateFilter('minArmorClass', value)} onMaximum={(value) => updateFilter('maxArmorClass', value)} />}
      {category === 'wearable-armor' && <><label>Type<select value={filters.itemType ?? ''} onChange={(event) => updateFilter('itemType', event.target.value)}><option value="">All</option>{response?.filters.itemTypes.map((value) => <option key={value}>{value}</option>)}</select></label><RangeFilter label="Armor Class" minimum={filters.minArmorClass} maximum={filters.maxArmorClass} onMinimum={(value) => updateFilter('minArmorClass', value)} onMaximum={(value) => updateFilter('maxArmorClass', value)} /></>}
      {category === 'helmets' && <RangeFilter label="Armor Class" minimum={filters.minArmorClass} maximum={filters.maxArmorClass} onMinimum={(value) => updateFilter('minArmorClass', value)} onMaximum={(value) => updateFilter('maxArmorClass', value)} />}
      {category === 'backpacks' && <RangeFilter label="Capacity" minimum={filters.minCapacity} maximum={filters.maxCapacity} onMinimum={(value) => updateFilter('minCapacity', value)} onMaximum={(value) => updateFilter('maxCapacity', value)} />}
    </div>
    {error && <div className="inline-state error-state" role="alert"><p>{errorMessage(error)} <span className="error-code">({error.code})</span></p><button type="button" className="secondary-button" onClick={() => setRetry((value) => value + 1)}>Retry Item Browser</button></div>}
    {loading && !response && <p className="loading-state" role="status">Loading items…</p>}
    {visibleResponse && !error && <>{visibleResponse.items.length === 0 ? <p className="browser-empty" role="status">No items match these filters.</p> : comparison
      ? <ComparisonTable response={visibleResponse} expanded={expanded} onExpand={(id) => setExpanded((current) => current === id ? null : id)} sort={sort} direction={direction} onSort={changeSort} onOpen={onOpenAcquisition} />
      : <>{selected && <DetailPanel item={selected} onOpen={onOpenAcquisition} onClose={() => { setExpanded(null); onCardDetailChange?.(null) }} />}<div className="browser-card-grid">{visibleResponse.items.map((item) => <article key={item.id} className={`browser-card${expanded === item.id ? ' selected' : ''}`} onClick={() => { const next = expanded === item.id ? null : item.id; setExpanded(next); onCardDetailChange?.(next) }}><button type="button" className="browser-card-main" aria-expanded={expanded === item.id}>{item.iconUrl ? <img src={item.iconUrl} alt="" /> : <span className="browser-image-placeholder">?</span>}<span className="browser-card-copy"><strong>{item.name}</strong><small>{item.shortName ?? categoryText(item.category)}</small><CardStats item={item} /></span></button><AcquisitionAction item={item} onOpen={onOpenAcquisition} /></article>)}</div></>}
      <footer className="browser-results-footer"><span>{visibleResponse.totalItems.toLocaleString()} item{visibleResponse.totalItems === 1 ? '' : 's'}</span>{visibleResponse.presentation === 'cards' && visibleResponse.totalPages > 1 && <nav aria-label="Item Browser pages"><button type="button" disabled={page <= 1} onClick={() => { setPage((value) => value - 1); setExpanded(null); onCardDetailChange?.(null) }}>Previous</button><span>Page {visibleResponse.page} of {visibleResponse.totalPages}</span><button type="button" disabled={page >= visibleResponse.totalPages} onClick={() => { setPage((value) => value + 1); setExpanded(null); onCardDetailChange?.(null) }}>Next</button></nav>}</footer>
    </>}
  </section>
}
