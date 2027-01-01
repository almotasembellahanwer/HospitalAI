import { runAiJob, type OnAiJobProgress } from './aiJobs'

/** `summary` is null when the patient has no signed visits. */
export type PatientSummary = { summary: string | null; visitsUsed: number; model: string | null }

export type SoapDraft = {
  subjective: string
  objective: string
  assessment: string
  plan: string
  model: string
}

export type AnswerSource = {
  number: number
  visitId: string
  date: string
  section: 'Subjective' | 'Objective' | 'Assessment' | 'Plan'
  text: string
}

export type PatientAnswer = {
  answer: string | null
  visitsSearched: number
  model: string | null
  sources: AnswerSource[]
}

export const patientSummaryKey = (patientId: string) => ['patient-summary', patientId] as const

export const copilotApi = {
  summarize: (patientId: string, refresh: boolean, onProgress?: OnAiJobProgress) =>
    runAiJob<PatientSummary>(`/patients/${patientId}/ai/summary${refresh ? '?refresh=true' : ''}`, onProgress),
  ask: (patientId: string, question: string, onProgress?: OnAiJobProgress) =>
    runAiJob<PatientAnswer>(`/patients/${patientId}/ai/questions`, onProgress, { question }),
  draftSoap: (visitId: string, onProgress?: OnAiJobProgress) =>
    runAiJob<SoapDraft>(`/visits/${visitId}/ai/soap-draft`, onProgress),
}
