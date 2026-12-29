import { describe, expect, it } from 'vitest'
import { initials } from './initials'

describe('initials', () => {
  it('takes the first letters of both Latin names, capital', () => {
    expect(initials('Omar', 'Khalil')).toBe('OK')
    expect(initials(' mary ', 'collins')).toBe('MC')
    expect(initials('Élodie', 'Østberg')).toBe('ÉØ')
  })

  it.each([
    ['ليلى', 'حداد', 'ل'],
    ['ليلى', 'Haddad', 'ل'],
    ['Laila', 'حداد', 'L'],
    ['laila', 'حداد', 'L'],
  ])('takes one letter when a name is Arabic: %s %s', (firstName, lastName, expected) => {
    expect(initials(firstName, lastName)).toBe(expected)
  })
})
