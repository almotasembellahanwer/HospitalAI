import { useId, useRef, useState, type FormEvent, type ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router-dom'
import { Button } from '@/components/ui/button'
import { dateOfBirthRange, fieldsOf, hasErrors, validate, type FormErrors, type FormValues } from './patientValues'
import type { PatientFields } from './patientsApi'

const inputClass = 'rounded border p-2'

type ControlProps = { id: string; 'aria-invalid': boolean; 'aria-describedby': string | undefined }

type FieldProps = {
  label: string
  hint?: string
  error?: string
  children: (props: ControlProps) => ReactNode
}

function Field({ label, hint, error, children }: FieldProps) {
  const id = useId()
  const hintId = hint ? `${id}-hint` : undefined
  const errorId = error ? `${id}-error` : undefined
  const describedBy = [hintId, errorId].filter(Boolean).join(' ') || undefined
  return (
    <div className="flex flex-col gap-1">
      <label htmlFor={id} className="font-medium">
        {label}
      </label>
      {children({ id, 'aria-invalid': error !== undefined, 'aria-describedby': describedBy })}
      {hint && (
        <span id={hintId} className="text-sm text-neutral-600">
          {hint}
        </span>
      )}
      {error && (
        <span id={errorId} role="alert">
          {error}
        </span>
      )}
    </div>
  )
}

type Props = {
  initial: FormValues
  unchangedIsSaved?: boolean
  cancelTo: string
  saving: boolean
  problem: ReactNode
  onSave: (fields: PatientFields, done: () => void) => void
}

export function PatientForm({ initial, unchangedIsSaved, cancelTo, saving, problem, onSave }: Props) {
  const { t } = useTranslation()
  const [values, setValues] = useState(initial)
  const [errors, setErrors] = useState<FormErrors>({})
  const submitted = useRef(false)
  const dateInput = useRef<HTMLInputElement>(null)

  const unchanged =
    unchangedIsSaved === true && JSON.stringify(fieldsOf(values)) === JSON.stringify(fieldsOf(initial))
  const { min, max } = dateOfBirthRange()

  const bind = (name: keyof FormValues) => ({
    value: values[name],
    onChange: (event: { target: { value: string } }) => setValues({ ...values, [name]: event.target.value }),
  })
  const errorFor = (name: keyof FormValues) => {
    const key = errors[name]
    return key && t(key)
  }

  function submit(event: FormEvent) {
    event.preventDefault()
    if (submitted.current) return
    const fields = fieldsOf(values)
    const next = validate(fields)
    if (dateInput.current?.validity.badInput) next.dateOfBirth = 'patients.form.dateRange'
    setErrors(next)
    if (hasErrors(next)) return
    submitted.current = true
    onSave(fields, () => {
      submitted.current = false
    })
  }

  return (
    <form noValidate onSubmit={submit} className="flex flex-col gap-4">
      <fieldset disabled={saving} className="flex flex-col gap-4">
        <Field label={t('patients.form.firstName')} error={errorFor('firstName')}>
          {(props) => <input {...props} {...bind('firstName')} dir="auto" className={inputClass} />}
        </Field>
        <Field label={t('patients.form.lastName')} error={errorFor('lastName')}>
          {(props) => <input {...props} {...bind('lastName')} dir="auto" className={inputClass} />}
        </Field>
        <Field label={t('patients.form.dateOfBirth')} error={errorFor('dateOfBirth')}>
          {(props) => (
            <input
              {...props}
              {...bind('dateOfBirth')}
              ref={dateInput}
              type="date"
              min={min}
              max={max}
              className={inputClass}
            />
          )}
        </Field>
        <Field label={t('patients.form.sex')} error={errorFor('sex')}>
          {(props) => (
            <select {...props} {...bind('sex')} className={inputClass}>
              <option value="" />
              {(['Female', 'Male'] as const).map((sex) => (
                <option key={sex} value={sex}>
                  {t(`patients.sex.${sex}`)}
                </option>
              ))}
            </select>
          )}
        </Field>
        <Field label={t('patients.form.phone')} error={errorFor('phone')}>
          {(props) => <input {...props} {...bind('phone')} type="tel" dir="ltr" className={inputClass} />}
        </Field>
        <Field label={t('patients.allergies')} hint={t('patients.form.onePerLine')} error={errorFor('allergies')}>
          {(props) => <textarea {...props} {...bind('allergies')} dir="auto" rows={4} className={inputClass} />}
        </Field>
        <Field
          label={t('patients.conditions')}
          hint={t('patients.form.onePerLine')}
          error={errorFor('chronicConditions')}
        >
          {(props) => <textarea {...props} {...bind('chronicConditions')} dir="auto" rows={4} className={inputClass} />}
        </Field>
      </fieldset>
      {problem}
      <div className="flex gap-2">
        <Button type="submit" disabled={saving || unchanged}>
          {saving ? t('common.saving') : t('common.save')}
        </Button>
        {saving ? (
          <Button type="button" variant="outline" disabled>
            {t('common.cancel')}
          </Button>
        ) : (
          <Button asChild variant="outline">
            <Link to={cancelTo}>{t('common.cancel')}</Link>
          </Button>
        )}
      </div>
    </form>
  )
}
