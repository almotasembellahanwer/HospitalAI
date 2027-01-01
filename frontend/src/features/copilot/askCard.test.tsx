import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { MemoryRouter, useNavigate, type NavigateFunction } from 'react-router-dom'
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import App from '@/App'
import { resetLastUser } from '@/features/auth/useAuth'
import { patientKey } from '@/features/patients/patientsApi'
import { setUnauthenticatedHandler } from '@/lib/api'
import { initI18n, setLanguage } from '@/lib/i18n'
import ar from '@/locales/ar.json'
import en from '@/locales/en.json'
import { acceptJob, createBackend, doctor, renderApp, type FakeJobState } from '@/test/harness'

const ask = en.copilot.ask
const route = 'POST /api/patients/p1/ai/questions'

const patient = (id: string, firstName: string) => ({
  id,
  mrn: 'MRN-000001',
  firstName,
  lastName: 'Khalil',
  dateOfBirth: '1961-04-12',
  sex: 'Male',
  phone: null,
  allergies: [],
  chronicConditions: [],
  version: 1,
})

const found = {
  answer: 'Amlodipine was raised to 10 mg [2].',
  visitsSearched: 4,
  model: 'qwen2.5:7b',
  sources: [{ number: 2, visitId: 'v7', date: '2026-03-05', section: 'Plan', text: 'Raise amlodipine.\nReview in 4 weeks.' }],
}

const completed = (result: object): FakeJobState => ({ status: 'Completed', result })

function askBackend(...states: FakeJobState[]) {
  const backend = createBackend(doctor)
  for (const [id, name] of [
    ['p1', 'Omar'],
    ['p2', 'Sara'],
  ]) {
    backend.routes[`GET /api/patients/${id}`] = () => Response.json(patient(id, name))
    backend.routes[`GET /api/patients/${id}/visits`] = () => Response.json([])
    backend.routes[`POST /api/patients/${id}/ai/summary`] = acceptJob(
      backend,
      `summary-${id}`,
      completed({ summary: 'Known hypertension.', visitsUsed: 3, model: 'm' }),
    )
  }
  backend.routes[route] = acceptJob(backend, 'question-job', ...(states.length ? states : [completed(found)]))
  const asked = () => backend.calls.filter((c) => `${c.method} ${c.path}` === route)
  return { backend, asked }
}

const input = () => screen.getByLabelText<HTMLInputElement>(ask.label)
const card = () => within(input().closest('section')!)
const askButton = () => card().getByRole<HTMLButtonElement>('button', { name: ask.submit })
const type = (value: string) => fireEvent.change(input(), { target: { value } })
const send = () => fireEvent.submit(input().closest('form')!)
const note = ask.note.replace('{{model}}', 'qwen2.5:7b')

async function openAndAsk(question = 'When was amlodipine changed?') {
  const view = renderApp('/patients/p1')
  await screen.findByLabelText(ask.label)
  type(question)
  send()
  return view
}

function renderWithNavigation(path: string) {
  resetLastUser()
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  let navigate: NavigateFunction
  function CaptureNavigate() {
    navigate = useNavigate()
    return null
  }
  render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={[path]}>
        <CaptureNavigate />
        <App />
      </MemoryRouter>
    </QueryClientProvider>,
  )
  return { queryClient, goTo: (to: string) => act(async () => void (await navigate(to))) }
}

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

describe('ask about past visits', () => {
  it('shows the answer, its model and the linked sources with their original text', async () => {
    const { asked } = askBackend()
    await openAndAsk('  When was amlodipine changed?  ')
    expect(await screen.findByText(found.answer)).toBeTruthy()
    expect(card().getByText(note)).toBeTruthy()
    const source = card().getByRole('link', { name: '[2] Mar 5, 2026 · Plan' })
    expect(source.getAttribute('href')).toBe('/visits/v7')
    expect(source.closest('li')!.textContent).toContain(found.sources[0].text)
    expect(asked().map((c) => c.body)).toEqual([{ question: 'When was amlodipine changed?' }])
    expect(asked()[0].headers?.['Idempotency-Key']).toBeTruthy()
    expect(input().value).toBe('  When was amlodipine changed?  ')
  })

  const lastError = () => card().getByRole('alert')
  const retry = () => fireEvent.click(card().getByRole('button', { name: en.copilot.retry }))
  const refused = (status: number, code: string) => () => Response.json({ title: 'x', code }, { status })

  it('sits below the summary, empty, and sends nothing by itself', async () => {
    const { asked } = askBackend()
    const { container } = renderApp('/patients/p1')
    await screen.findByText('Known hypertension.')
    const headings = [...container.querySelectorAll('main h2')].map((heading) => heading.textContent)
    expect(headings.slice(headings.indexOf(en.copilot.summaryTitle))).toEqual([
      en.copilot.summaryTitle,
      ask.title,
      en.visits.history,
    ])
    expect(input().value).toBe('')
    expect(askButton().disabled).toBe(true)
    expect(card().getByText(ask.hint)).toBeTruthy()
    expect(asked()).toHaveLength(0)
  })

  it('refuses a blank question', async () => {
    const { asked } = askBackend()
    renderApp('/patients/p1')
    await screen.findByLabelText(ask.label)
    type('   ')
    send()
    expect(askButton().disabled).toBe(true)
    expect(card().queryByRole('alert')).toBeNull()
    expect(asked()).toHaveLength(0)
  })

  it('says why a question over 500 characters cannot be sent and keeps it', async () => {
    const { asked } = askBackend()
    renderApp('/patients/p1')
    await screen.findByLabelText(ask.label)
    type('a'.repeat(501))
    send()
    expect(lastError().textContent).toBe(ask.tooLong)
    expect(input().getAttribute('aria-invalid')).toBe('true')
    expect(askButton().disabled).toBe(true)
    expect(input().value).toHaveLength(501)
    expect(asked()).toHaveLength(0)

    type(`  ${'a'.repeat(500)}  `)
    expect(card().queryByRole('alert')).toBeNull()
    send()
    await waitFor(() => expect(asked()).toHaveLength(1))
  })

  it('asks once however often it is submitted while waiting', async () => {
    const { asked } = askBackend({ status: 'Queued', position: 2 })
    await openAndAsk()
    send()
    expect(await card().findByText(en.copilot.queued.replace('{{position}}', '2'))).toBeTruthy()
    send()
    expect(askButton().disabled).toBe(true)
    expect(asked()).toHaveLength(1)
  })

  it('says that the answer is being written', async () => {
    askBackend({ status: 'Queued', position: 1 }, { status: 'Running' })
    await openAndAsk()
    expect(await card().findByText(ask.answering)).toBeTruthy()
  })

  it('says the past visits do not hold the answer, without sources', async () => {
    askBackend(completed({ answer: null, visitsSearched: 4, model: 'm', sources: [] }))
    await openAndAsk()
    const message = await card().findByText(ask.notFound)
    expect(message.closest('[aria-live="polite"]')).toBeTruthy()
    expect(card().queryByRole('heading', { name: ask.sources })).toBeNull()
    expect(card().queryByRole('link')).toBeNull()
  })

  it('says when there are no signed visits', async () => {
    askBackend(completed({ answer: null, visitsSearched: 0, model: null, sources: [] }))
    await openAndAsk()
    expect(await card().findByText(en.copilot.noVisits)).toBeTruthy()
    expect(card().queryByText(ask.notFound)).toBeNull()
  })

  it('announces the answer in a region that is there before it arrives', async () => {
    askBackend()
    renderApp('/patients/p1')
    await screen.findByLabelText(ask.label)
    const region = input().closest('section')!.querySelector('[aria-live="polite"]')!
    expect(region.textContent).toBe('')
    type('q')
    send()
    await waitFor(() => expect(region.textContent).toContain(found.answer))
  })

  it.each([
    ['the AI is unavailable', refused(503, 'ai_unavailable'), en.copilot.unavailable],
    ['too many jobs are waiting', refused(429, 'ai_jobs.too_many'), en.copilot.tooMany],
    ['there are too many requests', refused(429, 'rate_limited'), en.errors.tooManyRequests],
    ['the job no longer exists', refused(404, 'ai_jobs.not_found'), en.errors.notFound],
  ])('sends the last question again with a new key when %s', async (_, failure, message) => {
    const { backend, asked } = askBackend()
    const working = backend.routes[route]
    backend.routes[route] = failure
    await openAndAsk('First question')
    expect((await card().findByRole('alert')).textContent).toContain(message)
    type('Edited since')
    backend.routes[route] = working
    retry()
    expect(await card().findByText(found.answer)).toBeTruthy()
    expect(card().queryByRole('alert')).toBeNull()
    expect(asked().map((c) => c.body)).toEqual([{ question: 'First question' }, { question: 'First question' }])
    const [first, second] = asked().map((c) => c.headers?.['Idempotency-Key'])
    expect(second).not.toBe(first)
  })

  it('reports a job that failed', async () => {
    askBackend({ status: 'Failed', errorCode: 'ai_unavailable' })
    await openAndAsk()
    expect((await card().findByRole('alert')).textContent).toContain(en.copilot.unavailable)
    expect(screen.getByText('Known hypertension.')).toBeTruthy()
  })

  it('repeats a request lost on the network once with the same key', async () => {
    const { backend, asked } = askBackend()
    const working = backend.routes[route]
    backend.routes[route] = () => {
      backend.routes[route] = working
      throw new TypeError('network')
    }
    await openAndAsk()
    expect(await card().findByText(found.answer)).toBeTruthy()
    const keys = asked().map((c) => c.headers?.['Idempotency-Key'])
    expect(keys).toHaveLength(2)
    expect(keys[1]).toBe(keys[0])
  })

  it('drops the old answer when the next question is sent, also when that one fails', async () => {
    const { backend } = askBackend()
    await openAndAsk()
    await card().findByText(found.answer)
    backend.routes[route] = refused(503, 'ai_unavailable')
    type('Next question')
    send()
    await waitFor(() => expect(card().queryByText(found.answer)).toBeNull())
    await card().findByRole('alert')
    expect(card().queryByRole('link')).toBeNull()
    expect(input().value).toBe('Next question')
  })

  it('is empty after leaving the patient and coming back', async () => {
    askBackend()
    await openAndAsk()
    fireEvent.click(await card().findByRole('link'))
    await waitFor(() => expect(screen.queryByLabelText(ask.label)).toBeNull())
    cleanup()
    renderApp('/patients/p1')
    await screen.findByLabelText(ask.label)
    expect(input().value).toBe('')
    expect(card().queryByText(found.answer)).toBeNull()
  })

  it('changes labels and dates with the language, and keeps the answer in its own direction', async () => {
    askBackend()
    await openAndAsk()
    await card().findByText(found.answer)
    fireEvent.click(screen.getByRole('button', { name: en.language.ar }))
    const title = await screen.findByRole('heading', { name: ar.copilot.ask.title })
    const arabic = within(title.closest('section')!)
    expect(arabic.getByText(ar.copilot.ask.note.replace('{{model}}', 'qwen2.5:7b'))).toBeTruthy()
    expect(arabic.getByRole('heading', { name: ar.copilot.ask.sources })).toBeTruthy()
    const date = new Intl.DateTimeFormat('ar', { dateStyle: 'medium', timeZone: 'UTC' }).format(new Date('2026-03-05'))
    expect(arabic.getByRole('link').textContent).toBe(`[2] ${date} · ${ar.visits.fields.plan}`)
    expect(arabic.getByText(found.answer).getAttribute('dir')).toBe('auto')
    expect(arabic.getByRole('link').closest('li')!.querySelector('p')!.getAttribute('dir')).toBe('auto')
  })

  it('shows text that looks like HTML as plain text', async () => {
    const markup = '<img src=x onerror=alert(1)> [2]'
    askBackend(completed({ ...found, answer: markup, sources: [{ ...found.sources[0], text: '<b>bold</b>' }] }))
    await openAndAsk()
    expect(await card().findByText(markup)).toBeTruthy()
    expect(card().getByText('<b>bold</b>')).toBeTruthy()
    expect(input().closest('section')!.querySelector('img, b')).toBeNull()
  })

  it("never shows one patient's late answer on another patient's page", async () => {
    const { backend } = askBackend()
    let arrive = () => {}
    const held = new Promise<void>((resolve) => (arrive = resolve))
    const answer = backend.routes[route]
    backend.routes[route] = async (body) => {
      await held
      return answer(body)
    }
    const view = renderWithNavigation('/patients/p1')
    view.queryClient.setQueryData(patientKey('p2'), patient('p2', 'Sara'))
    await screen.findByLabelText(ask.label)
    type('q')
    send()
    await view.goTo('/patients/p2')
    await screen.findByRole('heading', { level: 1, name: 'Sara Khalil' })
    expect(input().value).toBe('')
    arrive()
    await waitFor(() => expect(backend.jobs['question-job']).toBeTruthy())
    await new Promise((resolve) => setTimeout(resolve, 20))
    expect(card().queryByText(found.answer)).toBeNull()
    expect(card().queryByRole('status')).toBeNull()
  })
})
