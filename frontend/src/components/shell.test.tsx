import { cleanup, fireEvent, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import { setUnauthenticatedHandler } from '@/lib/api'
import { initI18n, languageStorageKey, setLanguage } from '@/lib/i18n'
import { admin, createBackend, doctor, renderApp } from '@/test/harness'

beforeAll(async () => {
  await initI18n()
})

beforeEach(async () => {
  localStorage.clear()
  await setLanguage('en')
})

afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
  setUnauthenticatedHandler(() => {})
})

const nav = () => screen.getByRole('navigation')

function adminBackend() {
  const backend = createBackend(admin)
  backend.routes['GET /api/admin/ai/settings'] = () =>
    Response.json({ provider: 'unsloth', model: 'm', updatedById: null, updatedAt: '2026-06-15T12:00:00Z' })
  backend.routes['GET /api/admin/ai/providers'] = () =>
    Response.json([{ provider: 'unsloth', available: true, models: ['m'] }])
  return backend
}

const languageCalls = (calls: { method: string; path: string }[]) =>
  calls.filter((c) => c.method === 'PUT' && c.path === '/api/auth/me/language')

describe('sidebar by role', () => {
  it('shows doctor items only to a Doctor', async () => {
    createBackend(doctor)
    renderApp('/')
    await screen.findByRole('heading', { name: 'Doctor home' })
    expect(nav().textContent).toContain('Patients')
    expect(nav().textContent).not.toContain('AI settings')
  })

  it('shows admin items only to an Admin', async () => {
    adminBackend()
    renderApp('/admin/ai-settings')
    await screen.findByRole('heading', { name: 'AI settings' })
    expect(nav().textContent).toContain('AI settings')
    expect(nav().textContent).not.toContain('Patients')
  })

  it('shows the new role sidebar after another user logs in on the same browser', async () => {
    const backend = adminBackend()
    backend.session = doctor
    backend.routes['POST /api/auth/login'] = () => {
      backend.session = admin
      return new Response(null, { status: 204 })
    }
    renderApp('/')
    await screen.findByRole('heading', { name: 'Doctor home' })
    backend.session = null
    fireEvent.click(screen.getByRole('button', { name: 'Sign out' }))
    await screen.findByLabelText('Email')
    fireEvent.change(screen.getByLabelText('Email'), { target: { value: 'admin@x.com' } })
    fireEvent.change(screen.getByLabelText('Password'), { target: { value: 'pw' } })
    fireEvent.click(screen.getByRole('button', { name: 'Sign in' }))
    await screen.findByRole('heading', { name: 'AI settings' })
    expect(nav().textContent).not.toContain('Patients')
  })
})

describe('role-gated routes', () => {
  it('redirects a Doctor opening an admin URL to the Doctor home with a notice', async () => {
    createBackend(doctor)
    renderApp('/admin/ai-settings')
    expect(await screen.findByRole('heading', { name: 'Doctor home' })).toBeTruthy()
    expect(screen.getByText('You do not have access to this page.')).toBeTruthy()
  })

  it('redirects an Admin opening a Doctor page to the AI settings page with a notice', async () => {
    adminBackend()
    renderApp('/patients')
    expect(await screen.findByRole('heading', { name: 'AI settings' })).toBeTruthy()
    expect(screen.getByText('You do not have access to this page.')).toBeTruthy()
  })

  it('sends an unknown path to the role home', async () => {
    adminBackend()
    renderApp('/nowhere')
    expect(await screen.findByRole('heading', { name: 'AI settings' })).toBeTruthy()
  })
})

describe('language switcher', () => {
  it('offers the other language in both directions and flips dir at once', async () => {
    const backend = createBackend(doctor)
    renderApp('/')
    await screen.findByRole('heading', { name: 'Doctor home' })
    fireEvent.click(screen.getByRole('button', { name: 'Arabic' }))
    await waitFor(() => expect(document.documentElement.dir).toBe('rtl'))
    expect(document.documentElement.lang).toBe('ar')
    expect(languageCalls(backend.calls)).toHaveLength(1)
    expect(languageCalls(backend.calls)[0]).toMatchObject({ body: { language: 'ar' } } as never)
    fireEvent.click(await screen.findByRole('button', { name: 'الإنجليزية' }))
    await waitFor(() => expect(document.documentElement.dir).toBe('ltr'))
    expect(document.documentElement.lang).toBe('en')
    fireEvent.click(await screen.findByRole('button', { name: 'Arabic' }))
    await waitFor(() => expect(document.documentElement.dir).toBe('rtl'))
    expect(languageCalls(backend.calls)).toHaveLength(3)
  })

  it('keeps the previous language and shows an error when the request fails', async () => {
    const backend = createBackend(doctor)
    backend.routes['PUT /api/auth/me/language'] = () => Response.json({ title: 'boom' }, { status: 500 })
    renderApp('/')
    await screen.findByRole('heading', { name: 'Doctor home' })
    fireEvent.click(screen.getByRole('button', { name: 'Arabic' }))
    expect(await screen.findByText('Could not change the language. Try again.')).toBeTruthy()
    expect(document.documentElement.lang).toBe('en')
  })

  it('uses me.preferredLanguage after reload', async () => {
    createBackend({ ...doctor, preferredLanguage: 'ar' })
    renderApp('/')
    await waitFor(() => expect(document.documentElement.dir).toBe('rtl'))
    expect(await screen.findByRole('heading', { name: 'الصفحة الرئيسية للطبيب' })).toBeTruthy()
  })

  it('switches locally on the login page without a PUT', async () => {
    const backend = createBackend(null)
    renderApp('/login')
    fireEvent.click(await screen.findByRole('button', { name: 'Arabic' }))
    await waitFor(() => expect(document.documentElement.dir).toBe('rtl'))
    expect(localStorage.getItem(languageStorageKey)).toBe('ar')
    expect(languageCalls(backend.calls)).toHaveLength(0)
  })

  it('lets the saved preference win after login', async () => {
    const backend = createBackend(null)
    backend.routes['POST /api/auth/login'] = () => {
      backend.session = { ...doctor, preferredLanguage: 'en' }
      return new Response(null, { status: 204 })
    }
    renderApp('/login')
    fireEvent.click(await screen.findByRole('button', { name: 'Arabic' }))
    await screen.findByLabelText('البريد الإلكتروني')
    fireEvent.change(screen.getByLabelText('البريد الإلكتروني'), { target: { value: 'doc@x.com' } })
    fireEvent.change(screen.getByLabelText('كلمة المرور'), { target: { value: 'pw' } })
    fireEvent.click(screen.getByRole('button', { name: 'تسجيل الدخول' }))
    await screen.findByRole('heading', { name: 'Doctor home' })
    expect(document.documentElement.lang).toBe('en')
  })
})
