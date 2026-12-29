import type { ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { cn } from '@/lib/utils'
import { Icon } from './icons'

type ErrorBoxProps = { children: ReactNode; action?: ReactNode; className?: string }

export function ErrorBox({ children, action, className }: ErrorBoxProps) {
  return (
    <div
      role="alert"
      className={cn('flex flex-wrap items-center gap-3 rounded-xl bg-error-pale px-4 py-3 text-danger-ink', className)}
    >
      <div className="flex min-w-0 flex-1 basis-56 items-start gap-2.5">
        <Icon name="alert" className="mt-0.5" />
        <p className="min-w-0 font-medium wrap-anywhere">{children}</p>
      </div>
      {action}
    </div>
  )
}

export function Loading({ children, className }: { children?: ReactNode; className?: string }) {
  const { t } = useTranslation()
  return (
    <p role="status" className={cn('flex items-center gap-2.5 text-muted', className)}>
      <Icon name="spinner" className="animate-spin" />
      <span className="min-w-0">{children ?? t('errors.loading')}</span>
    </p>
  )
}
