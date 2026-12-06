import { useTranslation } from 'react-i18next'
import { NavLink, Outlet, useLocation, useNavigate } from 'react-router-dom'
import { Button } from '@/components/ui/button'
import { LanguageSwitcher } from '@/components/LanguageSwitcher'
import { useLogout } from '@/features/auth/useAuth'
import type { Role } from '@/features/auth/authApi'

export const navItems: Record<Role, { to: string; labelKey: string }[]> = {
  Doctor: [
    { to: '/', labelKey: 'nav.doctorHome' },
    { to: '/patients', labelKey: 'nav.patients' },
  ],
  Admin: [{ to: '/admin/ai-settings', labelKey: 'nav.aiSettings' }],
}

export function AppShell({ role }: { role: Role }) {
  const { t } = useTranslation()
  const navigate = useNavigate()
  const location = useLocation()
  const logout = useLogout()
  const forbidden = (location.state as { forbidden?: boolean } | null)?.forbidden === true

  function signOut() {
    logout.mutate(undefined, {
      onSettled: () => navigate('/login', { replace: true }),
    })
  }

  return (
    <div className="flex min-h-screen">
      <aside className="flex w-56 flex-col gap-4 border-e p-4">
        <span className="font-semibold">{t('app.title')}</span>
        <nav aria-label={t('nav.label')} className="flex flex-col gap-2">
          {navItems[role].map((item) => (
            <NavLink key={item.to} to={item.to} end>
              {t(item.labelKey)}
            </NavLink>
          ))}
        </nav>
        <div className="mt-auto flex flex-col gap-2">
          <LanguageSwitcher persist />
          <Button variant="outline" onClick={signOut}>
            {t('nav.logout')}
          </Button>
        </div>
      </aside>
      <main className="flex-1 p-4">
        {forbidden && <p role="alert">{t('errors.forbidden')}</p>}
        <Outlet />
      </main>
    </div>
  )
}
