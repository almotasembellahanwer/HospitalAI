import { api } from '@/lib/api'

export type PatientListItem = {
  id: string
  mrn: string
  firstName: string
  lastName: string
  dateOfBirth: string
  sex: 'Male' | 'Female'
}

export type Patient = PatientListItem & {
  phone: string | null
  allergies: string[]
  chronicConditions: string[]
}

export type PatientPage = { items: PatientListItem[]; page: number; pageSize: number; total: number }

export const patientsApi = {
  search: (search: string, page: number) =>
    api.get<PatientPage>(`/patients?${new URLSearchParams({ search, page: String(page) })}`),
  get: (id: string) => api.get<Patient>(`/patients/${id}`),
}
