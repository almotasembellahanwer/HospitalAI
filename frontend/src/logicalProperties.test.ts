import { readdirSync, readFileSync, statSync } from 'node:fs'
import path from 'node:path'
import { describe, expect, it } from 'vitest'

const physical =
  /(?<![\w-])-?(?:ml|mr|pl|pr|left|right|border-l|border-r|rounded-l|rounded-r|text-left|text-right|float-left|float-right)(?:-[\w./[\]%]+)?(?![\w-])/

const srcDir = path.resolve(import.meta.dirname)

function sourceFiles(dir: string): string[] {
  return readdirSync(dir).flatMap((name) => {
    const full = path.join(dir, name)
    if (statSync(full).isDirectory()) return sourceFiles(full)
    return /\.(tsx|css)$/.test(name) ? [full] : []
  })
}

function classTokens(content: string) {
  return [...content.matchAll(/(?:className|class)=(?:"([^"]*)"|\{`([^`]*)`\}|'([^']*)')|'([^'\n]*)'|"([^"\n]*)"/g)]
    .flatMap((m) => (m[1] ?? m[2] ?? m[3] ?? m[4] ?? m[5] ?? '').split(/\s+/))
    .filter(Boolean)
}

describe('logical CSS properties', () => {
  it('uses no physical direction utilities in src', () => {
    const offenders = sourceFiles(srcDir)
      .filter((file) => !file.endsWith('.test.ts') && !file.endsWith('.test.tsx'))
      .flatMap((file) =>
        classTokens(readFileSync(file, 'utf8'))
          .filter((token) => physical.test(token.replace(/^[\w-]+:/g, '')))
          .map((token) => `${path.relative(srcDir, file)}: ${token}`),
      )
    expect(offenders).toEqual([])
  })

  it('detects a physical utility', () => {
    expect(classTokens('<div className="ml-2 flex" />').some((t) => physical.test(t))).toBe(true)
    expect(classTokens('<div className="ms-2 ps-4" />').some((t) => physical.test(t))).toBe(false)
  })
})
