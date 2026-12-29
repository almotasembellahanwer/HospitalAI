const dayMs = 24 * 60 * 60 * 1000

function addMonths(year: number, month: number, day: number, months: number) {
  const lastDay = new Date(Date.UTC(year, month + months + 1, 0)).getUTCDate()
  return Date.UTC(year, month + months, Math.min(day, lastDay))
}

export function formatAge(dateOfBirth: string, now: Date, language: string) {
  const [year, month, day] = dateOfBirth.split('-').map(Number)
  const today = Date.UTC(now.getFullYear(), now.getMonth(), now.getDate())
  let months = (now.getFullYear() - year) * 12 + now.getMonth() - (month - 1)
  if (addMonths(year, month - 1, day, months) > today) months -= 1

  const format = (value: number, unit: 'year' | 'month' | 'day') =>
    new Intl.NumberFormat(language, { style: 'unit', unit, unitDisplay: 'long' }).format(value)

  if (months >= 12) return format(Math.floor(months / 12), 'year')
  if (months >= 1) return format(months, 'month')
  return format(Math.max(0, (today - Date.UTC(year, month - 1, day)) / dayMs), 'day')
}
