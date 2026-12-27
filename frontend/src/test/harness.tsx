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
  calls: { method: string; path: string; body: unknown; headers?: Record<string, string> }[]
  jobs: Record<string, FakeJob>
}

export type FakeJobState = { status: string; position?: number; result?: unknown; errorCode?: string }
export type FakeJob = { states: FakeJobState[]; refused?: boolean }

function stubEventSource(backend: Backend) {
  class FakeEventSource {
    static readonly CLOSED = 2
    readyState = 1
    onmessage: ((event: { data: string }) => void) | null = null
    onerror: (() => void) | null = null

    constructor(url: string) {
      const job = backend.jobs[url.split('/').at(-2)!]
      setTimeout(() => {
        if (job.refused) {
          this.readyState = FakeEventSource.CLOSED
          this.onerror?.()
          return
        }
        for (const state of job.states) this.onmessage?.({ data: JSON.stringify(state) })
      })
    }

    close() {
      this.readyState = FakeEventSource.CLOSED
    }
  }
  vi.stubGlobal('EventSource', FakeEventSource)
}

export function acceptJob(backend: Backend, id: string, ...states: FakeJobState[]): Handler {
  return () => {
    backend.jobs[id] = { states }
    return Response.json({ jobId: id }, { status: 202 })
  }
}

export function createBackend(session: Me | null): Backend {
  const backend: Backend = { session, routes: {}, calls: [], jobs: {} }
  stubEventSource(backend)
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
      backend.calls.push({ method, path: url, body, headers: init.headers as Record<string, string> | undefined })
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
