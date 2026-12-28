import { expect, test } from '@playwright/test'
import { ar, draftWithAi, en, openPatient, readySummary, signIn, switchLanguage, visitsUsed } from './steps'

test('a doctor reads the AI summary, drafts a note with AI, edits it and signs it', async ({ page }) => {
  page.on('dialog', (dialog) => dialog.accept())
  await signIn(page)
  await openPatient(page, 'Omar Khalil')
  await expect(await readySummary(page)).toContainText(/penicillin/i)
  const usedBefore = await visitsUsed(page)

  await draftWithAi(page, 'Headache for 2 days, no fever. BP 138/84. Tension headache. Paracetamol as needed.')
  const { subjective, objective, assessment, plan } = en.visits.fields
  for (const field of [subjective, objective, assessment, plan]) {
    await expect(page.getByLabel(field)).not.toHaveValue('')
  }
  const visitUrl = `/api${new URL(page.url()).pathname}`
  const unsaved = await (await page.request.get(visitUrl)).json()
  expect(unsaved).toMatchObject({ status: 'Draft', subjective: '', plan: '' })

  const planField = page.getByLabel(plan)
  const editedPlan = 'Paracetamol 500 mg as needed. Review in one week.'
  const sign = page.getByRole('button', { name: en.visits.sign, exact: true })
  await planField.fill(editedPlan)
  await sign.click()
  await expect(page.getByText(en.visits.status.Signed, { exact: true })).toBeVisible()
  await expect(sign).toHaveCount(0)
  await page.reload()
  await expect(planField).toHaveValue(editedPlan)
  await expect(planField).not.toBeEditable()

  const signed = await (await page.request.get(visitUrl)).json()
  expect(signed).toMatchObject({ status: 'Signed', aiDrafted: true })
  const change = await page.request.put(visitUrl, {
    data: { version: signed.version, rawNotes: 'x', subjective: 'x', objective: 'x', assessment: 'x', plan: 'x' },
  })
  expect(change.status()).toBe(409)

  await page.getByRole('link', { name: en.visits.backToPatient }).click()
  expect(await visitsUsed(page)).toBe(usedBefore + 1)
})

test('a patient without visits gets no AI summary', async ({ page }) => {
  await signIn(page)
  await openPatient(page, 'Yusuf Nasser')
  await expect(await readySummary(page)).toContainText(en.copilot.noVisits)
})

test('switching to Arabic turns the page around and gives an Arabic summary', async ({ page }) => {
  await signIn(page)
  await openPatient(page, 'Mary Collins')
  await readySummary(page)
  await switchLanguage(page, 'ar')
  try {
    await expect(page.getByRole('heading', { name: ar.copilot.summaryTitle })).toBeVisible()
    await expect((await readySummary(page)).locator('p').first()).toContainText(/[\u0600-\u06ff]{3,}/)
  } finally {
    await switchLanguage(page, 'en')
  }
})
