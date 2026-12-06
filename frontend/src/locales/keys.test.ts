import { describe, expect, it } from 'vitest'
import en from './en.json'
import ar from './ar.json'

type Tree = { [key: string]: string | Tree }

function flatten(tree: Tree, prefix = ''): Record<string, string> {
  return Object.entries(tree).reduce<Record<string, string>>((acc, [key, value]) => {
    const path = prefix ? `${prefix}.${key}` : key
    if (typeof value === 'string') acc[path] = value
    else Object.assign(acc, flatten(value, path))
    return acc
  }, {})
}

const enKeys = flatten(en as Tree)
const arKeys = flatten(ar as Tree)

describe('locale key parity', () => {
  it('has every en key in ar', () => {
    const missing = Object.keys(enKeys).filter((key) => !(key in arKeys))
    expect(missing, `missing in ar.json: ${missing.join(', ')}`).toEqual([])
  })

  it('has every ar key in en', () => {
    const missing = Object.keys(arKeys).filter((key) => !(key in enKeys))
    expect(missing, `missing in en.json: ${missing.join(', ')}`).toEqual([])
  })

  it('has no empty values', () => {
    const empty = [...Object.entries(enKeys), ...Object.entries(arKeys)]
      .filter(([, value]) => value.trim() === '')
      .map(([key]) => key)
    expect(empty, `empty values: ${empty.join(', ')}`).toEqual([])
  })
})
