import { beforeAll, beforeEach, describe, expect, it } from 'vitest'
import { initI18n, languageStorageKey, setLanguage, storedLanguage } from './i18n'

const html = () => document.documentElement

beforeAll(async () => {
  localStorage.clear()
  await initI18n()
})

beforeEach(async () => {
  await setLanguage('en')
})

describe('language switch', () => {
  it('sets rtl and ar for Arabic and ltr and en when switched back', async () => {
    await setLanguage('ar')
    expect(html().dir).toBe('rtl')
    expect(html().lang).toBe('ar')
    await setLanguage('en')
    expect(html().dir).toBe('ltr')
    expect(html().lang).toBe('en')
  })

  it('keeps the right dir when switching back and forth', async () => {
    await setLanguage('ar')
    await setLanguage('en')
    await setLanguage('ar')
    expect(html().dir).toBe('rtl')
  })

  it('falls back to en for an unknown language', async () => {
    await setLanguage('fr')
    expect(html().lang).toBe('en')
    expect(html().dir).toBe('ltr')
  })

  it('restores the stored language on reload', async () => {
    await setLanguage('ar')
    expect(localStorage.getItem(languageStorageKey)).toBe('ar')
    expect(storedLanguage()).toBe('ar')
    await initI18n()
    expect(html().dir).toBe('rtl')
    expect(html().lang).toBe('ar')
  })

  it('ignores an invalid stored value', () => {
    localStorage.setItem(languageStorageKey, 'zz')
    expect(storedLanguage()).toBe('en')
  })
})
