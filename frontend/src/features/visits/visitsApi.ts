import { api } from '@/lib/api'

export type VisitStatus = 'Draft' | 'Signed'

export type VisitListItem = {
  id: string
  doctorId: string
  assessment: string
  status: VisitStatus
  createdAt: string
  signedAt: string | null
}

export type VisitText = {
  rawNotes: string
  subjective: string
  objective: string
  assessment: string
  plan: string
}

export type Visit = VisitText & {
  id: string
  patientId: string
  doctorId: string
  status: VisitStatus
  aiDrafted: boolean
  aiModel: string | null
  createdAt: string
  signedAt: string | null
  version: number
}

export const patientVisitsKey = (patientId: string) => ['patient-visits', patientId] as const

export const visitsApi = {
  list: (patientId: string) => api.get<VisitListItem[]>(`/patients/${patientId}/visits`),
  get: (id: string) => api.get<Visit>(`/visits/${id}`),
  create: (patientId: string) => api.post<{ id: string }>('/visits', { patientId }),
  update: (id: string, version: number, text: VisitText, aiModel: string | null) =>
    api.put<void>(`/visits/${id}`, { version, ...text, aiModel }),
  sign: (id: string, version: number) => api.post<void>(`/visits/${id}/sign`, { version }),
}
