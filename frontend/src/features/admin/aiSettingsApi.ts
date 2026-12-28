import { api } from '@/lib/api'

export type AiProvider = { provider: string; available: boolean; models: string[] }
export type AiChoice = { provider: string; model: string }
export type AiSettings = AiChoice & { updatedById: string | null; updatedAt: string }

export const aiSettingsApi = {
  settings: () => api.get<AiSettings>('/admin/ai/settings'),
  providers: () => api.get<AiProvider[]>('/admin/ai/providers'),
  update: (choice: AiChoice) => api.put<void>('/admin/ai/settings', choice),
}
