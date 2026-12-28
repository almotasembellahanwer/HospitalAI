import { expect, test, type Page } from '@playwright/test'
import { draftWithAi, en, openPatient, signIn, signInAsAdmin } from './steps'

type Choice = { provider: string; model: string }
type Provider = { provider: string; available: boolean; models: string[] }

const settingsUrl = '/api/admin/ai/settings'
let original: Choice | undefined

test.afterEach(async ({ page }) => {
  if (!original) return
  const restored = await page.request.put(settingsUrl, { data: original })
  expect(restored.status()).toBe(204)
  original = undefined
})

const inUse = (page: Page) => page.getByRole('region', { name: en.aiSettings.inUse })

test('an admin switches the model and the next draft uses it', async ({ page, browser }) => {
  await signInAsAdmin(page)
  const { provider, model } = (await (await page.request.get(settingsUrl)).json()) as Choice
  const providers = (await (await page.request.get('/api/admin/ai/providers')).json()) as Provider[]
  const next = providers
    .filter((p) => p.available)
    .flatMap((p) => p.models.map((name) => ({ provider: p.provider, model: name })))
    .find((choice) => choice.provider !== provider || choice.model !== model)
  test.skip(!next, 'Only one model is offered')
  if (!next) return

  original = { provider, model }
  await page.getByLabel(en.aiSettings.provider, { exact: true }).selectOption(next.provider)
  await page.getByLabel(en.aiSettings.model, { exact: true }).selectOption(next.model)
  await page.getByRole('button', { name: en.aiSettings.save, exact: true }).click()
  await expect(page.getByText(en.aiSettings.saved, { exact: true })).toBeVisible()
  await page.reload()
  await expect(inUse(page)).toContainText(next.model)

  const doctor = await (await browser.newContext()).newPage()
  try {
    await signIn(doctor)
    await openPatient(doctor, 'Mary Collins')
    await draftWithAi(doctor, 'Cough for 3 days, no fever.')
    const visitUrl = `/api${new URL(doctor.url()).pathname}`
    const saved = doctor.waitForResponse((r) => r.request().method() === 'PUT' && r.url().endsWith(visitUrl))
    await doctor.getByRole('button', { name: en.visits.save, exact: true }).click()
    expect((await saved).status()).toBe(204)
    const visit = await (await doctor.request.get(visitUrl)).json()
    expect(visit).toMatchObject({ aiDrafted: true, aiModel: next.model })
  } finally {
    await doctor.context().close()
  }
})
