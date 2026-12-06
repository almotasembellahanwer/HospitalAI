import { describe, expect, it } from 'vitest'
import { ApiError } from './api'
import { errorMessage } from './errorMessage'
import en from '@/locales/en.json'

const t = ((key: string) => key.split('.').reduce<unknown>((o, k) => (o as Record<string, unknown>)[k], en)) as never

describe('errorMessage', () => {
  it('shows the forbidden message for a 403', () => {
    expect(errorMessage(t, new ApiError(403, 'Forbidden'))).toBe(en.errors.forbidden)
  })

  it('shows the generic message otherwise', () => {
    expect(errorMessage(t, new ApiError(500, 'x'))).toBe(en.login.failed)
  })
})
