import type { Patient, PatientFields } from './patientsApi'

export type FormValues = {
  firstName: string
  lastName: string
  dateOfBirth: string
  sex: string
  phone: string
  allergies: string
  chronicConditions: string
}

export type FormErrors = Partial<Record<keyof FormValues, string>>

const nameMaxLength = 100
const phonePattern = /^[0-9+\- ]{7,20}$/
const listMaxCount = 20
const listItemMaxLength = 100
const maxAgeYears = 120

export const emptyValues: FormValues = {
  firstName: '',
  lastName: '',
  dateOfBirth: '',
  sex: '',
  phone: '',
  allergies: '',
  chronicConditions: '',
}

export const valuesOf = (patient: Patient): FormValues => ({
  firstName: patient.firstName,
  lastName: patient.lastName,
  dateOfBirth: patient.dateOfBirth,
  sex: patient.sex,
  phone: patient.phone ?? '',
  allergies: patient.allergies.join('\n'),
  chronicConditions: patient.chronicConditions.join('\n'),
})

const linesOf = (text: string) =>
  text
    .split('\n')
    .map((line) => line.trim())
    .filter((line) => line !== '')

export const fieldsOf = (values: FormValues): PatientFields => ({
  firstName: values.firstName.trim(),
  lastName: values.lastName.trim(),
  dateOfBirth: values.dateOfBirth,
  sex: values.sex as PatientFields['sex'],
  phone: values.phone.trim() || null,
  allergies: linesOf(values.allergies),
  chronicConditions: linesOf(values.chronicConditions),
})

const isoDate = (year: number, month: number, day: number) =>
  [String(year).padStart(4, '0'), String(month).padStart(2, '0'), String(day).padStart(2, '0')].join('-')

export function dateOfBirthRange(now = new Date()) {
  const year = now.getFullYear()
  const month = now.getMonth() + 1
  const day = now.getDate()
  const lastDayOfMonthThen = new Date(year - maxAgeYears, month, 0).getDate()
  return {
    min: isoDate(year - maxAgeYears, month, Math.min(day, lastDayOfMonthThen)),
    max: isoDate(year, month, day),
  }
}

export function validate({ firstName, lastName, dateOfBirth, sex, phone, allergies, chronicConditions }: PatientFields) {
  const errors: FormErrors = {}
  const { min, max } = dateOfBirthRange()
  const nameError = (name: string) => {
    if (name === '') return 'patients.form.required'
    return name.length > nameMaxLength ? 'patients.form.nameTooLong' : undefined
  }
  const listError = (items: string[]) =>
    items.length > listMaxCount || items.some((item) => item.length > listItemMaxLength)
      ? 'patients.form.listInvalid'
      : undefined

  errors.firstName = nameError(firstName)
  errors.lastName = nameError(lastName)
  if (dateOfBirth === '') errors.dateOfBirth = 'patients.form.required'
  else if (dateOfBirth.length !== max.length || dateOfBirth < min || dateOfBirth > max)
    errors.dateOfBirth = 'patients.form.dateRange'
  if (!sex) errors.sex = 'patients.form.required'
  if (phone !== null && !phonePattern.test(phone)) errors.phone = 'patients.form.phoneInvalid'
  errors.allergies = listError(allergies)
  errors.chronicConditions = listError(chronicConditions)
  return errors
}

export const hasErrors = (errors: FormErrors) => Object.values(errors).some((error) => error !== undefined)
