import { useId, type ReactNode } from 'react'
import { controlClass } from './controlClass'

type ControlProps = {
  id: string
  className: string
  'aria-invalid': boolean
  'aria-describedby': string | undefined
}

type Props = {
  label: string
  hint?: string
  error?: string
  children: (props: ControlProps) => ReactNode
}

export function Field({ label, hint, error, children }: Props) {
  const id = useId()
  const hintId = hint ? `${id}-hint` : undefined
  const errorId = error ? `${id}-error` : undefined
  const describedBy = [hintId, errorId].filter(Boolean).join(' ') || undefined
  return (
    <div className="flex min-w-0 flex-col gap-1.5">
      <label htmlFor={id} className="font-medium">
        {label}
      </label>
      {children({ id, className: controlClass, 'aria-invalid': error !== undefined, 'aria-describedby': describedBy })}
      {hint && (
        <span id={hintId} className="text-sm text-muted">
          {hint}
        </span>
      )}
      {error && (
        <span id={errorId} role="alert" className="text-sm font-medium text-danger-ink">
          {error}
        </span>
      )}
    </div>
  )
}
