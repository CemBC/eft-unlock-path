const caliberDiameters: Record<string, string> = {
  '1143': '11.43', '127': '12.7', '366': '.366', '46': '4.6', '545': '5.45', '556': '5.56',
  '57': '5.7', '58': '5.8', '68': '6.8', '762': '7.62', '784': '7.84', '86': '8.6', '93': '9.3',
}

export function formatCaliberLabel(raw: string) {
  const value = raw.startsWith('Caliber') ? raw.slice('Caliber'.length) : raw
  const parsed = /^(\d+)(x\d+)?(mm|g)?([A-Za-z].*)?$/.exec(value)
  if (!parsed) return value
  const [, diameter, dimensions = '', unit = '', suffix = ''] = parsed
  return `${caliberDiameters[diameter] ?? diameter}${dimensions}${unit}${suffix ? ` ${suffix}` : ''}`
}
