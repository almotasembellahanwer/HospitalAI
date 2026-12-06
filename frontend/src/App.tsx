import { useTranslation } from 'react-i18next'
import { Route, Routes } from 'react-router-dom'
import { Button } from '@/components/ui/button'
import { setLanguage } from '@/lib/i18n'

function Home() {
  const { t } = useTranslation()
  return (
    <main className="ps-4 pe-4 pt-4">
      <h1 className="text-xl font-semibold">{t('app.title')}</h1>
      <p>{t('home.welcome')}</p>
      <Button variant="outline" onClick={() => setLanguage('ar')}>
        {t('language.ar')}
      </Button>
    </main>
  )
}

export default function App() {
  return (
    <Routes>
      <Route path="*" element={<Home />} />
    </Routes>
  )
}
