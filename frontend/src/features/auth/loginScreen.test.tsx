import { cleanup, fireEvent, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import { setUnauthenticatedHandler } from '@/lib/api'
import { initI18n, setLanguage } from '@/lib/i18n'
import { createBackend, renderApp } from '@/test/harness'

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

describe('sign-in screen', () => {
  it('says it is signing in and turns the button off until the answer arrives', async () => {
    const backend = createBackend(null)
    backend.routes['POST /api/auth/login'] = () => new Promise<Response>(() => {})
    renderApp('/login')
    fireEvent.change(await screen.findByLabelText('Email'), { target: { value: 'doc@x.com' } })
    fireEvent.change(screen.getByLabelText('Password'), { target: { value: 'pw' } })
    const button = screen.getByRole<HTMLButtonElement>('button', { name: 'Sign in' })
    fireEvent.click(button)
    await waitFor(() => expect(button.textContent).toBe('Signing in...'))
    expect(button.disabled).toBe(true)
  })

  it('hides its drawing from screen readers', async () => {
    createBackend(null)
    const { container } = renderApp('/login')
    await screen.findByLabelText('Email')
    expect(container.querySelector('[data-drawing]')!.getAttribute('aria-hidden')).toBe('true')
    expect(screen.queryByRole('img')).toBeNull()
  })
})
