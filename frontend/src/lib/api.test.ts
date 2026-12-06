import { afterEach, describe, expect, it, vi } from 'vitest'
import { ApiError, api, setUnauthenticatedHandler } from './api'

function mockFetch(response: Response | Error) {
  const fn = vi.fn(async () => {
    if (response instanceof Error) throw response
    return response
  })
  vi.stubGlobal('fetch', fn)
  return fn
}

afterEach(() => {
  vi.unstubAllGlobals()
  setUnauthenticatedHandler(() => {})
})

describe('api client', () => {
  it('returns typed JSON on 2xx', async () => {
    const fetchMock = mockFetch(Response.json({ id: 1 }))
    const result = await api.get<{ id: number }>('/me')
    expect(result.id).toBe(1)
    expect(fetchMock).toHaveBeenCalledWith('/api/me', expect.objectContaining({ method: 'GET' }))
  })

  it('sends a JSON body', async () => {
    const fetchMock = mockFetch(Response.json({}))
    await api.post('/x', { a: 1 })
    const init = (fetchMock.mock.calls[0] as unknown as [string, RequestInit])[1]
    expect(init.body).toBe('{"a":1}')
  })

  it('wraps a 2xx with a non-JSON body into an ApiError', async () => {
    mockFetch(new Response('<html>', { status: 200 }))
    const error = await api.get('/x').catch((e: unknown) => e)
    expect(error).toBeInstanceOf(ApiError)
    expect(error).toMatchObject({ status: 200 })
  })

  it('handles 204 without parsing a body', async () => {
    mockFetch(new Response(null, { status: 204 }))
    await expect(api.delete('/x')).resolves.toBeUndefined()
  })

  it('calls the unauthenticated handler on 401', async () => {
    const handler = vi.fn()
    setUnauthenticatedHandler(handler)
    mockFetch(new Response(null, { status: 401 }))
    await expect(api.get('/me')).rejects.toMatchObject({ status: 401 })
    expect(handler).toHaveBeenCalledOnce()
  })

  it('carries ProblemDetails title, detail and status', async () => {
    mockFetch(Response.json({ title: 'Bad', detail: 'Name is required' }, { status: 400 }))
    const error = (await api.post<void>('/x', {}).catch((e: unknown) => e)) as ApiError
    expect(error).toBeInstanceOf(ApiError)
    expect(error).toMatchObject({ status: 400, title: 'Bad', detail: 'Name is required' })
  })

  it('uses a generic error for a non-JSON error body', async () => {
    mockFetch(new Response('<html>boom</html>', { status: 500 }))
    const error = (await api.get<void>('/x').catch((e: unknown) => e)) as ApiError
    expect(error).toBeInstanceOf(ApiError)
    expect(error.status).toBe(500)
    expect(error.title).toBe('Something went wrong')
  })

  it('carries status 403', async () => {
    mockFetch(Response.json({ title: 'Forbidden' }, { status: 403 }))
    await expect(api.get('/x')).rejects.toMatchObject({ status: 403 })
  })

  it('wraps a network failure in a generic error', async () => {
    mockFetch(new TypeError('Failed to fetch'))
    const error = (await api.get<void>('/x').catch((e: unknown) => e)) as ApiError
    expect(error).toBeInstanceOf(ApiError)
    expect(error.title).toBe('Something went wrong')
  })

  it('does not call the unauthenticated handler for the login request and keeps its message', async () => {
    const handler = vi.fn()
    setUnauthenticatedHandler(handler)
    mockFetch(Response.json({ title: 'Unauthorized', detail: 'Email or password is incorrect.' }, { status: 401 }))
    await expect(api.post('/auth/login', {})).rejects.toMatchObject({
      status: 401,
      detail: 'Email or password is incorrect.',
    })
    expect(handler).not.toHaveBeenCalled()
  })
})
