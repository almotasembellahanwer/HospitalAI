import { api, ApiError } from '@/lib/api'

export type AiJobProgress = { status: 'Queued' | 'Running'; position: number | null }
export type OnAiJobProgress = (progress: AiJobProgress) => void

type AiJob<T> = {
  id: string
  status: AiJobProgress['status'] | 'Completed' | 'Failed'
  position: number | null
  result: T | null
  errorCode: string | null
}

const reconnectDelayMs = 2000
const lostResponseStatuses = [0, 502, 504]

export async function runAiJob<T>(path: string, onProgress?: OnAiJobProgress, body?: unknown): Promise<T> {
  const job = await followJob<T>(await startJob(path, body), onProgress)
  if (job.status === 'Completed') return job.result as T
  const code = job.errorCode ?? 'ai_unavailable'
  throw new ApiError(code === 'ai_unavailable' ? 503 : 409, 'AI job failed', undefined, code)
}

async function startJob(path: string, body?: unknown) {
  const headers = { 'Idempotency-Key': crypto.randomUUID() }
  const start = () => api.post<{ jobId: string }>(path, body, headers)
  try {
    return (await start()).jobId
  } catch (error) {
    if (!(error instanceof ApiError) || !lostResponseStatuses.includes(error.status)) throw error
    return (await start()).jobId
  }
}

function followJob<T>(id: string, onProgress?: OnAiJobProgress): Promise<AiJob<T>> {
  return new Promise((resolve, reject) => {
    const receive = (job: AiJob<T>) => {
      if (job.status === 'Completed' || job.status === 'Failed') {
        resolve(job)
        return true
      }
      onProgress?.({ status: job.status, position: job.position })
      return false
    }

    const connect = () => {
      const events = new EventSource(`/api/ai/jobs/${id}/events`)
      events.onmessage = (event: MessageEvent<string>) => {
        if (receive(JSON.parse(event.data) as AiJob<T>)) events.close()
      }
      events.onerror = () => {
        if (events.readyState !== EventSource.CLOSED) return
        api
          .get<AiJob<T>>(`/ai/jobs/${id}`)
          .then((job) => {
            if (!receive(job)) setTimeout(connect, reconnectDelayMs)
          })
          .catch(reject)
      }
    }

    connect()
  })
}
