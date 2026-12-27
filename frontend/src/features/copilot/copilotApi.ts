import { api } from '@/lib/api'

/** `summary` is null when the patient has no signed visits. */
export type PatientSummary = { summary: string | null; visitsUsed: number; model: string | null }

export type SoapDraft = {
  subjective: string
  objective: string
  assessment: string
  plan: string
  model: string
}

export const patientSummaryKey = (patientId: string) => ['patient-summary', patientId] as const

export const copilotApi = {
  summarize: (patientId: string) => api.post<PatientSummary>(`/patients/${patientId}/ai/summary`),
  draftSoap: (visitId: string) => api.post<SoapDraft>(`/visits/${visitId}/ai/soap-draft`),
}
