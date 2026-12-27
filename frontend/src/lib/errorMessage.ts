import type { TFunction } from 'i18next'
import { ApiError } from './api'

export function errorMessage(t: TFunction, error: unknown) {
  if (error instanceof ApiError && error.status === 403) return t('errors.forbidden')
  if (error instanceof ApiError && error.status === 404) return t('errors.notFound')
  if (error instanceof ApiError && error.code === 'ai_jobs.too_many') return t('copilot.tooMany')
  if (error instanceof ApiError && error.status === 429) return t('errors.tooManyRequests')
  if (error instanceof ApiError && error.code === 'ai_unavailable') return t('copilot.unavailable')
  return t('login.failed')
}
