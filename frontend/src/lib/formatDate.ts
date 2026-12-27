/** Formats a date-only value ("1990-03-04") as that calendar day, and a timestamp in local time. */
export function formatDate(value: string, language: string) {
  const dateOnly = /^\d{4}-\d{2}-\d{2}$/.test(value)
  return new Intl.DateTimeFormat(language, {
    dateStyle: 'medium',
    timeZone: dateOnly ? 'UTC' : undefined,
  }).format(new Date(value))
}
