import { useTranslation } from 'react-i18next'

export function AiSettingsPage() {
  const { t } = useTranslation()
  return <h1 className="text-xl font-semibold">{t('pages.aiSettings')}</h1>
}
