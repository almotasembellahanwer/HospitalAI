import { describe, expect, it } from 'vitest'
import { formatAge } from './age'

const on = (year: number, month: number, day: number, hour = 12) => new Date(year, month - 1, day, hour)

describe('formatAge', () => {
  it.each([
    ['1961-04-12', on(2026, 12, 29), 'en', '65 years'],
    ['1994-09-03', on(2026, 12, 29), 'ar', '32 سنة'],
    ['2023-09-03', on(2026, 12, 29), 'ar', '3 سنوات'],
    ['2025-12-29', on(2026, 12, 29), 'en', '1 year'],
  ])('gives full years from 1 year: %s is %s', (dateOfBirth, now, language, age) => {
    expect(formatAge(dateOfBirth, now, language)).toBe(age)
  })

  it.each([
    ['2026-07-29', '5 months'],
    ['2026-07-30', '4 months'],
    ['2025-12-30', '11 months'],
    ['2026-11-29', '1 month'],
  ])('gives full months under 1 year: %s is %s', (dateOfBirth, age) => {
    expect(formatAge(dateOfBirth, on(2026, 12, 29), 'en')).toBe(age)
  })

  it.each([
    ['2026-12-17', '12 days'],
    ['2026-11-30', '29 days'],
    ['2026-12-29', '0 days'],
  ])('gives days under 1 month: %s is %s', (dateOfBirth, age) => {
    expect(formatAge(dateOfBirth, on(2026, 12, 29), 'en')).toBe(age)
  })

  it('counts the new age from the birthday itself', () => {
    expect(formatAge('1990-03-04', on(2026, 3, 3), 'en')).toBe('35 years')
    expect(formatAge('1990-03-04', on(2026, 3, 4, 0), 'en')).toBe('36 years')
  })

  it('takes 28 February as the birthday of 29 February in a normal year', () => {
    expect(formatAge('2000-02-29', on(2027, 2, 27), 'en')).toBe('26 years')
    expect(formatAge('2000-02-29', on(2027, 2, 28), 'en')).toBe('27 years')
    expect(formatAge('2000-02-29', on(2028, 2, 28), 'en')).toBe('27 years')
    expect(formatAge('2000-02-29', on(2028, 2, 29), 'en')).toBe('28 years')
  })

  it('ends a month on its last day when the day of birth is past it', () => {
    expect(formatAge('2027-01-31', on(2027, 2, 27), 'en')).toBe('27 days')
    expect(formatAge('2027-01-31', on(2027, 2, 28), 'en')).toBe('1 month')
  })

  it('uses the calendar day on the doctor computer, from its first to its last hour', () => {
    expect(formatAge('2026-12-28', on(2026, 12, 29, 0), 'en')).toBe('1 day')
    expect(formatAge('2026-12-28', on(2026, 12, 29, 23), 'en')).toBe('1 day')
  })

  it('never gives a negative age', () => {
    expect(formatAge('2026-12-30', on(2026, 12, 29), 'en')).toBe('0 days')
  })
})
