import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { MemoryRouter, useNavigate, type NavigateFunction } from 'react-router-dom'
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import App from '@/App'
import { resetLastUser } from '@/features/auth/useAuth'
import { setUnauthenticatedHandler } from '@/lib/api'
import { initI18n, setLanguage } from '@/lib/i18n'
import ar from '@/locales/ar.json'
import en from '@/locales/en.json'
import { acceptJob, createBackend, doctor, renderApp } from '@/test/harness'
import type { Patient, PatientFields } from './patientsApi'

const form = en.patients.form
const noContent = () => new Response(null, { status: 204 })
const failure = (status: number, code?: string) => () => Response.json({ title: 'Failed', code }, { status })
const lost = () => Promise.reject(new TypeError('network'))

const omar: Patient = {
  id: 'p1',
  mrn: 'MRN-000001',
  firstName: 'Omar',
  lastName: 'Khalil',
  dateOfBirth: '1961-04-12',
  sex: 'Male',
  phone: '+962 79-123-4567',
  allergies: ['Penicillin'],
  chronicConditions: ['Asthma'],
  version: 1,
}

function patientBackend(language: 'en' | 'ar' = 'en') {
  const backend = createBackend({ ...doctor, preferredLanguage: language })
  const server = { patient: omar }
  const list = () =>
    Response.json({ items: [server.patient], page: 1, pageSize: 20, total: 1 })
  backend.routes['GET /api/patients?search=&page=1'] = list
  backend.routes['GET /api/patients/p1'] = () => Response.json(server.patient)
  backend.routes['GET /api/patients/p1/visits'] = () => Response.json([])
  backend.routes['POST /api/patients/p1/ai/summary'] = acceptJob(backend, 'summary-job', {
    status: 'Completed',
    result: { summary: 'Known hypertension.', visitsUsed: 1, model: 'qwen2.5:7b' },
  })
  backend.routes['POST /api/patients'] = (body) => {
    server.patient = { ...(body as PatientFields), id: 'p2', mrn: 'MRN-000002', version: 1 }
    return Response.json({ id: 'p2' }, { status: 201 })
  }
  backend.routes['GET /api/patients/p2'] = () => Response.json(server.patient)
  backend.routes['GET /api/patients/p2/visits'] = () => Response.json([])
  backend.routes['POST /api/patients/p2/ai/summary'] = acceptJob(backend, 'summary-new', {
    status: 'Completed',
    result: { summary: null, visitsUsed: 0, model: null },
  })
  backend.routes['PUT /api/patients/p1'] = (body) => {
    const { version, ...fields } = body as PatientFields & { version: number }
    if (version !== server.patient.version) return failure(409, 'patients.stale')()
    server.patient = { ...server.patient, ...fields, version: version + 1 }
    return noContent()
  }
  const calls = (method: string, path: string) => backend.calls.filter((c) => c.method === method && c.path === path)
  const writes = () => backend.calls.filter((c) => c.path.startsWith('/api/patients') && ['POST', 'PUT'].includes(c.method) && !c.path.includes('/ai/'))
  return { backend, server, calls, writes }
}

function renderWithHistory(entries: string[]) {
  resetLastUser()
  const history: { navigate?: NavigateFunction } = {}
  function Probe() {
    history.navigate = useNavigate()
    return null
  }
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <MemoryRouter initialEntries={entries}>
        <App />
        <Probe />
      </MemoryRouter>
    </QueryClientProvider>,
  )
  return history
}

const input = (label: string) => screen.getByLabelText<HTMLInputElement>(label)
const type = (label: string, value: string) => fireEvent.change(input(label), { target: { value } })
const button = (name: string) => screen.getByRole<HTMLButtonElement>('button', { name })
const click = (name: string) => fireEvent.click(button(name))
const save = () => click(en.common.save)
const follow = async (name: string | RegExp) => fireEvent.click(await screen.findByRole('link', { name }))
const heading = (name: string | RegExp) => screen.findByRole('heading', { level: 1, name })
const errorOf = (label: string) => {
  const described = input(label).getAttribute('aria-describedby')?.split(' ') ?? []
  return described
    .map((id) => document.getElementById(id))
    .find((element) => element?.getAttribute('role') === 'alert')?.textContent
}

const valid = {
  [form.firstName]: 'Lina',
  [form.lastName]: 'Haddad',
  [form.dateOfBirth]: '1990-03-04',
  [form.sex]: 'Female',
}

function fill(values: Record<string, string> = {}) {
  for (const [label, value] of Object.entries({ ...valid, ...values })) type(label, value)
}

const isoDaysAgo = (years: number, days = 0) => {
  const date = new Date()
  date.setFullYear(date.getFullYear() - years)
  date.setDate(date.getDate() - days)
  const two = (value: number) => String(value).padStart(2, '0')
  return `${date.getFullYear()}-${two(date.getMonth() + 1)}-${two(date.getDate())}`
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

describe('new patient', () => {
  async function openNew(language: 'en' | 'ar' = 'en') {
    const fake = patientBackend(language)
    if (language === 'ar') await setLanguage('ar')
    const view = renderApp('/patients/new')
    await heading((language === 'ar' ? ar : en).patients.new)
    return { ...fake, ...view }
  }

  it('is opened from the patient list, saves and shows the new patient', async () => {
    const { calls } = patientBackend()
    renderApp('/patients')
    await follow(en.patients.new)
    await heading(en.patients.new)

    fill({
      [form.firstName]: '  Lina ',
      [form.phone]: ' 1234567 ',
      [en.patients.allergies]: ' Latex \n\n Dust\nDust\n   \n',
      [en.patients.conditions]: '   ',
    })
    save()

    await heading(/Lina Haddad/)
    expect(calls('POST', '/api/patients')[0].body).toEqual({
      firstName: 'Lina',
      lastName: 'Haddad',
      dateOfBirth: '1990-03-04',
      sex: 'Female',
      phone: '1234567',
      allergies: ['Latex', 'Dust', 'Dust'],
      chronicConditions: [],
    })
  })

  it('does not come back to the filled form on Back', async () => {
    patientBackend()
    const history = renderWithHistory(['/patients', '/patients/new'])
    await heading(en.patients.new)

    fill()
    save()
    await heading(/Lina Haddad/)
    history.navigate!(-1)

    await heading(en.pages.patients)
    expect(screen.queryByRole('heading', { name: en.patients.new })).toBeNull()
  })

  it('shows a message at each required field of an empty form and sends nothing', async () => {
    const { writes } = await openNew()
    save()

    for (const label of [form.firstName, form.lastName, form.dateOfBirth, form.sex]) {
      expect(errorOf(label)).toBe(form.required)
    }
    for (const label of [form.phone, en.patients.allergies, en.patients.conditions]) {
      expect(errorOf(label)).toBeUndefined()
    }
    expect(writes()).toEqual([])
  })

  const lines = (count: number) => Array.from({ length: count }, () => 'x').join('\n')

  it.each([
    ['a long first name', form.firstName, 'a'.repeat(101), form.nameTooLong],
    ['a long last name', form.lastName, 'a'.repeat(101), form.nameTooLong],
    ['a name of only spaces', form.firstName, '   ', form.required],
    ['a date in the future', form.dateOfBirth, isoDaysAgo(0, -1), form.dateRange],
    ['a date over 120 years ago', form.dateOfBirth, isoDaysAgo(120, 1), form.dateRange],
    ['a phone of 6 characters', form.phone, '123456', form.phoneInvalid],
    ['a phone of 21 characters', form.phone, '1'.repeat(21), form.phoneInvalid],
    ['a phone with letters', form.phone, '12345ab', form.phoneInvalid],
    ['a phone in Arabic digits', form.phone, '٠٧٩١٢٣٤٥٦٧', form.phoneInvalid],
    ['21 allergies', en.patients.allergies, lines(21), form.listInvalid],
    ['21 conditions', en.patients.conditions, lines(21), form.listInvalid],
    ['a long allergy', en.patients.allergies, 'x'.repeat(101), form.listInvalid],
    ['a long condition', en.patients.conditions, `ok\n${'x'.repeat(101)}`, form.listInvalid],
  ])('refuses %s without a request and keeps the text', async (_, label, value, message) => {
    const { writes } = await openNew()
    fill({ [label]: value })
    save()

    expect(errorOf(label)).toBe(message)
    expect(input(label).value).toBe(value)
    expect(writes()).toEqual([])
  })

  it.each([
    ['names of 100 characters inside spaces', { [form.firstName]: ` ${'a'.repeat(100)} `, [form.lastName]: 'b'.repeat(100) }],
    ['born exactly 120 years ago', { [form.dateOfBirth]: isoDaysAgo(120) }],
    ['born today', { [form.dateOfBirth]: isoDaysAgo(0) }],
    ['a phone of 7 characters', { [form.phone]: '  1234567  ' }],
    ['a phone of 20 characters', { [form.phone]: '1'.repeat(20) }],
    ['a phone of only spaces', { [form.phone]: '   ' }],
    ['20 lines of 100 characters and blank ones', { [en.patients.allergies]: `\n${Array(20).fill(` ${'x'.repeat(100)} `).join('\n\n')}\n` }],
  ])('accepts %s', async (_, values: Record<string, string>) => {
    const { calls } = await openNew()
    fill(values)
    save()

    await waitFor(() => expect(calls('POST', '/api/patients')).toHaveLength(1))
  })

  it('sends one request when Save is clicked twice and turns Save off while saving', async () => {
    const { backend, calls } = await openNew()
    let answer: (response: Response) => void = () => {}
    backend.routes['POST /api/patients'] = () => new Promise<Response>((resolve) => (answer = resolve))
    fill()

    save()
    save()

    await waitFor(() => expect(button(en.common.saving).disabled).toBe(true))
    expect(calls('POST', '/api/patients')).toHaveLength(1)
    answer(failure(500)())
    await waitFor(() => expect(button(en.common.save).disabled).toBe(false))
  })

  it.each([
    ['values the server refuses', failure(400), form.refused],
    ['a server error', failure(500), en.login.failed],
    ['a lost connection', lost, en.login.failed],
  ])('keeps the typed text after %s and can save again', async (_, handler, message) => {
    const { backend, calls } = await openNew()
    const working = backend.routes['POST /api/patients']
    backend.routes['POST /api/patients'] = handler
    fill()
    save()

    expect((await screen.findByRole('alert')).textContent).toBe(message)
    expect(input(form.firstName).value).toBe('Lina')
    backend.routes['POST /api/patients'] = working
    save()
    await heading(/Lina Haddad/)
    expect(calls('POST', '/api/patients')).toHaveLength(2)
  })

  it('goes back to the patient list on Cancel without saving or asking', async () => {
    const confirm = vi.fn()
    vi.stubGlobal('confirm', confirm)
    const { writes } = await openNew()
    fill()

    await follow(en.common.cancel)

    await heading(en.pages.patients)
    expect(writes()).toEqual([])
    expect(confirm).not.toHaveBeenCalled()
  })

  it('is Arabic and right-to-left, and keeps the typed text when the language changes', async () => {
    await openNew('ar')
    const arabic = ar.patients.form
    expect(document.documentElement.dir).toBe('rtl')
    for (const label of [arabic.firstName, arabic.lastName, arabic.dateOfBirth, arabic.sex, arabic.phone]) {
      expect(input(label)).toBeTruthy()
    }
    expect(screen.getAllByText(arabic.onePerLine)).toHaveLength(2)
    type(arabic.phone, '٠٧٩')
    click(ar.common.save)
    expect(errorOf(arabic.firstName)).toBe(arabic.required)
    expect(errorOf(arabic.phone)).toBe(arabic.phoneInvalid)
    type(arabic.firstName, 'سارة')

    click(ar.language.en)

    await heading(en.patients.new)
    expect(input(form.firstName).value).toBe('سارة')
    expect(input(form.phone).value).toBe('٠٧٩')
    expect(errorOf(form.phone)).toBe(form.phoneInvalid)
    expect(input(form.phone).dir).toBe('ltr')
    expect(input(form.firstName).dir).toBe('auto')
  })
})

describe('edit patient', () => {
  async function openEdit() {
    const fake = patientBackend()
    const view = renderApp('/patients/p1/edit')
    await heading(en.patients.editTitle)
    return { ...fake, ...view }
  }

  it('is filled from a fresh server copy each time it is opened, with a fixed MRN', async () => {
    const { server } = patientBackend()
    renderApp('/patients/p1')
    await heading(/Omar Khalil/)

    server.patient = { ...omar, firstName: 'Umar', version: 2 }
    await follow(en.patients.edit)
    await heading(en.patients.editTitle)
    expect(input(form.firstName).value).toBe('Umar')
    expect(input(form.lastName).value).toBe('Khalil')
    expect(input(form.dateOfBirth).value).toBe('1961-04-12')
    expect(input(form.sex).value).toBe('Male')
    expect(input(form.phone).value).toBe('+962 79-123-4567')
    expect(input(en.patients.allergies).value).toBe('Penicillin')
    expect(input(en.patients.conditions).value).toBe('Asthma')
    expect(screen.getByText('MRN-000001')).toBeTruthy()
    expect(screen.queryByDisplayValue('MRN-000001')).toBeNull()

    server.patient = { ...omar, firstName: 'Amr', version: 3 }
    await follow(en.common.cancel)
    await follow(en.patients.edit)
    await heading(en.patients.editTitle)
    expect(input(form.firstName).value).toBe('Amr')
  })

  it('saves and shows the new values on the patient page and the list', async () => {
    const { calls } = patientBackend()
    renderApp('/patients')
    await follow(/Omar Khalil/)
    await follow(en.patients.edit)
    await heading(en.patients.editTitle)

    type(form.firstName, 'Umar')
    type(form.phone, '')
    save()

    await heading(/Umar Khalil/)
    expect(calls('PUT', '/api/patients/p1')[0].body).toEqual({
      version: 1,
      firstName: 'Umar',
      lastName: 'Khalil',
      dateOfBirth: '1961-04-12',
      sex: 'Male',
      phone: null,
      allergies: ['Penicillin'],
      chronicConditions: ['Asthma'],
    })
    await follow(en.nav.patients)
    expect(await screen.findByRole('link', { name: /Umar Khalil/ })).toBeTruthy()
  })

  it('asks for the AI summary again after a change, in both languages', async () => {
    const { server, calls } = patientBackend()
    const summaries = () => calls('POST', '/api/patients/p1/ai/summary').length
    renderApp('/patients/p1')
    await screen.findByText('Known hypertension.')
    click(en.language.ar)
    await heading(/Omar Khalil/)
    await waitFor(() => expect(summaries()).toBe(2))
    click(ar.language.en)
    await screen.findByRole('link', { name: en.patients.edit })
    expect(summaries()).toBe(2)

    await follow(en.patients.edit)
    await heading(en.patients.editTitle)
    type(en.patients.allergies, 'Latex')
    save()

    await waitFor(() => expect(summaries()).toBe(3))
    expect(server.patient.allergies).toEqual(['Latex'])
    click(en.language.ar)
    await waitFor(() => expect(summaries()).toBe(4))
  })

  it('asks for the AI summary again when another doctor changed the patient', async () => {
    const { server, calls } = patientBackend()
    const summaries = () => calls('POST', '/api/patients/p1/ai/summary').length
    renderApp('/patients/p1')
    await screen.findByText('Known hypertension.')

    server.patient = { ...omar, allergies: ['Latex'], version: 2 }
    await follow(en.nav.patients)
    await follow(/Omar Khalil/)

    await waitFor(() => expect(summaries()).toBe(2))
  })

  it('keeps Save off until something changes', async () => {
    await openEdit()
    expect(button(en.common.save).disabled).toBe(true)

    type(form.lastName, 'Khalil ')
    type(en.patients.allergies, 'Penicillin\n\n')
    expect(button(en.common.save).disabled).toBe(true)

    type(form.lastName, 'Haddad')
    expect(button(en.common.save).disabled).toBe(false)
    type(form.lastName, 'Khalil')
    expect(button(en.common.save).disabled).toBe(true)
  })

  it('refuses to overwrite a colleague and shows the latest details on Reload', async () => {
    const { server } = await openEdit()
    server.patient = { ...omar, allergies: ['Penicillin', 'Latex'], version: 2 }
    type(form.firstName, 'Umar')
    save()

    const alert = await screen.findByRole('alert')
    expect(within(alert).getByText(form.conflict)).toBeTruthy()
    expect(server.patient.firstName).toBe('Omar')
    expect(input(form.firstName).value).toBe('Umar')

    click(en.visits.reload)

    await waitFor(() => expect(input(en.patients.allergies).value).toBe('Penicillin\nLatex'))
    expect(input(form.firstName).value).toBe('Omar')
    expect(screen.queryByRole('alert')).toBeNull()
    type(form.firstName, 'Umar')
    save()
    await heading(/Umar Khalil/)
  })

  it.each([
    ['values the server refuses', failure(400), form.refused],
    ['a server error', failure(500), en.login.failed],
    ['a lost connection', lost, en.login.failed],
  ])('keeps the typed text after %s and can save again', async (_, handler, message) => {
    const { backend } = await openEdit()
    const working = backend.routes['PUT /api/patients/p1']
    backend.routes['PUT /api/patients/p1'] = handler
    type(form.firstName, 'Umar')
    save()

    expect((await screen.findByRole('alert')).textContent).toBe(message)
    expect(input(form.firstName).value).toBe('Umar')
    backend.routes['PUT /api/patients/p1'] = working
    save()
    await heading(/Umar Khalil/)
  })

  it('sends one request when Save is clicked twice', async () => {
    const { backend, calls } = await openEdit()
    backend.routes['PUT /api/patients/p1'] = () => new Promise<Response>(() => {})
    type(form.firstName, 'Umar')

    save()
    save()

    await waitFor(() => expect(button(en.common.saving).disabled).toBe(true))
    expect(calls('PUT', '/api/patients/p1')).toHaveLength(1)
  })

  it('checks the fields like the new patient form', async () => {
    const { writes } = await openEdit()
    type(form.lastName, '')
    type(form.phone, '٠٧٩')
    save()

    expect(errorOf(form.lastName)).toBe(form.required)
    expect(errorOf(form.phone)).toBe(form.phoneInvalid)
    expect(writes()).toEqual([])
  })

  it('goes back to the patient page on Cancel without saving', async () => {
    const { writes } = await openEdit()
    type(form.firstName, 'Umar')

    await follow(en.common.cancel)

    await heading(/Omar Khalil/)
    expect(writes()).toEqual([])
  })

  it('says not found for an unknown patient and shows no form', async () => {
    const { backend } = patientBackend()
    backend.routes['GET /api/patients/nobody'] = failure(404, 'patients.not_found')
    renderApp('/patients/nobody/edit')

    expect((await screen.findByRole('alert')).textContent).toBe(en.errors.notFound)
    expect(screen.queryByLabelText(form.firstName)).toBeNull()
    expect(screen.queryByRole('button', { name: en.common.save })).toBeNull()
  })
})

describe('patient form while saving or offline', () => {
  it('locks the fields and Cancel while a save runs', async () => {
    const { backend } = patientBackend()
    renderApp('/patients/p1/edit')
    await heading(en.patients.editTitle)
    let answer: (response: Response) => void = () => {}
    backend.routes['PUT /api/patients/p1'] = () => new Promise<Response>((resolve) => (answer = resolve))
    type(form.firstName, 'Umar')
    save()

    await waitFor(() => expect(button(en.common.cancel).disabled).toBe(true))
    expect(input(en.patients.allergies).closest('fieldset')?.disabled).toBe(true)
    answer(failure(500)())
    expect(await screen.findByRole('link', { name: en.common.cancel })).toBeTruthy()
    expect(input(en.patients.allergies).closest('fieldset')?.disabled).toBe(false)
  })

  it('refreshes a patient page that was opened before the save finished', async () => {
    const { backend, server } = patientBackend()
    const history = renderWithHistory(['/patients/p1/edit'])
    await heading(en.patients.editTitle)
    let finish: () => void = () => {}
    backend.routes['PUT /api/patients/p1'] = () =>
      new Promise<Response>((resolve) => {
        finish = () => {
          server.patient = { ...server.patient, allergies: ['Latex'], version: 2 }
          resolve(noContent())
        }
      })
    type(en.patients.allergies, 'Latex')
    save()
    await waitFor(() => expect(button(en.common.saving).disabled).toBe(true))
    act(() => history.navigate?.('/patients/p1'))
    expect(await screen.findByText('Penicillin')).toBeTruthy()

    finish()

    expect(await screen.findByText('Latex')).toBeTruthy()
    expect(screen.queryByText('Penicillin')).toBeNull()
  })

  it('keeps the form and the Reload button when Reload fails', async () => {
    const { backend, server } = patientBackend()
    renderApp('/patients/p1/edit')
    await heading(en.patients.editTitle)
    server.patient = { ...omar, version: 2 }
    type(form.firstName, 'Umar')
    save()
    await screen.findByText(form.conflict)
    const working = backend.routes['GET /api/patients/p1']
    const reads = () => backend.calls.filter((c) => c.method === 'GET' && c.path === '/api/patients/p1').length
    const before = reads()
    backend.routes['GET /api/patients/p1'] = failure(500)
    click(en.visits.reload)
    await waitFor(() => expect(reads()).toBe(before + 1))
    await screen.findByText(en.login.failed)

    expect(input(form.firstName).value).toBe('Umar')
    backend.routes['GET /api/patients/p1'] = working
    click(en.visits.reload)
    await waitFor(() => expect(input(form.firstName).value).toBe('Omar'))
  })

  it('asks for a correct date when the typed date is incomplete', async () => {
    patientBackend()
    renderApp('/patients/new')
    await heading(en.patients.new)
    fill({ [form.dateOfBirth]: '' })
    Object.defineProperty(input(form.dateOfBirth), 'validity', { value: { badInput: true } })
    save()

    expect(errorOf(form.dateOfBirth)).toBe(form.dateRange)
  })
})

describe('patient page layout', () => {
  async function openOmar(patch: Partial<Patient> = {}) {
    const { server } = patientBackend()
    server.patient = { ...omar, ...patch }
    const view = renderApp('/patients/p1')
    await screen.findByRole('heading', { level: 1 })
    return view
  }
  const sectionOf = (title: string) => screen.getByRole('heading', { name: title }).closest('section')!

  afterEach(() => vi.useRealTimers())

  it('shows the banner, allergies, conditions, summary and visits in that order', async () => {
    const { container } = await openOmar()
    const headings = [...container.querySelectorAll('main h1, main h2')].map((heading) => heading.textContent)
    expect(headings).toEqual([
      'Omar Khalil',
      en.patients.allergies,
      en.patients.conditions,
      en.copilot.summaryTitle,
      en.copilot.ask.title,
      en.visits.history,
    ])
    expect(screen.getAllByRole('heading', { level: 1 })).toHaveLength(1)
  })

  it('puts the identity, the age and both actions in the banner', async () => {
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date(2026, 11, 29, 12))
    await openOmar()
    const banner = within(screen.getByRole('heading', { level: 1 }).closest('header')!)
    for (const text of ['MRN-000001', 'Apr 12, 1961', '65 years', 'Male']) expect(banner.getByText(text)).toBeTruthy()
    for (const term of [en.patients.mrn, form.dateOfBirth, en.patients.age, form.sex]) {
      expect(banner.getByText(term)).toBeTruthy()
    }
    expect(banner.getByText('OK').getAttribute('aria-hidden')).toBe('true')
    expect(banner.getByRole('link', { name: en.patients.edit })).toBeTruthy()
    expect(banner.getByRole('button', { name: en.visits.start })).toBeTruthy()
  })

  it('says none recorded without a warning icon when there are no allergies or conditions', async () => {
    await openOmar({ allergies: [], chronicConditions: [] })
    for (const title of [en.patients.allergies, en.patients.conditions]) {
      expect(within(sectionOf(title)).getByText(en.patients.none)).toBeTruthy()
    }
    expect(sectionOf(en.patients.allergies).querySelector('svg')).toBeNull()
  })

  it('lists all allergies in one text and each condition on its own', async () => {
    await openOmar({ allergies: ['Penicillin', 'Dust'], chronicConditions: ['Asthma', 'Hypertension'] })
    expect(within(sectionOf(en.patients.allergies)).getByText('Penicillin, Dust')).toBeTruthy()
    expect(sectionOf(en.patients.allergies).querySelector('svg')).toBeTruthy()
    const conditions = within(sectionOf(en.patients.conditions)).getAllByRole('listitem')
    expect(conditions.map((item) => item.textContent)).toEqual(['Asthma', 'Hypertension'])
  })

  it('marks each visit with its status in words and leaves out an empty assessment', async () => {
    const { backend } = patientBackend()
    const visit = { doctorId: 'd1', signedAt: null }
    backend.routes['GET /api/patients/p1/visits'] = () =>
      Response.json([
        { ...visit, id: 'v2', assessment: '', status: 'Draft', createdAt: '2026-12-28T10:00:00Z' },
        { ...visit, id: 'v1', assessment: 'Improving.', status: 'Signed', createdAt: '2026-11-28T10:00:00Z' },
      ])
    renderApp('/patients/p1')
    const rows = await waitFor(() => {
      const links = within(sectionOf(en.visits.history)).getAllByRole('link')
      expect(links).toHaveLength(2)
      return links
    })
    expect(rows[0].textContent).toBe('Dec 28, 2026Draft')
    expect(rows[1].textContent).toBe('Nov 28, 2026Improving.Signed')
  })
})

describe('patient list', () => {
  it('shows initials that screen readers skip, so a row is named by the patient and the MRN only', async () => {
    patientBackend()
    renderApp('/patients')
    const row = await screen.findByRole('link', { name: /^Omar\s*Khalil\s*MRN-000001$/ })
    expect(within(row).getByText('OK').getAttribute('aria-hidden')).toBe('true')
  })
})
