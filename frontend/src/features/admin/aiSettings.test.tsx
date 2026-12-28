import { cleanup, fireEvent, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import { setUnauthenticatedHandler } from '@/lib/api'
import { initI18n, setLanguage } from '@/lib/i18n'
import { admin, createBackend, renderApp } from '@/test/harness'

const unsloth = { provider: 'unsloth', available: true, models: ['unsloth/Qwen3.5-4B-GGUF'] }
const ollama = { provider: 'ollama', available: true, models: ['qwen2.5:7b', 'other:1b'] }
const noContent = () => new Response(null, { status: 204 })

function aiBackend() {
  const backend = createBackend(admin)
  const state = {
    settings: { provider: 'unsloth', model: 'unsloth/Qwen3.5-4B-GGUF', updatedById: null, updatedAt: '2026-06-15T12:00:00Z' },
    providers: [unsloth, ollama],
  }
  backend.routes['GET /api/admin/ai/settings'] = () => Response.json(state.settings)
  backend.routes['GET /api/admin/ai/providers'] = () => Response.json(state.providers)
  backend.routes['PUT /api/admin/ai/settings'] = (body) => {
    state.settings = { ...state.settings, ...(body as { provider: string; model: string }) }
    return noContent()
  }
  const calls = (method: string, path: string) => backend.calls.filter((c) => c.method === method && c.path === path)
  const saves = () => calls('PUT', '/api/admin/ai/settings')
  const listReads = () => calls('GET', '/api/admin/ai/providers')
  return { backend, state, saves, listReads }
}

const providerBox = () => screen.getByLabelText<HTMLSelectElement>('Provider')
const modelBox = () => screen.getByLabelText<HTMLSelectElement>('Model')
const save = () => screen.getByRole<HTMLButtonElement>('button', { name: 'Save' })
const inUse = () => screen.getByRole('region', { name: 'In use' }).textContent
const options = (box: HTMLSelectElement) => [...box.options].filter((o) => o.value !== '').map((o) => o.value)
const choose = (box: HTMLSelectElement, value: string) => fireEvent.change(box, { target: { value } })

async function openPage() {
  const view = renderApp('/admin/ai-settings')
  await screen.findByLabelText('Provider')
  return view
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

describe('AI settings: choosing and saving', () => {
  it('shows the model in use, starts both dropdowns on it and keeps Save off until the choice differs', async () => {
    aiBackend()
    await openPage()
    expect(inUse()).toContain('unsloth/Qwen3.5-4B-GGUF')
    expect(providerBox().value).toBe('unsloth')
    expect(modelBox().value).toBe('unsloth/Qwen3.5-4B-GGUF')
    expect(save().disabled).toBe(true)
  })

  it('makes the model be chosen again after another provider is chosen', async () => {
    aiBackend()
    await openPage()
    choose(providerBox(), 'ollama')
    expect(options(modelBox())).toEqual(['qwen2.5:7b', 'other:1b'])
    expect(modelBox().value).toBe('')
    expect(modelBox().selectedOptions[0].textContent).toBe('Choose a model')
    expect(save().disabled).toBe(true)
    choose(modelBox(), 'other:1b')
    expect(save().disabled).toBe(false)
  })

  it('saves the choice, says so and still shows it after a reload', async () => {
    const { saves } = aiBackend()
    const view = await openPage()
    choose(providerBox(), 'ollama')
    choose(modelBox(), 'other:1b')
    fireEvent.click(save())
    expect(await screen.findByText('Saved.')).toBeTruthy()
    expect(saves().map((c) => c.body)).toEqual([{ provider: 'ollama', model: 'other:1b' }])
    expect(inUse()).toContain('other:1b')
    expect(save().disabled).toBe(true)
    view.unmount()
    await openPage()
    expect(inUse()).toContain('other:1b')
    expect(modelBox().value).toBe('other:1b')
  })

  it('sends one request when Save is clicked twice', async () => {
    const { backend, saves } = aiBackend()
    let finish: (response: Response) => void = () => {}
    backend.routes['PUT /api/admin/ai/settings'] = () => new Promise<Response>((resolve) => (finish = resolve))
    await openPage()
    choose(providerBox(), 'ollama')
    choose(modelBox(), 'other:1b')
    const button = save()
    fireEvent.click(button)
    fireEvent.click(button)
    await waitFor(() => expect(button.textContent).toBe('Saving...'))
    fireEvent.click(button)
    expect(button.disabled).toBe(true)
    expect(saves()).toHaveLength(1)
    finish(noContent())
    expect(await screen.findByText('Saved.')).toBeTruthy()
    expect(saves()).toHaveLength(1)
  })
})

const problem = (status: number, code?: string) => () => Response.json({ title: 'x', code }, { status })
const unavailableText = 'AI unavailable. Try again later.'
const notAvailableNow = 'This model is not available right now.'
const down = { ...ollama, available: false, models: [] }

describe('AI settings: what is offered', () => {
  it('lists a provider that is down as unavailable and lets the other one work', async () => {
    const { state } = aiBackend()
    state.providers = [unsloth, down]
    await openPage()
    const option = [...providerBox().options].find((o) => o.value === 'ollama')!
    expect(option.disabled).toBe(true)
    expect(option.textContent).toBe('ollama (unavailable)')
    expect(providerBox().value).toBe('unsloth')
    expect(screen.queryByText(notAvailableNow)).toBeNull()
  })

  it('says when a provider has no models and keeps Save off', async () => {
    const { state } = aiBackend()
    state.providers = [unsloth, { ...ollama, models: [] }]
    await openPage()
    choose(providerBox(), 'ollama')
    expect(providerBox().value).toBe('ollama')
    expect(screen.getByText('This provider has no models.')).toBeTruthy()
    expect(save().disabled).toBe(true)
  })

  it('keeps showing a model in use whose provider is down, with nothing selected', async () => {
    const { state } = aiBackend()
    state.settings = { ...state.settings, provider: 'ollama', model: 'other:1b' }
    state.providers = [unsloth, down]
    await openPage()
    expect(inUse()).toContain('other:1b')
    expect(screen.getByText(notAvailableNow)).toBeTruthy()
    expect(providerBox().value).toBe('')
    expect(modelBox().value).toBe('')
    expect(save().disabled).toBe(true)
  })

  it('keeps the provider selected when only the model in use is gone', async () => {
    const { state } = aiBackend()
    state.settings = { ...state.settings, provider: 'ollama', model: 'removed:7b' }
    await openPage()
    expect(inUse()).toContain('removed:7b')
    expect(screen.getByText(notAvailableNow)).toBeTruthy()
    expect(providerBox().value).toBe('ollama')
    expect(modelBox().value).toBe('')
    expect(save().disabled).toBe(true)
  })

  it.each([
    [503, 'ai_unavailable'],
    [502, undefined],
    [504, undefined],
  ])('offers to try again when the provider list ends in a %i', async (status, code) => {
    const { backend } = aiBackend()
    const list = backend.routes['GET /api/admin/ai/providers']
    backend.routes['GET /api/admin/ai/providers'] = problem(status, code)
    renderApp('/admin/ai-settings')
    expect(await screen.findByText(unavailableText)).toBeTruthy()
    expect(inUse()).toContain('unsloth/Qwen3.5-4B-GGUF')
    expect(screen.queryByLabelText('Provider')).toBeNull()
    backend.routes['GET /api/admin/ai/providers'] = list
    fireEvent.click(screen.getByRole('button', { name: 'Try again' }))
    expect(await screen.findByLabelText('Provider')).toBeTruthy()
    expect(screen.queryByText(unavailableText)).toBeNull()
  })

  it('shows the model in use while the provider list is still loading', async () => {
    const { backend } = aiBackend()
    backend.routes['GET /api/admin/ai/providers'] = () => new Promise<Response>(() => {})
    renderApp('/admin/ai-settings')
    expect((await screen.findByRole('region', { name: 'In use' })).textContent).toContain('unsloth/Qwen3.5-4B-GGUF')
    expect(screen.getByText('Loading...')).toBeTruthy()
    expect(screen.queryByLabelText('Provider')).toBeNull()
  })

  it('shows only an error when the settings cannot be read', async () => {
    const { backend } = aiBackend()
    backend.routes['GET /api/admin/ai/settings'] = problem(500)
    renderApp('/admin/ai-settings')
    expect(await screen.findByText('Something went wrong. Try again.')).toBeTruthy()
    expect(screen.queryByLabelText('Provider')).toBeNull()
    expect(screen.queryByRole('button', { name: 'Save' })).toBeNull()
    expect(screen.queryByRole('region', { name: 'In use' })).toBeNull()
  })
})

describe('AI settings: a save that fails', () => {
  async function chooseOtherAndSave() {
    await openPage()
    choose(providerBox(), 'ollama')
    choose(modelBox(), 'other:1b')
    fireEvent.click(save())
  }

  it('reads the lists again when the chosen model is no longer offered', async () => {
    const { backend, state, listReads } = aiBackend()
    backend.routes['PUT /api/admin/ai/settings'] = () => {
      state.providers = [unsloth, { ...ollama, models: ['qwen2.5:7b'] }]
      return problem(400, 'ai_settings.unknown_model')()
    }
    await chooseOtherAndSave()
    expect(await screen.findByText('This model is no longer offered. Choose another one.')).toBeTruthy()
    await waitFor(() => expect(options(modelBox())).toEqual(['qwen2.5:7b']))
    expect(listReads()).toHaveLength(2)
    expect(providerBox().value).toBe('ollama')
    expect(modelBox().value).toBe('')
    expect(save().disabled).toBe(true)
  })

  it('stops selecting a provider that went down before the save', async () => {
    const { backend, state } = aiBackend()
    backend.routes['PUT /api/admin/ai/settings'] = () => {
      state.providers = [unsloth, down]
      return problem(503, 'ai_unavailable')()
    }
    await chooseOtherAndSave()
    expect(await screen.findByText(unavailableText)).toBeTruthy()
    await waitFor(() => expect(providerBox().value).toBe(''))
    expect(modelBox().value).toBe('')
    expect(save().disabled).toBe(true)
    expect(inUse()).toContain('unsloth/Qwen3.5-4B-GGUF')
  })

  it('keeps the choice when the whole AI service went down before the save', async () => {
    const { backend, listReads } = aiBackend()
    backend.routes['PUT /api/admin/ai/settings'] = () => {
      backend.routes['GET /api/admin/ai/providers'] = problem(503, 'ai_unavailable')
      return problem(503, 'ai_unavailable')()
    }
    await chooseOtherAndSave()
    expect(await screen.findByText(unavailableText)).toBeTruthy()
    await waitFor(() => expect(listReads()).toHaveLength(2))
    expect(providerBox().value).toBe('ollama')
    expect(modelBox().value).toBe('other:1b')
    expect(save().disabled).toBe(false)
  })

  it.each([502, 504])('keeps the choice when the save ends in a %i', async (status) => {
    const { backend, listReads } = aiBackend()
    backend.routes['PUT /api/admin/ai/settings'] = problem(status)
    await chooseOtherAndSave()
    expect(await screen.findByText(unavailableText)).toBeTruthy()
    expect(providerBox().value).toBe('ollama')
    expect(modelBox().value).toBe('other:1b')
    expect(save().disabled).toBe(false)
    expect(listReads()).toHaveLength(1)
  })
})

describe('AI settings in Arabic', () => {
  it('is right-to-left with Arabic texts and unchanged provider and model names', async () => {
    await setLanguage('ar')
    const { state, backend } = aiBackend()
    backend.session = { ...admin, preferredLanguage: 'ar' }
    state.providers = [unsloth, down]
    renderApp('/admin/ai-settings')
    expect(await screen.findByLabelText('المزود')).toBeTruthy()
    expect(document.documentElement.dir).toBe('rtl')
    expect(screen.getByRole('heading', { name: 'قيد الاستخدام حاليا' })).toBeTruthy()
    expect(screen.getByRole('button', { name: 'حفظ' })).toBeTruthy()
    const model = screen.getByLabelText<HTMLSelectElement>('النموذج')
    expect(options(model)).toEqual(['unsloth/Qwen3.5-4B-GGUF'])
    expect(within(model).getByText('اختر نموذجا')).toBeTruthy()
    expect(within(screen.getByLabelText('المزود')).getByText('ollama (غير متاح)')).toBeTruthy()
  })
})
