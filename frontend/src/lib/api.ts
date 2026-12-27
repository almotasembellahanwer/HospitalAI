export class ApiError extends Error {
  readonly status: number
  readonly title: string
  readonly detail?: string
  readonly code?: string

  constructor(status: number, title: string, detail?: string, code?: string) {
    super(detail ?? title)
    this.name = 'ApiError'
    this.status = status
    this.title = title
    this.detail = detail
    this.code = code
  }
}

type UnauthenticatedHandler = () => void

let unauthenticatedHandler: UnauthenticatedHandler = () => {}

export function setUnauthenticatedHandler(handler: UnauthenticatedHandler) {
  unauthenticatedHandler = handler
}

export const loginPath = '/auth/login'

const genericTitle = 'Something went wrong'

async function toApiError(response: Response) {
  try {
    const body = await response.json()
    if (body && typeof body === 'object') {
      const title = typeof body.title === 'string' ? body.title : genericTitle
      const detail = typeof body.detail === 'string' ? body.detail : undefined
      const code = typeof body.code === 'string' ? body.code : undefined
      return new ApiError(response.status, title, detail, code)
    }
  } catch {
    return new ApiError(response.status, genericTitle)
  }
  return new ApiError(response.status, genericTitle)
}

type Headers = Record<string, string>

async function request<T>(method: string, path: string, body?: unknown, headers?: Headers): Promise<T> {
  let response: Response
  try {
    response = await fetch(`/api${path}`, {
      method,
      credentials: 'same-origin',
      headers: body === undefined ? headers : { 'Content-Type': 'application/json', ...headers },
      body: body === undefined ? undefined : JSON.stringify(body),
    })
  } catch {
    throw new ApiError(0, genericTitle)
  }

  if (response.status === 401 && path === loginPath) throw await toApiError(response)
  if (response.status === 401) {
    unauthenticatedHandler()
    throw new ApiError(401, 'Unauthorized')
  }
  if (!response.ok) throw await toApiError(response)
  if (response.status === 204) return undefined as T
  const text = await response.text()
  if (text === '') return undefined as T
  try {
    return JSON.parse(text) as T
  } catch {
    throw new ApiError(response.status, genericTitle)
  }
}

export const api = {
  get: <T>(path: string) => request<T>('GET', path),
  post: <T>(path: string, body?: unknown, headers?: Headers) => request<T>('POST', path, body, headers),
  put: <T>(path: string, body?: unknown) => request<T>('PUT', path, body),
  delete: <T>(path: string) => request<T>('DELETE', path),
}
