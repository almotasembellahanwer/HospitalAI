import { api } from '@/lib/api'

export type PatientListItem = {
  id: string
  mrn: string
  firstName: string
  lastName: string
  dateOfBirth: string
  sex: 'Male' | 'Female'
}

export type PatientFields = Omit<PatientListItem, 'id' | 'mrn'> & {
  phone: string | null
  allergies: string[]
  chronicConditions: string[]
}

export type Patient = PatientListItem & PatientFields & { version: number }

export type PatientPage = { items: PatientListItem[]; page: number; pageSize: number; total: number }

export const patientListKey = ['patients'] as const
export const patientKey = (id: string) => ['patient', id] as const
export const patientEditKey = (id: string) => ['patient-edit', id] as const

export const patientsApi = {
  search: (search: string, page: number) =>
    api.get<PatientPage>(`/patients?${new URLSearchParams({ search, page: String(page) })}`),
  get: (id: string) => api.get<Patient>(`/patients/${id}`),
  create: (fields: PatientFields) => api.post<{ id: string }>('/patients', fields),
  update: (id: string, version: number, fields: PatientFields) =>
    api.put<void>(`/patients/${id}`, { version, ...fields }),
}
