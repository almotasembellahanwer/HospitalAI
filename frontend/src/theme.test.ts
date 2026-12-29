import { readFileSync } from 'node:fs'
import path from 'node:path'
import { describe, expect, it } from 'vitest'

const css = readFileSync(path.resolve(import.meta.dirname, 'index.css'), 'utf8')
const tokens: Record<string, string> = {
  white: '#ffffff',
  ...Object.fromEntries([...css.matchAll(/--color-([\w-]+):\s*(#[0-9a-f]{6});/gi)].map((m) => [m[1], m[2]])),
}

function luminance(token: string) {
  const hex = tokens[token]
  if (!hex) throw new Error(`No colour token "${token}" in index.css`)
  const [r, g, b] = [1, 3, 5].map((start) => {
    const channel = parseInt(hex.slice(start, start + 2), 16) / 255
    return channel <= 0.04045 ? channel / 12.92 : ((channel + 0.055) / 1.055) ** 2.4
  })
  return 0.2126 * r + 0.7152 * g + 0.0722 * b
}

function contrast(first: string, second: string) {
  const [light, dark] = [luminance(first), luminance(second)].sort((a, b) => b - a)
  return (light + 0.05) / (dark + 0.05)
}

const textPairs = [
  ['ink', 'ground'],
  ['ink', 'white'],
  ['ink', 'draft-pale'],
  ['ink', 'draft'],
  ['white', 'main'],
  ['deep', 'pale'],
  ['deep', 'white'],
  ['muted', 'white'],
  ['muted', 'ground'],
  ['muted', 'quiet'],
  ['muted', 'draft-pale'],
  ['label', 'main'],
  ['white', 'danger'],
  ['danger-ink', 'white'],
  ['danger-ink', 'ground'],
  ['danger-ink', 'error-pale'],
]

const nonTextPairs = [
  ['field', 'white'],
  ['field', 'ground'],
  ['ink', 'ground'],
  ['ink', 'white'],
  ['white', 'main'],
  ['danger', 'white'],
  ['deep', 'pale'],
  ['ink', 'draft'],
  ['muted', 'quiet'],
  ['main', 'white'],
  ['danger-ink', 'white'],
]

describe('colour contrast', () => {
  it.each(textPairs)('%s on %s is readable as text', (foreground, background) => {
    expect(contrast(foreground, background)).toBeGreaterThanOrEqual(4.5)
  })

  it.each(nonTextPairs)('%s stands out from %s as a border, icon or focus ring', (foreground, background) => {
    expect(contrast(foreground, background)).toBeGreaterThanOrEqual(3)
  })
})
