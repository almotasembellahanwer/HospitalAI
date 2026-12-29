import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useQueryClient } from '@tanstack/react-query'
import { Button } from '@/components/ui/button'
import { ErrorBox } from '@/components/ui/notice'
import { authApi, meKey, type Me } from '@/features/auth/authApi'
import { setLanguage, type Language } from '@/lib/i18n'
import { cn } from '@/lib/utils'

export function LanguageSwitcher({ persist, className }: { persist: boolean; className?: string }) {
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
    <div className={cn('flex flex-col items-end gap-2', className)}>
      <Button variant="second" onClick={change} disabled={pending} className="max-md:bg-white">
        {t(`language.${target}`)}
      </Button>
      {failed && <ErrorBox className="max-md:order-last max-md:basis-full">{t('language.changeFailed')}</ErrorBox>}
    </div>
  )
}
