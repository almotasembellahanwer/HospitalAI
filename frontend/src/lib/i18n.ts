import i18n from 'i18next'
import { initReactI18next } from 'react-i18next'
import en from '@/locales/en.json'
import ar from '@/locales/ar.json'

export const supportedLanguages = ['en', 'ar'] as const
export type Language = (typeof supportedLanguages)[number]
export const languageStorageKey = 'hospitalai.language'

function normalize(language: string | null | undefined): Language {
  return supportedLanguages.includes(language as Language) ? (language as Language) : 'en'
}

function applyDocumentLanguage(language: Language) {
  document.documentElement.lang = language
  document.documentElement.dir = language === 'ar' ? 'rtl' : 'ltr'
}

export function storedLanguage(): Language {
  return normalize(localStorage.getItem(languageStorageKey))
}

export async function setLanguage(language: string) {
  const next = normalize(language)
  await i18n.changeLanguage(next)
  localStorage.setItem(languageStorageKey, next)
  applyDocumentLanguage(next)
}

export async function initI18n() {
  const language = storedLanguage()
  await i18n.use(initReactI18next).init({
    resources: { en: { translation: en }, ar: { translation: ar } },
    lng: language,
    fallbackLng: 'en',
    interpolation: { escapeValue: false },
  })
  applyDocumentLanguage(language)
  return i18n
}

export { i18n }
