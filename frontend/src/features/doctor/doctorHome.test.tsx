import { cleanup, fireEvent, screen, within } from '@testing-library/react'
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import { setUnauthenticatedHandler } from '@/lib/api'
import { initI18n, setLanguage } from '@/lib/i18n'
import { createBackend, doctor, renderApp } from '@/test/harness'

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

async function openHome(fullName = 'Demo Doctor') {
  const backend = createBackend({ ...doctor, fullName })
  const view = renderApp('/')
  await screen.findByRole('heading', { name: 'Doctor home' })
  return { backend, main: within(screen.getByRole('main')), ...view }
}

describe('doctor home', () => {
  it('welcomes the doctor by name under the page heading', async () => {
    const { main } = await openHome()
    expect(main.getByRole('heading', { level: 1 }).textContent).toBe('Doctor home')
    expect(main.getByText('Welcome')).toBeTruthy()
    expect(main.getByText('Demo Doctor')).toBeTruthy()
  })

  it('links to all patients and to a new patient', async () => {
    const { main } = await openHome()
    expect(main.getAllByRole('link')).toHaveLength(2)
    expect(main.getByRole('link', { name: 'See all patients' }).getAttribute('href')).toBe('/patients')
    expect(main.getByRole('link', { name: 'New patient' }).getAttribute('href')).toBe('/patients/new')
  })

  it('goes to the new patient page from its card', async () => {
    const { main } = await openHome()
    fireEvent.click(main.getByRole('link', { name: 'New patient' }))
    expect(await screen.findByRole('heading', { name: 'New patient' })).toBeTruthy()
  })

  it('asks the server for nothing but the signed-in user', async () => {
    const { backend } = await openHome()
    expect(backend.calls.map((call) => `${call.method} ${call.path}`)).toEqual(['GET /api/auth/me'])
  })

  it('has the link texts in Arabic', async () => {
    await setLanguage('ar')
    createBackend({ ...doctor, preferredLanguage: 'ar' })
    renderApp('/')
    expect(await screen.findByRole('link', { name: 'عرض كل المرضى' })).toBeTruthy()
  })

  it('hides its drawing from screen readers', async () => {
    const { container } = await openHome()
    const drawing = container.querySelector('[data-drawing]')!
    expect(drawing.getAttribute('aria-hidden')).toBe('true')
    expect(screen.queryByRole('img')).toBeNull()
  })
})
