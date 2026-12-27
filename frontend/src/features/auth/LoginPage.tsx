import { useEffect, useRef, useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Navigate, useLocation, useNavigate } from 'react-router-dom'
import { Button } from '@/components/ui/button'
import { LanguageSwitcher } from '@/components/LanguageSwitcher'
import { ApiError } from '@/lib/api'
import { errorMessage } from '@/lib/errorMessage'
import { homePath } from './authApi'
import { useLogin, useMe } from './useAuth'

type LocationState = { from?: string } | null

export function LoginPage() {
  const { t } = useTranslation()
  const navigate = useNavigate()
  const location = useLocation()
  const me = useMe()
  const login = useLogin()
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [errors, setErrors] = useState<{ email?: string; password?: string }>({})
  const [serverError, setServerError] = useState<string | null>(null)
  const mounted = useRef(true)

  useEffect(() => {
    mounted.current = true
    return () => {
      mounted.current = false
    }
  }, [])

  if (me.data) {
    const from = (location.state as LocationState)?.from
    return <Navigate to={from ?? homePath(me.data.role)} replace />
  }

  function submit(event: FormEvent) {
    event.preventDefault()
    if (login.isPending) return
    const next = {
      email: email.trim() === '' ? t('login.emailRequired') : undefined,
      password: password === '' ? t('login.passwordRequired') : undefined,
    }
    setErrors(next)
    setServerError(null)
    if (next.email || next.password) return
    login.mutate(
      { email: email.trim(), password },
      {
        onSuccess: (user) => {
          const from = (location.state as LocationState)?.from
          navigate(from ?? homePath(user.role), { replace: true })
        },
        onError: (error) => {
          if (!mounted.current) return
          const invalid = error instanceof ApiError && (error.status === 401 || error.status === 400)
          setServerError(invalid ? t('login.invalidCredentials') : errorMessage(t, error))
        },
      },
    )
  }

  return (
    <main className="mx-auto flex min-h-screen max-w-sm flex-col justify-center gap-4 p-4">
      <div className="flex justify-end">
        <LanguageSwitcher persist={false} />
      </div>
      <h1 className="text-xl font-semibold">{t('login.title')}</h1>
      <form noValidate onSubmit={submit} className="flex flex-col gap-3">
        <label className="flex flex-col gap-1">
          <span>{t('login.email')}</span>
          <input
            type="email"
            autoComplete="username"
            value={email}
            onChange={(e) => setEmail(e.target.value)}
            className="rounded border p-2"
          />
          {errors.email && <span role="alert">{errors.email}</span>}
        </label>
        <label className="flex flex-col gap-1">
          <span>{t('login.password')}</span>
          <input
            type="password"
            autoComplete="current-password"
            value={password}
            onChange={(e) => setPassword(e.target.value)}
            className="rounded border p-2"
          />
          {errors.password && <span role="alert">{errors.password}</span>}
        </label>
        {serverError && <p role="alert">{serverError}</p>}
        <Button type="submit" disabled={login.isPending}>
          {login.isPending ? t('login.submitting') : t('login.submit')}
        </Button>
      </form>
    </main>
  )
}
