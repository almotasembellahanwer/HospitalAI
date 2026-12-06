import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useQueryClient } from '@tanstack/react-query'
import { Button } from '@/components/ui/button'
import { authApi, meKey, type Me } from '@/features/auth/authApi'
import { setLanguage, type Language } from '@/lib/i18n'

export function LanguageSwitcher({ persist }: { persist: boolean }) {
  const { t, i18n } = useTranslation()
  const queryClient = useQueryClient()
  const [failed, setFailed] = useState(false)
  const [pending, setPending] = useState(false)
  const current: Language = i18n.language === 'ar' ? 'ar' : 'en'
  const target: Language = current === 'ar' ? 'en' : 'ar'

  async function change() {
    if (pending || target === current) return
    setFailed(false)
    if (!persist) {
      await setLanguage(target)
      return
    }
    setPending(true)
    try {
      await authApi.setLanguage(target)
      queryClient.setQueryData<Me>(meKey, (me) => (me ? { ...me, preferredLanguage: target } : me))
      await setLanguage(target)
    } catch {
      setFailed(true)
    } finally {
      setPending(false)
    }
  }

  return (
    <div className="flex items-center gap-2">
      <Button variant="outline" onClick={change} disabled={pending}>
        {t(`language.${target}`)}
      </Button>
      {failed && <span role="alert">{t('language.changeFailed')}</span>}
    </div>
  )
}
