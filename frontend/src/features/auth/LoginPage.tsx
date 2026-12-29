import { useEffect, useRef, useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Navigate, useLocation, useNavigate } from 'react-router-dom'
import { Brand } from '@/components/Brand'
import { DoctorDrawing } from '@/components/DoctorDrawing'
import { LanguageSwitcher } from '@/components/LanguageSwitcher'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Field } from '@/components/ui/field'
import { ErrorBox } from '@/components/ui/notice'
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
    <main className="grid min-h-dvh place-items-center p-4 md:p-8">
      <div className="flex w-full max-w-md flex-col gap-4 md:max-w-4xl">
        <div className="flex flex-wrap items-center justify-between gap-x-4 gap-y-2">
          <Brand />
          <LanguageSwitcher persist={false} className="[&>button]:bg-white" />
        </div>
        <Card className="grid overflow-hidden p-0 md:grid-cols-2">
          <div className="min-w-0 p-5 sm:p-8 md:py-12">
            <h1 className="mb-6 text-[26px] leading-tight font-bold">{t('login.title')}</h1>
            <form noValidate onSubmit={submit} className="flex flex-col gap-4">
              <Field label={t('login.email')} error={errors.email}>
                {(control) => (
                  <input
                    {...control}
                    type="email"
                    autoComplete="username"
                    value={email}
                    onChange={(e) => setEmail(e.target.value)}
                  />
                )}
              </Field>
              <Field label={t('login.password')} error={errors.password}>
                {(control) => (
                  <input
                    {...control}
                    type="password"
                    autoComplete="current-password"
                    value={password}
                    onChange={(e) => setPassword(e.target.value)}
                  />
                )}
              </Field>
              {serverError && <ErrorBox>{serverError}</ErrorBox>}
              <Button type="submit" disabled={login.isPending} className="mt-2 min-h-12">
                {login.isPending ? t('login.submitting') : t('login.submit')}
              </Button>
            </form>
          </div>
          <div className="flex items-end justify-center bg-main px-6 pt-8 max-md:hidden">
            <DoctorDrawing className="w-full max-w-sm" />
          </div>
        </Card>
      </div>
    </main>
  )
}
