import { api } from '@/lib/api'
import type { Language } from '@/lib/i18n'

export type Role = 'Doctor' | 'Admin'

export type Me = {
  id: string
  email: string
  fullName: string
  role: Role
  preferredLanguage: Language
}

export const meKey = ['me'] as const

export const homePath = (role: Role) => (role === 'Admin' ? '/admin/ai-settings' : '/')

export const authApi = {
  me: () => api.get<Me>('/auth/me'),
  login: (email: string, password: string) => api.post<Me | void>('/auth/login', { email, password }),
  logout: () => api.post<void>('/auth/logout'),
  setLanguage: (language: Language) => api.put<void>('/auth/me/language', { language }),
}
