import { test } from '@playwright/test'
import { draftWithAi, openPatient, readySummary, signIn, switchLanguage } from './steps'

const folder = '../docs/screenshots'

test('screenshots for the README @screenshots', async ({ page }) => {
  await signIn(page)
  await openPatient(page, 'Mary Collins')
  await readySummary(page)
  await page.screenshot({ path: `${folder}/patient-en.png` })

  await draftWithAi(
    page,
    'R knee pain worse 1 wk after gardening. no fever, no locking. mild effusion, ROM 0-120, stable. OA flare. rest, topical diclofenac, physio, review 4 wks',
  )
  const usual = page.viewportSize()!
  await page.mouse.move(0, 0)
  await page.setViewportSize({ ...usual, height: await page.evaluate(() => document.documentElement.scrollHeight) })
  await page.screenshot({ path: `${folder}/visit-draft-en.png` })
  await page.setViewportSize(usual)

  await openPatient(page, '\u0644\u064a\u0644\u0649')
  await readySummary(page)
  await switchLanguage(page, 'ar')
  try {
    await readySummary(page)
    await page.screenshot({ path: `${folder}/patient-ar.png` })
  } finally {
    await switchLanguage(page, 'en')
  }
})
