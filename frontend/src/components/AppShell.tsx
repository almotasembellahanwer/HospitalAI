import { useTranslation } from 'react-i18next'
import { NavLink, Outlet, useLocation, useNavigate } from 'react-router-dom'
import { Brand } from '@/components/Brand'
import { Button } from '@/components/ui/button'
import { Icon, type IconName } from '@/components/ui/icons'
import { ErrorBox } from '@/components/ui/notice'
import { LanguageSwitcher } from '@/components/LanguageSwitcher'
import { useLogout, useMe } from '@/features/auth/useAuth'
import type { Role } from '@/features/auth/authApi'
import { cn } from '@/lib/utils'

export const navItems: Record<Role, { to: string; labelKey: string; icon: IconName }[]> = {
  Doctor: [
    { to: '/', labelKey: 'nav.doctorHome', icon: 'home' },
    { to: '/patients', labelKey: 'nav.patients', icon: 'people' },
  ],
  Admin: [{ to: '/admin/ai-settings', labelKey: 'nav.aiSettings', icon: 'spark' }],
}

export function AppShell({ role }: { role: Role }) {
  const { t } = useTranslation()
  const navigate = useNavigate()
  const location = useLocation()
  const logout = useLogout()
  const fullName = useMe().data?.fullName
  const forbidden = (location.state as { forbidden?: boolean } | null)?.forbidden === true

  function signOut() {
    logout.mutate(undefined, {
      onSettled: () => navigate('/login', { replace: true }),
    })
  }

  return (
    <div className="min-h-dvh px-[max(env(safe-area-inset-left),env(safe-area-inset-right))] md:flex">
      <aside className="flex flex-wrap items-center gap-2 px-4 pt-4 md:sticky md:top-0 md:h-dvh md:w-58 md:shrink-0 md:flex-col md:flex-nowrap md:items-stretch md:gap-6.5 md:overflow-y-auto md:bg-white md:py-6.5">
        <div className="flex-auto md:flex-none md:px-2">
          <Brand />
        </div>
        <nav
          aria-label={t('nav.label')}
          className="fixed inset-x-0 bottom-0 z-10 flex bg-white px-3 pt-2 pb-[calc(0.625rem+env(safe-area-inset-bottom))] shadow-bar md:static md:flex-col md:gap-1.5 md:p-0 md:shadow-none"
        >
          {navItems[role].map((item) => (
            <NavLink
              key={item.to}
              to={item.to}
              end={item.to === '/'}
              className={({ isActive }) =>
                cn(
                  'flex min-h-13 flex-1 flex-col items-center gap-0.5 rounded-xl text-[13px] hover:brightness-95 md:flex-none md:flex-row md:gap-3 md:px-2 md:py-[7px] md:text-base',
                  isActive ? 'font-semibold text-deep md:bg-pale' : 'text-muted md:hover:bg-quiet',
                )
              }
            >
              {({ isActive }) => (
                <>
                  <span
                    className={cn(
                      'grid h-8 w-11 shrink-0 place-items-center rounded-[10px] md:size-10 md:rounded-[11px]',
                      isActive ? 'bg-main text-white' : 'md:bg-quiet',
                    )}
                  >
                    <Icon name={item.icon} size={21} />
                  </span>
                  {t(item.labelKey)}
                </>
              )}
            </NavLink>
          ))}
        </nav>
        <div className="contents md:mt-auto md:flex md:flex-col md:gap-2">
          <div className="px-2 pb-1.5 max-md:hidden">
            <p className="line-clamp-2 font-semibold wrap-anywhere">
              <bdi>{fullName}</bdi>
            </p>
            <p className="text-sm text-muted">{t(`nav.roles.${role}`)}</p>
          </div>
          <LanguageSwitcher persist className="contents md:flex md:flex-col md:gap-2" />
          <Button variant="plain" onClick={signOut} className="text-danger-ink max-md:bg-white max-md:px-0 md:hover:bg-error-pale">
            <Icon name="out" size={18} />
            <span className="max-md:sr-only">{t('nav.logout')}</span>
          </Button>
        </div>
      </aside>
      <main
        onKeyUp={(event) => event.key === 'Tab' && (event.target as Element).scrollIntoView({ block: 'nearest' })}
        className="min-w-0 flex-1 px-4 pt-4 pb-[calc(6rem+env(safe-area-inset-bottom))] md:px-[clamp(1rem,2.5vw,2.125rem)] md:py-6.5"
      >
        {forbidden && <ErrorBox className="mb-4">{t('errors.forbidden')}</ErrorBox>}
        <Outlet />
      </main>
    </div>
  )
}
