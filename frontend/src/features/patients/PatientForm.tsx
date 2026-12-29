import { useRef, useState, type FormEvent, type ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router-dom'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Field } from '@/components/ui/field'
import { dateOfBirthRange, fieldsOf, hasErrors, validate, type FormErrors, type FormValues } from './patientValues'
import type { PatientFields } from './patientsApi'
import { cn } from '@/lib/utils'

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
    <Card asChild className="flex flex-col gap-5 md:p-6">
      <form noValidate onSubmit={submit}>
        <fieldset disabled={saving} className="grid min-w-0 items-start gap-4 md:grid-cols-2">
          <Field label={t('patients.form.firstName')} error={errorFor('firstName')}>
            {(props) => <input {...props} {...bind('firstName')} dir="auto" />}
          </Field>
          <Field label={t('patients.form.lastName')} error={errorFor('lastName')}>
            {(props) => <input {...props} {...bind('lastName')} dir="auto" />}
          </Field>
          <Field label={t('patients.form.dateOfBirth')} error={errorFor('dateOfBirth')}>
            {(props) => (
              <input
                {...props}
                {...bind('dateOfBirth')}
                ref={dateInput}
                type="date"
                className={cn(props.className, 'focus-within:outline-3 focus-within:outline-offset-2 focus-within:outline-ink')}
                min={min}
                max={max}
              />
            )}
          </Field>
          <Field label={t('patients.form.sex')} error={errorFor('sex')}>
            {(props) => (
              <select {...props} {...bind('sex')}>
                <option value="" />
                {(['Female', 'Male'] as const).map((sex) => (
                  <option key={sex} value={sex}>
                    {t(`patients.sex.${sex}`)}
                  </option>
                ))}
              </select>
            )}
          </Field>
          <div className="min-w-0 md:col-span-2 md:max-w-[calc(50%-0.5rem)]">
            <Field label={t('patients.form.phone')} error={errorFor('phone')}>
              {(props) => <input {...props} {...bind('phone')} type="tel" dir="ltr" />}
            </Field>
          </div>
          <Field label={t('patients.allergies')} hint={t('patients.form.onePerLine')} error={errorFor('allergies')}>
            {(props) => <textarea {...props} {...bind('allergies')} dir="auto" rows={4} />}
          </Field>
          <Field
            label={t('patients.conditions')}
            hint={t('patients.form.onePerLine')}
            error={errorFor('chronicConditions')}
          >
            {(props) => <textarea {...props} {...bind('chronicConditions')} dir="auto" rows={4} />}
          </Field>
        </fieldset>
        {problem}
        <div className="flex flex-wrap gap-2.5">
          <Button type="submit" disabled={saving || unchanged}>
            {saving ? t('common.saving') : t('common.save')}
          </Button>
          {saving ? (
            <Button type="button" variant="second" disabled>
              {t('common.cancel')}
            </Button>
          ) : (
            <Button asChild variant="second">
              <Link to={cancelTo}>{t('common.cancel')}</Link>
            </Button>
          )}
        </div>
      </form>
    </Card>
  )
}
