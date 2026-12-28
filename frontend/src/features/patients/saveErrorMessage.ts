import type { TFunction } from 'i18next'
import { ApiError } from '@/lib/api'
import { errorMessage } from '@/lib/errorMessage'

export function saveErrorMessage(t: TFunction, error: unknown) {
  if (error instanceof ApiError && error.status === 400) return t('patients.form.refused')
  return errorMessage(t, error)
}
