import { useEffect } from 'react'
import { useTranslation } from 'react-i18next'
import { Navigate, Outlet, useLocation } from 'react-router-dom'
import { AppShell } from '@/components/AppShell'
import { Loading } from '@/components/ui/notice'
import { homePath, type Role } from '@/features/auth/authApi'
import { useMe } from '@/features/auth/useAuth'
import { setLanguage } from '@/lib/i18n'

export function RequireAuth() {
  const { i18n } = useTranslation()
  const location = useLocation()
  const me = useMe()
  const preferred = me.data?.preferredLanguage

  useEffect(() => {
    if (preferred && preferred !== i18n.language) void setLanguage(preferred)
  }, [preferred, i18n.language])

  if (me.isPending) {
    return (
      <div className="grid min-h-dvh place-items-center p-4">
        <Loading />
      </div>
    )
  }
  if (!me.data) {
    return <Navigate to="/login" replace state={{ from: location.pathname + location.search }} />
  }
  return <AppShell role={me.data.role} />
}

export function RequireRole({ role }: { role: Role }) {
  const me = useMe()
  if (!me.data) return null
  if (me.data.role !== role) return <Navigate to={homePath(me.data.role)} replace state={{ forbidden: true }} />
  return <Outlet />
}

export function HomeRedirect() {
  const me = useMe()
  if (!me.data) return null
  return <Navigate to={homePath(me.data.role)} replace />
}
