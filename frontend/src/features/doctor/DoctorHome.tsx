import { useTranslation } from 'react-i18next'

export function DoctorHome() {
  const { t } = useTranslation()
  return <h1 className="text-xl font-semibold">{t('pages.doctorHome')}</h1>
}
