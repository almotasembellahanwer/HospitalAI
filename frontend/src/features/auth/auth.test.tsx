import { cleanup, fireEvent, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import { setUnauthenticatedHandler } from '@/lib/api'
import { initI18n, setLanguage } from '@/lib/i18n'
import { admin, createBackend, doctor, renderApp, type Backend } from '@/test/harness'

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

const unauthorized = () => Response.json({ title: 'Unauthorized', detail: 'Email or password is incorrect.' }, { status: 401 })

function loginRoutes(backend: Backend, user = doctor, outcome?: () => Response | Promise<Response>) {
  backend.routes['POST /api/auth/login'] =
    outcome ??
    (() => {
      backend.session = user
      return new Response(null, { status: 204 })
    })
}

const type = async (label: string, value: string) =>
  fireEvent.change(await screen.findByLabelText(label), { target: { value } })

const submit = () => fireEvent.click(screen.getByRole('button', { name: 'Sign in' }))

const loginCalls = (backend: Backend) => backend.calls.filter((c) => c.path === '/api/auth/login')

describe('login form', () => {
  it('redirects to the home route after valid credentials', async () => {
    const backend = createBackend(null)
    loginRoutes(backend)
    renderApp('/login')
    await type('Email', 'doc@x.com')
    await type('Password', 'pw')
    submit()
    expect(await screen.findByRole('heading', { name: 'Doctor home' })).toBeTruthy()
  })

  it('shows the invalid-credentials message and stays on the form', async () => {
    const backend = createBackend(null)
    loginRoutes(backend, doctor, unauthorized)
    renderApp('/login')
    await type('Email', 'doc@x.com')
    await type('Password', 'bad')
    submit()
    expect(await screen.findByText('Email or password is incorrect.')).toBeTruthy()
    expect(screen.queryByText('Unauthorized')).toBeNull()
    expect(screen.getByLabelText('Email')).toBeTruthy()
  })

  it('shows the same message for an inactive user', async () => {
    const backend = createBackend(null)
    loginRoutes(backend, doctor, unauthorized)
    renderApp('/login')
    await type('Email', 'off@x.com')
    await type('Password', 'pw')
    submit()
    expect(await screen.findByText('Email or password is incorrect.')).toBeTruthy()
  })

  it('does not redirect on a login 401 even from a protected path', async () => {
    const backend = createBackend(null)
    loginRoutes(backend, doctor, unauthorized)
    renderApp('/patients')
    await type('Email', 'a@x.com')
    await type('Password', 'bad')
    submit()
    await screen.findByText('Email or password is incorrect.')
    expect(screen.getByLabelText('Email')).toBeTruthy()
  })

  it('sends one request for a double click', async () => {
    const backend = createBackend(null)
    loginRoutes(backend)
    renderApp('/login')
    await type('Email', 'doc@x.com')
    await type('Password', 'pw')
    submit()
    fireEvent.submit(screen.getByLabelText('Email').closest('form')!)
    await screen.findByRole('heading', { name: 'Doctor home' })
    expect(loginCalls(backend)).toHaveLength(1)
  })

  it('shows inline errors and sends nothing for empty fields', async () => {
    const backend = createBackend(null)
    renderApp('/login')
    await waitFor(() => expect(backend.calls.length).toBeGreaterThan(0))
    submit()
    expect(await screen.findByText('Email is required')).toBeTruthy()
    expect(screen.getByText('Password is required')).toBeTruthy()
    expect(loginCalls(backend)).toHaveLength(0)
  })

  it('shows the server validation message for a malformed email', async () => {
    const backend = createBackend(null)
    loginRoutes(backend, doctor, () => Response.json({ title: 'Bad Request', detail: 'invalid' }, { status: 400 }))
    renderApp('/login')
    await type('Email', 'not-an-email')
    await type('Password', 'pw')
    submit()
    expect(await screen.findByText('Email or password is incorrect.')).toBeTruthy()
  })

  it('shows a generic message on a 5xx and keeps the form usable', async () => {
    const backend = createBackend(null)
    loginRoutes(backend, doctor, () => Response.json({ title: 'Server error' }, { status: 500 }))
    renderApp('/login')
    await type('Email', 'doc@x.com')
    await type('Password', 'pw')
    submit()
    expect(await screen.findByText('Something went wrong. Try again.')).toBeTruthy()
    const button = screen.getByRole('button', { name: 'Sign in' }) as HTMLButtonElement
    expect(button.disabled).toBe(false)
  })

  it('says to wait after too many sign-in attempts', async () => {
    const backend = createBackend(null)
    loginRoutes(backend, doctor, () => Response.json({ code: 'rate_limited' }, { status: 429 }))
    renderApp('/login')
    await type('Email', 'doc@x.com')
    await type('Password', 'pw')
    submit()
    expect(await screen.findByText('Too many attempts. Wait a few minutes and try again.')).toBeTruthy()
  })

  it('shows a generic message on a network failure', async () => {
    const backend = createBackend(null)
    loginRoutes(backend, doctor, () => {
      throw new TypeError('network')
    })
    renderApp('/login')
    await type('Email', 'doc@x.com')
    await type('Password', 'pw')
    submit()
    expect(await screen.findByText('Something went wrong. Try again.')).toBeTruthy()
  })

  it('does not update state after unmount mid-submit', async () => {
    const backend = createBackend(null)
    let release: (r: Response) => void = () => {}
    loginRoutes(backend, doctor, () => new Promise<Response>((resolve) => (release = resolve)))
    const error = vi.spyOn(console, 'error').mockImplementation(() => {})
    const view = renderApp('/login')
    await type('Email', 'doc@x.com')
    await type('Password', 'pw')
    submit()
    await waitFor(() => expect(loginCalls(backend)).toHaveLength(1))
    view.unmount()
    release(unauthorized())
    await new Promise((r) => setTimeout(r, 20))
    expect(error).not.toHaveBeenCalled()
    error.mockRestore()
  })

  it('renders the form in Arabic with rtl', async () => {
    createBackend(null)
    renderApp('/login')
    fireEvent.click(await screen.findByRole('button', { name: 'Arabic' }))
    expect(await screen.findByLabelText('البريد الإلكتروني')).toBeTruthy()
    expect(document.documentElement.dir).toBe('rtl')
    fireEvent.click(screen.getByRole('button', { name: 'تسجيل الدخول' }))
    expect(await screen.findByText('البريد الإلكتروني مطلوب')).toBeTruthy()
  })

  it('redirects a logged-in visitor away from /login', async () => {
    createBackend(doctor)
    renderApp('/login')
    expect(await screen.findByRole('heading', { name: 'Doctor home' })).toBeTruthy()
  })

  it('returns to the kept path after login', async () => {
    const backend = createBackend(null)
    loginRoutes(backend)
    renderApp('/patients')
    await type('Email', 'doc@x.com')
    await type('Password', 'pw')
    submit()
    expect(await screen.findByRole('heading', { name: 'Patients' })).toBeTruthy()
  })

  it('lands an admin on the AI settings page', async () => {
    const backend = createBackend(null)
    loginRoutes(backend, admin)
    renderApp('/login')
    await type('Email', 'admin@x.com')
    await type('Password', 'pw')
    submit()
    expect(await screen.findByRole('heading', { name: 'AI settings' })).toBeTruthy()
  })
})

describe('route guard', () => {
  it('renders protected routes when /me succeeds', async () => {
    createBackend(doctor)
    renderApp('/patients')
    expect(await screen.findByRole('heading', { name: 'Patients' })).toBeTruthy()
  })

  it('shows a loading state with no protected content while /me is pending', async () => {
    const backend = createBackend(doctor)
    backend.routes['GET /api/auth/me'] = () => new Promise<Response>(() => {})
    renderApp('/patients')
    expect(await screen.findByRole('status')).toBeTruthy()
    expect(screen.queryByRole('heading', { name: 'Patients' })).toBeNull()
  })

  it('redirects to /login when /me is 401', async () => {
    createBackend(null)
    renderApp('/patients')
    expect(await screen.findByLabelText('Email')).toBeTruthy()
  })

  it('redirects to /login on a 401 mid-session without looping', async () => {
    const backend = createBackend(doctor)
    renderApp('/patients')
    await screen.findByRole('heading', { name: 'Patients' })
    backend.session = null
    fireEvent.click(screen.getByRole('button', { name: 'Arabic' }))
    expect(await screen.findByLabelText('Email')).toBeTruthy()
    const meCalls = backend.calls.filter((c) => c.path === '/api/auth/me').length
    await new Promise((r) => setTimeout(r, 30))
    expect(backend.calls.filter((c) => c.path === '/api/auth/me').length).toBe(meCalls)
  })

  it('keeps the previous language when the language change returns 401', async () => {
    const backend = createBackend(doctor)
    renderApp('/')
    await screen.findByRole('heading', { name: 'Doctor home' })
    backend.session = null
    fireEvent.click(screen.getByRole('button', { name: 'Arabic' }))
    await screen.findByLabelText('Email')
    expect(document.documentElement.lang).toBe('en')
  })
})

describe('logout', () => {
  it('posts logout, clears the cache and goes to /login', async () => {
    const backend = createBackend(doctor)
    const { queryClient } = renderApp('/')
    await screen.findByRole('heading', { name: 'Doctor home' })
    fireEvent.click(screen.getByRole('button', { name: 'Sign out' }))
    expect(await screen.findByLabelText('Email')).toBeTruthy()
    expect(backend.calls.some((c) => c.method === 'POST' && c.path === '/api/auth/logout')).toBe(true)
    expect(queryClient.getQueryData(['me'])).toBeUndefined()
  })

  it('still clears state and goes to /login when logout fails', async () => {
    const backend = createBackend(doctor)
    backend.routes['POST /api/auth/logout'] = () => {
      throw new TypeError('network')
    }
    renderApp('/')
    await screen.findByRole('heading', { name: 'Doctor home' })
    backend.session = null
    fireEvent.click(screen.getByRole('button', { name: 'Sign out' }))
    expect(await screen.findByLabelText('Email')).toBeTruthy()
  })
})

describe('login as a different user', () => {
  it('clears the cache for a different user and keeps it for the same user', async () => {
    const backend = createBackend(doctor)
    loginRoutes(backend, admin)
    const { queryClient } = renderApp('/')
    await screen.findByRole('heading', { name: 'Doctor home' })
    queryClient.setQueryData(['patients'], ['p1'])
    backend.session = null
    fireEvent.click(screen.getByRole('button', { name: 'Arabic' }))
    await screen.findByLabelText('Email')
    expect(queryClient.getQueryData(['patients'])).toEqual(['p1'])

    loginRoutes(backend, doctor)
    await type('Email', 'doc@x.com')
    await type('Password', 'pw')
    submit()
    await screen.findByRole('heading', { name: 'Doctor home' })
    expect(queryClient.getQueryData(['patients'])).toEqual(['p1'])

    backend.session = null
    fireEvent.click(screen.getByRole('button', { name: 'Arabic' }))
    await screen.findByLabelText('Email')
    loginRoutes(backend, admin)
    await type('Email', 'admin@x.com')
    await type('Password', 'pw')
    submit()
    await screen.findByRole('heading', { name: 'AI settings' })
    expect(queryClient.getQueryData(['patients'])).toBeUndefined()
  })
})
