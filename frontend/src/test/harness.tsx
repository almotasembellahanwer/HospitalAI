import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { vi } from 'vitest'
import App from '@/App'
import { resetLastUser } from '@/features/auth/useAuth'
import type { Me } from '@/features/auth/authApi'

export const doctor: Me = { id: 'd1', email: 'doc@x.com', fullName: 'Doc', role: 'Doctor', preferredLanguage: 'en' }
export const admin: Me = { id: 'a1', email: 'admin@x.com', fullName: 'Admin', role: 'Admin', preferredLanguage: 'en' }

type Handler = (body: unknown) => Response | Promise<Response>

export type Backend = {
  session: Me | null
  routes: Record<string, Handler>
  calls: { method: string; path: string; body: unknown }[]
}

export function createBackend(session: Me | null): Backend {
  const backend: Backend = { session, routes: {}, calls: [] }
  backend.routes['GET /api/auth/me'] = () =>
    backend.session ? Response.json(backend.session) : Response.json({ title: 'Unauthorized' }, { status: 401 })
  backend.routes['POST /api/auth/logout'] = () => {
    backend.session = null
    return new Response(null, { status: 204 })
  }
  backend.routes['PUT /api/auth/me/language'] = (body) => {
    if (!backend.session) return Response.json({ title: 'Unauthorized' }, { status: 401 })
    backend.session = { ...backend.session, preferredLanguage: (body as { language: Me['preferredLanguage'] }).language }
    return new Response(null, { status: 204 })
  }
  vi.stubGlobal(
    'fetch',
    vi.fn(async (url: string, init: RequestInit) => {
      const method = init.method ?? 'GET'
      const body = typeof init.body === 'string' ? JSON.parse(init.body) : undefined
      backend.calls.push({ method, path: url, body })
      const handler = backend.routes[`${method} ${url}`]
      if (!handler) throw new Error(`unmocked ${method} ${url}`)
      return handler(body)
    }),
  )
  return backend
}

export function renderApp(path = '/') {
  resetLastUser()
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  const view = render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={[path]}>
        <App />
      </MemoryRouter>
    </QueryClientProvider>,
  )
  return { ...view, queryClient }
}
