import { cleanup, fireEvent, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import { setUnauthenticatedHandler } from '@/lib/api'
import { initI18n, setLanguage } from '@/lib/i18n'
import { acceptJob, createBackend, doctor, renderApp } from '@/test/harness'
import type { Visit } from './visitsApi'

const patient = {
  id: 'p1',
  mrn: 'MRN-000001',
  firstName: 'Omar',
  lastName: 'Khalil',
  dateOfBirth: '1961-04-12',
  sex: 'Male',
  phone: null,
  allergies: ['Penicillin'],
  chronicConditions: [],
}
const draft = { subjective: 'AI S', objective: 'AI O', assessment: 'AI A', plan: 'AI P', model: 'qwen2.5:7b' }
const unavailable = () =>
  Response.json({ title: 'Service Unavailable', detail: 'down', code: 'ai_unavailable' }, { status: 503 })
const conflict = () => Response.json({ title: 'Conflict', code: 'visits.stale' }, { status: 409 })
const noContent = () => new Response(null, { status: 204 })

/** A backend holding one patient and one visit, whose version goes up on every save. */
function visitBackend(overrides: Partial<Visit> = {}) {
  const backend = createBackend(doctor)
  let visit: Visit = {
    id: 'v1',
    patientId: 'p1',
    doctorId: doctor.id,
    rawNotes: 'cough 3 days',
    subjective: '',
    objective: '',
    assessment: '',
    plan: '',
    status: 'Draft',
    aiDrafted: false,
    aiModel: null,
    createdAt: '2026-06-15T12:00:00Z',
    signedAt: null,
    version: 1,
    ...overrides,
  }
  backend.routes['GET /api/patients?search=&page=1'] = () =>
    Response.json({ items: [patient], page: 1, pageSize: 20, total: 1 })
  backend.routes['GET /api/patients/p1'] = () => Response.json(patient)
  backend.routes['GET /api/patients/p1/visits'] = () => Response.json([visit])
  backend.routes['POST /api/patients/p1/ai/summary'] = acceptJob(backend, 'summary-job', {
    status: 'Completed',
    result: { summary: 'Known hypertension.', visitsUsed: 3, model: 'qwen2.5:7b' },
  })
  backend.routes['POST /api/visits'] = () => Response.json({ id: 'v1' }, { status: 201 })
  backend.routes['GET /api/visits/v1'] = () => Response.json(visit)
  backend.routes['PUT /api/visits/v1'] = (body) => {
    const { version, aiModel, ...text } = body as Visit
    if (version !== visit.version) return conflict()
    visit = { ...visit, ...text, version: version + 1, aiDrafted: visit.aiDrafted || aiModel !== null }
    return noContent()
  }
  backend.routes['POST /api/visits/v1/sign'] = () => {
    visit = { ...visit, status: 'Signed', version: visit.version + 1 }
    return noContent()
  }
  backend.routes['POST /api/visits/v1/ai/soap-draft'] = acceptJob(backend, 'draft-job', {
    status: 'Completed',
    result: draft,
  })
  const calls = (method: string, path: string) => backend.calls.filter((c) => c.method === method && c.path === path)
  return { backend, calls }
}

const field = (name: string) => screen.getByLabelText<HTMLTextAreaElement>(name)
const button = (name: string) => screen.getByRole<HTMLButtonElement>('button', { name })
const click = (name: string) => fireEvent.click(button(name))

beforeAll(async () => {
  await initI18n()
})

beforeEach(async () => {
  localStorage.clear()
  await setLanguage('en')
  vi.stubGlobal('confirm', vi.fn(() => true))
})

afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
  setUnauthenticatedHandler(() => {})
})

describe('patient page', () => {
  it('goes from the list to a patient with a summary and starts a visit', async () => {
    const { calls } = visitBackend()
    renderApp('/patients')
    fireEvent.click(await screen.findByRole('link', { name: /Omar Khalil/ }))
    expect(await screen.findByText('Known hypertension.')).toBeTruthy()
    expect(screen.getByText('Penicillin')).toBeTruthy()
    expect(screen.getByText('Signed visits used: 3. Model: qwen2.5:7b. Check it against the record.')).toBeTruthy()
    click('Start visit')
    await screen.findByLabelText('Raw notes')
    expect(calls('POST', '/api/visits')[0].body).toEqual({ patientId: 'p1' })
  })

  it('says when there are no prior visits', async () => {
    const { backend } = visitBackend()
    backend.routes['POST /api/patients/p1/ai/summary'] = acceptJob(backend, 'summary-job', {
      status: 'Completed',
      result: { summary: null, visitsUsed: 0, model: null },
    })
    renderApp('/patients/p1')
    expect(await screen.findByText('No prior visits.')).toBeTruthy()
  })

  it('asks for a fresh summary only when the doctor regenerates it', async () => {
    const { backend, calls } = visitBackend()
    backend.routes['POST /api/patients/p1/ai/summary?refresh=true'] = acceptJob(backend, 'fresh-job', {
      status: 'Completed',
      result: { summary: 'Fresh summary.', visitsUsed: 3, model: 'm' },
    })
    renderApp('/patients/p1')
    await screen.findByText('Known hypertension.')
    click('Regenerate')
    expect(await screen.findByText('Fresh summary.')).toBeTruthy()
    expect(calls('POST', '/api/patients/p1/ai/summary')).toHaveLength(1)
  })

  it('keeps the page working when AI is unavailable and can try again', async () => {
    const { backend, calls } = visitBackend()
    const working = backend.routes['POST /api/patients/p1/ai/summary']
    backend.routes['POST /api/patients/p1/ai/summary'] = unavailable
    renderApp('/patients/p1')
    expect((await screen.findByRole('alert')).textContent).toBe('AI unavailable. Try again later.')
    expect(screen.getByRole('heading', { name: 'Omar Khalil' })).toBeTruthy()
    backend.routes['POST /api/patients/p1/ai/summary'] = working
    click('Try again')
    expect(await screen.findByText('Known hypertension.')).toBeTruthy()
    expect(calls('POST', '/api/patients/p1/ai/summary')).toHaveLength(2)
  })
})

describe('visit editor', () => {
  it('fills an AI draft with a badge and saves only when the doctor saves', async () => {
    const { calls } = visitBackend()
    renderApp('/visits/v1')
    await screen.findByLabelText('Raw notes')
    expect(screen.queryByText('AI draft')).toBeNull()
    click('Draft with AI')
    await waitFor(() => expect(field('Plan').value).toBe('AI P'))
    expect(screen.getByText('AI draft')).toBeTruthy()
    expect(calls('PUT', '/api/visits/v1')).toHaveLength(0)

    fireEvent.change(field('Plan'), { target: { value: 'my plan' } })
    click('Save draft')
    await waitFor(() => expect(button('Save draft').disabled).toBe(true))
    await waitFor(() => expect(calls('PUT', '/api/visits/v1')).toHaveLength(1))
    expect(calls('PUT', '/api/visits/v1')[0].body).toEqual({
      version: 1,
      rawNotes: 'cough 3 days',
      subjective: 'AI S',
      objective: 'AI O',
      assessment: 'AI A',
      plan: 'my plan',
      aiModel: 'qwen2.5:7b',
    })
    expect(screen.getByText('AI draft')).toBeTruthy()
  })

  it('saves edited raw notes before drafting from them', async () => {
    const { backend, calls } = visitBackend()
    renderApp('/visits/v1')
    fireEvent.change(await screen.findByLabelText('Raw notes'), { target: { value: 'new notes' } })
    click('Draft with AI')
    await waitFor(() => expect(field('Plan').value).toBe('AI P'))
    expect(calls('PUT', '/api/visits/v1')[0].body).toMatchObject({ rawNotes: 'new notes', aiModel: null })
    const writes = backend.calls.filter((c) => c.method !== 'GET').map((c) => c.path)
    expect(writes).toEqual(['/api/visits/v1', '/api/visits/v1/ai/soap-draft'])
  })

  it('asks before replacing SOAP text', async () => {
    const { calls } = visitBackend({ plan: 'typed by hand' })
    vi.stubGlobal('confirm', vi.fn(() => false))
    renderApp('/visits/v1')
    await screen.findByLabelText('Raw notes')
    click('Draft with AI')
    expect(field('Plan').value).toBe('typed by hand')
    expect(calls('POST', '/api/visits/v1/ai/soap-draft')).toHaveLength(0)
  })

  it('keeps the text and stays usable when AI is unavailable', async () => {
    const { backend } = visitBackend()
    backend.routes['POST /api/visits/v1/ai/soap-draft'] = unavailable
    renderApp('/visits/v1')
    await screen.findByLabelText('Raw notes')
    click('Draft with AI')
    expect((await screen.findByRole('alert')).textContent).toBe('AI unavailable. Try again later.')
    expect(field('Raw notes').value).toBe('cough 3 days')
    fireEvent.change(field('Plan'), { target: { value: 'by hand' } })
    click('Save draft')
    await waitFor(() => expect(screen.queryByRole('alert')).toBeNull())
  })

  it('signs unsaved text in one step and becomes read-only', async () => {
    const { calls } = visitBackend({ subjective: 'S', objective: 'O', assessment: 'A' })
    renderApp('/visits/v1')
    await screen.findByLabelText('Raw notes')
    expect(button('Sign').disabled).toBe(true)
    fireEvent.change(field('Plan'), { target: { value: 'P' } })
    click('Sign')
    await screen.findByText('Signed')
    expect(calls('PUT', '/api/visits/v1')).toHaveLength(1)
    expect(calls('POST', '/api/visits/v1/sign')[0].body).toEqual({ version: 2 })
    expect(field('Plan').readOnly).toBe(true)
    expect(screen.queryByRole('button', { name: 'Save draft' })).toBeNull()
  })

  it('reports a conflict and reloads the newer copy on request', async () => {
    const { backend } = visitBackend()
    renderApp('/visits/v1')
    fireEvent.change(await screen.findByLabelText('Plan'), { target: { value: 'mine' } })
    const saveRoute = backend.routes['PUT /api/visits/v1']
    saveRoute({ version: 1, plan: 'from another tab', aiModel: null })
    click('Save draft')
    await screen.findByText('This note changed in another window.')
    expect(field('Plan').value).toBe('mine')
    click('Reload')
    await waitFor(() => expect(field('Plan').value).toBe('from another tab'))
  })

  it("shows another doctor's note as read-only", async () => {
    visitBackend({ doctorId: 'someone-else' })
    renderApp('/visits/v1')
    expect((await screen.findByLabelText<HTMLTextAreaElement>('Raw notes')).readOnly).toBe(true)
    expect(screen.queryByRole('button', { name: 'Sign' })).toBeNull()
  })
})

describe('AI jobs', () => {
  const draftRoute = 'POST /api/visits/v1/ai/soap-draft'

  async function startDraft() {
    renderApp('/visits/v1')
    await screen.findByLabelText('Raw notes')
    click('Draft with AI')
  }

  it('shows the place in the queue, then that the note is being drafted', async () => {
    const { backend } = visitBackend()
    backend.routes[draftRoute] = acceptJob(backend, 'job', { status: 'Queued', position: 2 })
    await startDraft()
    expect(await screen.findByText('Waiting for the AI. Place in the queue: 2')).toBeTruthy()
    cleanup()

    backend.routes[draftRoute] = acceptJob(backend, 'job', { status: 'Queued', position: 1 }, { status: 'Running' })
    await startDraft()
    expect(await screen.findByText(/^Drafting the note/)).toBeTruthy()
  })

  it('reports a job that failed', async () => {
    const { backend } = visitBackend()
    backend.routes[draftRoute] = acceptJob(backend, 'job', { status: 'Failed', errorCode: 'ai_unavailable' })
    await startDraft()
    expect((await screen.findByRole('alert')).textContent).toBe('AI unavailable. Try again later.')
  })

  it('offers a reload when the visit was signed elsewhere while the draft waited', async () => {
    const { backend } = visitBackend()
    backend.routes[draftRoute] = acceptJob(backend, 'job', { status: 'Failed', errorCode: 'visits.already_signed' })
    await startDraft()
    expect(await screen.findByText('This note changed in another window.')).toBeTruthy()
  })

  it.each([
    [
      'the network',
      () => {
        throw new TypeError('network')
      },
    ],
    ['a stopped server', () => new Response('<html>Bad Gateway</html>', { status: 502 })],
  ])('repeats a request lost by %s with the same key', async (_, lost) => {
    const { backend, calls } = visitBackend()
    const working = backend.routes[draftRoute]
    backend.routes[draftRoute] = () => {
      backend.routes[draftRoute] = working
      return lost()
    }
    await startDraft()
    await waitFor(() => expect(field('Plan').value).toBe('AI P'))
    const keys = calls('POST', '/api/visits/v1/ai/soap-draft').map((c) => c.headers?.['Idempotency-Key'])
    expect(keys).toHaveLength(2)
    expect(keys[0]).toBeTruthy()
    expect(keys[1]).toBe(keys[0])
  })

  it('reads the job directly when live updates are refused', async () => {
    const { backend } = visitBackend()
    backend.routes[draftRoute] = () => {
      backend.jobs.job = { states: [], refused: true }
      return Response.json({ jobId: 'job' }, { status: 202 })
    }
    backend.routes['GET /api/ai/jobs/job'] = () => Response.json({ status: 'Completed', result: draft })
    await startDraft()
    await waitFor(() => expect(field('Plan').value).toBe('AI P'))
  })

  it('reports a job that no longer exists', async () => {
    const { backend } = visitBackend()
    backend.routes[draftRoute] = () => {
      backend.jobs.job = { states: [], refused: true }
      return Response.json({ jobId: 'job' }, { status: 202 })
    }
    backend.routes['GET /api/ai/jobs/job'] = () =>
      Response.json({ title: 'Not Found', code: 'ai_jobs.not_found' }, { status: 404 })
    await startDraft()
    expect(await screen.findByRole('alert')).toBeTruthy()
    expect(button('Draft with AI').disabled).toBe(false)
  })
})

describe('visit buttons and fields', () => {
  const fieldNames = ['Raw notes', 'Subjective', 'Objective', 'Assessment', 'Plan']
  const filled = { subjective: 'S', objective: 'O', assessment: 'A', plan: 'P' }
  const off = (name: string) => field(name).matches(':disabled')

  it('keeps Draft with AI off while the raw notes are empty', async () => {
    visitBackend({ rawNotes: '' })
    renderApp('/visits/v1')
    await screen.findByLabelText('Raw notes')
    expect(button('Draft with AI').disabled).toBe(true)
    fireEvent.change(field('Raw notes'), { target: { value: 'cough' } })
    expect(button('Draft with AI').disabled).toBe(false)
  })

  it.each([
    ['saving', 'PUT /api/visits/v1', 'Save draft'],
    ['signing', 'POST /api/visits/v1/sign', 'Sign'],
  ])('turns everything off while %s, then shows the failure and keeps the text', async (_, route, action) => {
    const { backend } = visitBackend(filled)
    let release: (() => void) | undefined
    backend.routes[route] = () =>
      new Promise<Response>((resolve) => {
        release = () => resolve(Response.json({ title: 'Failed' }, { status: 500 }))
      })
    renderApp('/visits/v1')
    fireEvent.change(await screen.findByLabelText('Plan'), { target: { value: 'typed by hand' } })
    click(action)
    await waitFor(() => expect(off('Plan')).toBe(true))
    expect(fieldNames.filter((name) => !off(name))).toEqual([])
    expect(['Draft with AI', 'Save draft', 'Sign'].filter((name) => !button(name).disabled)).toEqual([])

    await waitFor(() => expect(release).toBeDefined())
    release!()
    expect((await screen.findByRole('alert')).textContent).toBe('Something went wrong. Try again.')
    expect(field('Plan').value).toBe('typed by hand')
    expect(off('Plan')).toBe(false)
  })
})
