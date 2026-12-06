import type { TFunction } from 'i18next'
import { ApiError } from './api'

export function errorMessage(t: TFunction, error: unknown) {
  if (error instanceof ApiError && error.status === 403) return t('errors.forbidden')
  return t('login.failed')
}
