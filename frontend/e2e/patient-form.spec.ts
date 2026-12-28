import { expect, test } from '@playwright/test'
import { en, openPatient, signIn } from './steps'

test('a doctor creates and then edits a patient', async ({ page }) => {
  const run = Date.now().toString(36)
  const name = `Dana E2e-${run}`
  const field = (label: string) => page.getByLabel(label, { exact: true })
  const save = page.getByRole('button', { name: en.common.save, exact: true })
  const heading = page.getByRole('heading', { level: 1 })
  await signIn(page)

  await page.getByRole('link', { name: en.nav.patients, exact: true }).click()
  await page.getByRole('link', { name: en.patients.new, exact: true }).click()
  await field(en.patients.form.firstName).fill('Dana')
  await field(en.patients.form.lastName).fill(`E2e-${run}`)
  await field(en.patients.form.dateOfBirth).fill('1990-03-04')
  await field(en.patients.form.sex).selectOption('Female')
  await field(en.patients.allergies).fill('Penicillin\nDust')
  await save.click()
  await expect(heading).toContainText(name)
  await expect(page.getByText('Penicillin, Dust')).toBeVisible()

  await page.getByRole('link', { name: en.patients.edit, exact: true }).click()
  await expect(field(en.patients.allergies)).toHaveValue('Penicillin\nDust')
  await expect(save).toBeDisabled()
  await field(en.patients.allergies).fill('Latex')
  await field(en.patients.conditions).fill('Asthma')
  await save.click()
  await expect(heading).toContainText(name)
  await expect(page.getByText('Latex', { exact: true })).toBeVisible()
  await expect(page.getByText('Asthma', { exact: true })).toBeVisible()

  await openPatient(page, name)
  await expect(page.getByText('Latex', { exact: true })).toBeVisible()
})
