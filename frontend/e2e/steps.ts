import { expect, type Page } from '@playwright/test'
import ar from '../src/locales/ar.json' with { type: 'json' }
import en from '../src/locales/en.json' with { type: 'json' }

export { ar, en }
export const aiTimeout = 5 * 60_000

export const signIn = (page: Page) => signInAs(page, 'doctor@hospital.local', 'E2E_DOCTOR_PASSWORD')

export const signInAsAdmin = (page: Page) => signInAs(page, 'admin@hospital.local', 'E2E_ADMIN_PASSWORD')

async function signInAs(page: Page, email: string, passwordVariable: string) {
  const password = process.env[passwordVariable]
  if (!password) throw new Error(`Set ${passwordVariable} to the password of ${email} on the running system`)
  await page.goto('/login')
  await page.getByLabel(en.login.email).fill(email)
  await page.getByLabel(en.login.password).fill(password)
  await page.getByRole('button', { name: en.login.submit }).click()
  await expect(page.getByRole('navigation')).toBeVisible()
  await switchLanguage(page, 'en')
}

export async function switchLanguage(page: Page, language: 'en' | 'ar') {
  const html = page.locator('html')
  if ((await html.getAttribute('lang')) !== language) {
    await page.getByRole('button', { name: language === 'ar' ? en.language.ar : ar.language.en, exact: true }).click()
  }
  await expect(html).toHaveAttribute('lang', language)
  await expect(html).toHaveAttribute('dir', language === 'ar' ? 'rtl' : 'ltr')
}

export async function openPatient(page: Page, name: string) {
  await page.getByRole('link', { name: en.nav.patients, exact: true }).click()
  await page.getByRole('searchbox').fill(name)
  await page.getByRole('button', { name: en.patients.searchSubmit }).click()
  await page.getByRole('link', { name }).click()
  await expect(page.getByRole('heading', { level: 1 })).toContainText(name)
}

export async function readySummary(page: Page) {
  const card = page.locator('section[aria-busy]')
  await expect(card).toHaveAttribute('aria-busy', 'false', { timeout: aiTimeout })
  await expect(card.getByRole('alert')).toHaveCount(0)
  return card
}

export async function visitsUsed(page: Page) {
  const text = await (await readySummary(page)).innerText()
  const used = /Signed visits used: (\d+)/.exec(text)
  if (!used) throw new Error(`No visit count in: ${text}`)
  return Number(used[1])
}

export async function draftWithAi(page: Page, rawNotes: string) {
  await page.getByRole('button', { name: en.visits.start }).click()
  await page.getByLabel(en.visits.fields.rawNotes).fill(rawNotes)
  await page.getByRole('button', { name: en.copilot.draft }).click()
  await expect(page.getByText(en.copilot.badge, { exact: true })).toBeVisible({ timeout: aiTimeout })
}
