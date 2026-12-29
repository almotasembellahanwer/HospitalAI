import { expect, test, type Locator, type Page, type Route } from '@playwright/test'
import ar from '../src/locales/ar.json' with { type: 'json' }
import en from '../src/locales/en.json' with { type: 'json' }

const texts = { en, ar }
const languages = ['en', 'ar'] as const
const widths = [320, 390, 640, 700, 768, 1280]
const phone = { width: 390, height: 844 }
const desktop = { width: 1280, height: 900 }
const rgb = {
  white: 'rgb(255, 255, 255)',
  ink: 'rgb(22, 35, 61)',
  main: 'rgb(11, 92, 213)',
  danger: 'rgb(217, 45, 49)',
  draftPale: 'rgb(255, 248, 230)',
}

type Language = (typeof languages)[number]
type Reply = { status?: number; body?: unknown } | ((route: Route) => unknown)
type Api = Record<string, Reply>

type Screen = {
  name: string
  path: string
  role?: 'Doctor' | 'Admin'
  api: (language: Language) => Api
  ready: (page: Page, language: Language) => Locator
  firstControl?: (page: Page) => Locator
}

const home: Screen = {
  name: 'home',
  path: '/',
  api: () => ({}),
  ready: (page) => page.getByRole('heading', { level: 1 }),
}

const signIn: Screen = {
  name: 'sign-in',
  path: '/login',
  api: () => ({ 'GET /api/auth/me': { status: 401 } }),
  ready: (page, language) => page.getByRole('button', { name: texts[language].login.submit, exact: true }),
  firstControl: (page) => page.getByRole('textbox').first(),
}

const modelInUse = 'unsloth/Qwen3.5-4B-GGUF'

const aiAnswers = (model = modelInUse): Api => ({
  'GET /api/admin/ai/settings': { body: { provider: 'unsloth', model, updatedById: null, updatedAt: '2026-12-01T09:00:00Z' } },
  'GET /api/admin/ai/providers': {
    body: [
      { provider: 'unsloth', available: true, models: [model] },
      { provider: 'ollama', available: false, models: [] },
    ],
  },
})

const aiSettings: Screen = {
  name: 'AI settings',
  path: '/admin/ai-settings',
  role: 'Admin',
  api: () => aiAnswers(),
  ready: (page, language) => page.getByLabel(texts[language].aiSettings.model, { exact: true }),
}

const visit = (id: string, createdAt: string, assessment: string, status: 'Draft' | 'Signed') => ({
  id,
  doctorId: 'd1',
  assessment,
  status,
  createdAt,
  signedAt: status === 'Signed' ? createdAt : null,
})

const patients = {
  en: {
    firstName: 'Omar',
    lastName: 'Khalil',
    mrn: 'MRN-000001',
    dateOfBirth: '1961-04-12',
    sex: 'Male',
    allergies: ['Penicillin'],
    chronicConditions: ['Hypertension', 'Type 2 diabetes'],
    summary:
      'A 65-year-old man with hypertension and type 2 diabetes, allergic to penicillin. Blood pressure fell from 158/94 in June to 132/80 in November after amlodipine was started, and HbA1c improved from 8.4% to 7.8%. Amlodipine was reduced to 5 mg in November because of ankle swelling, and losartan 50 mg was added. A potassium check was planned 2 weeks later.',
    visits: [
      visit('v4', '2026-12-28T09:00:00Z', 'Cough for 3 days, likely viral.', 'Draft'),
      visit('v3', '2026-11-28T09:00:00Z', 'Hypertension controlled. Oedema likely from amlodipine.', 'Signed'),
      visit('v2', '2026-08-30T09:00:00Z', 'Both conditions improving.', 'Signed'),
      visit('v1', '2026-06-01T09:00:00Z', 'Uncontrolled hypertension and type 2 diabetes.', 'Signed'),
    ],
  },
  ar: {
    firstName: 'ليلى',
    lastName: 'حداد',
    mrn: 'MRN-000002',
    dateOfBirth: '1994-09-03',
    sex: 'Female',
    allergies: ['الأسبرين'],
    chronicConditions: ['الربو'],
    summary:
      'مريضة عمرها 32 سنة مصابة بالربو ولديها حساسية من الأسبرين. في يوليو كان الربو غير مضبوط جيدا مع صفير ليلي مرتين أسبوعيا، فبدأ العلاج ببوديزونيد استنشاقي. تحسنت الأعراض في سبتمبر، وفي زيارة 8 ديسمبر لم تكن هناك أعراض ليلية وكان الأكسجين 99%. الخطة هي الاستمرار على الجرعة نفسها والمراجعة بعد 3 أشهر.',
    visits: [
      visit('v4', '2026-12-28T09:00:00Z', 'زكام خفيف دون أعراض صدرية.', 'Draft'),
      visit('v3', '2026-12-08T09:00:00Z', 'الربو مضبوط.', 'Signed'),
      visit('v2', '2026-09-29T09:00:00Z', 'الربو مضبوط جزئيا.', 'Signed'),
      visit('v1', '2026-07-21T09:00:00Z', 'ربو غير مضبوط جيدا.', 'Signed'),
    ],
  },
}

const patientRecord = (language: Language, patch: object = {}) => {
  const fields = Object.entries(patients[language]).filter(([key]) => key !== 'summary' && key !== 'visits')
  return { ...Object.fromEntries(fields), id: 'p1', phone: null, version: 1, ...patch }
}

const events = (job: object): Reply => (route) =>
  route.fulfill({
    contentType: 'text/event-stream',
    body: `retry: 600000\ndata: ${JSON.stringify(job)}\n\n`,
  })

const summaryJob = (job: object): Api => ({
  'POST /api/patients/p1/ai/summary': { status: 202, body: { jobId: 's1' } },
  'GET /api/ai/jobs/s1/events': events(job),
})

const patientPage: Screen = {
  name: 'patient page',
  path: '/patients/p1',
  api: (language) => ({
    'GET /api/patients/p1': { body: patientRecord(language) },
    'GET /api/patients/p1/visits': { body: patients[language].visits },
    ...summaryJob({
      status: 'Completed',
      result: { summary: patients[language].summary, visitsUsed: 3, model: 'Qwen3.5-4B' },
    }),
  }),
  ready: (page) => page.locator('section[aria-busy="false"]'),
}

const listReply = (items: object[], total = items.length): Reply => ({
  body: { items, page: 1, pageSize: 20, total },
})

const patientList: Screen = {
  name: 'patient list',
  path: '/patients',
  api: (language) => ({
    'GET /api/patients?search=&page=1': listReply(
      [patientRecord(language), patientRecord(language === 'en' ? 'ar' : 'en', { id: 'p2' })],
      45,
    ),
  }),
  ready: (page) => page.getByRole('list').getByRole('link').first(),
}

const newPatient: Screen = {
  name: 'new patient',
  path: '/patients/new',
  api: () => ({}),
  ready: (page) => page.locator('form textarea').last(),
}

const editPatient: Screen = {
  name: 'edit patient',
  path: '/patients/p1/edit',
  api: (language) => ({ 'GET /api/patients/p1': { body: patientRecord(language) } }),
  ready: (page) => page.locator('form textarea').last(),
}

const visitText = {
  en: {
    rawNotes: 'cough 3 days, no fever, chest clear',
    subjective: 'Cough for 3 days without fever.',
    objective: 'Chest clear. Temperature 36.8.',
    assessment: 'Likely viral upper respiratory infection.',
    plan: 'Fluids and rest. Return if fever starts.',
  },
  ar: {
    rawNotes: 'سعال منذ 3 أيام دون حرارة',
    subjective: 'سعال منذ 3 أيام دون حرارة.',
    objective: 'الصدر سليم. الحرارة 36.8.',
    assessment: 'التهاب فيروسي في الجهاز التنفسي العلوي على الأرجح.',
    plan: 'سوائل وراحة. المراجعة عند ظهور حرارة.',
  },
}

const visitRecord = (language: Language, patch: object = {}) => ({
  id: 'v1',
  patientId: 'p1',
  doctorId: 'd1',
  ...visitText[language],
  status: 'Draft',
  aiDrafted: true,
  aiModel: 'Qwen3.5-4B',
  createdAt: '2026-12-28T09:00:00Z',
  signedAt: null,
  version: 1,
  ...patch,
})

const signed = { status: 'Signed', signedAt: '2026-12-28T10:00:00Z' }

const visitScreen = (name: string, patch: object = {}): Screen => ({
  name,
  path: '/visits/v1',
  api: (language) => ({ 'GET /api/visits/v1': { body: visitRecord(language, patch) } }),
  ready: (page) => page.locator('textarea').last(),
})

const visitDraft = visitScreen('visit draft')
const visitSigned = visitScreen('signed visit', signed)

const screens: Screen[] = [
  signIn,
  home,
  patientPage,
  aiSettings,
  patientList,
  newPatient,
  editPatient,
  visitDraft,
  visitSigned,
]

let unanswered: string[] = []

test.beforeEach(() => {
  unanswered = []
})

test.afterEach(() => {
  expect(unanswered, 'API calls without a made-up answer').toEqual([])
})

async function open(
  page: Page,
  screen: Screen,
  language: Language = 'en',
  { api = {}, fullName = 'Doctor User' }: { api?: Api; fullName?: string } = {},
) {
  let preferredLanguage: Language = language
  const answers: Api = {
    'GET /api/auth/me': (route) =>
      route.fulfill({
        json: { id: 'd1', email: 'doctor@example.test', fullName, role: screen.role ?? 'Doctor', preferredLanguage },
      }),
    'PUT /api/auth/me/language': (route) => {
      preferredLanguage = (route.request().postDataJSON() as { language: Language }).language
      return route.fulfill({ status: 204 })
    },
    ...screen.api(language),
    ...api,
  }
  await page.addInitScript((value) => localStorage.setItem('hospitalai.language', value), language)
  await page.route(
    (url) => url.pathname.startsWith('/api/'),
    (route) => {
      const url = new URL(route.request().url())
      const key = `${route.request().method()} ${url.pathname}${url.search}`
      const reply = answers[key]
      if (!reply) {
        unanswered.push(key)
        return route.fulfill({ status: 500, json: { title: 'No made-up answer' } })
      }
      if (typeof reply === 'function') return reply(route)
      const status = reply.status ?? 200
      return reply.body === undefined ? route.fulfill({ status }) : route.fulfill({ status, json: reply.body })
    },
  )
  await page.goto(screen.path)
  await expect(screen.ready(page, language)).toBeVisible()
  await page.evaluate(() => document.fonts.ready)
}

const sidewaysScroll = (page: Page) =>
  page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)

const smallControls = (page: Page) =>
  page.locator('a, button, input, select, textarea').evaluateAll((controls) =>
    controls
      .map((control) => ({ control, box: control.getBoundingClientRect() }))
      .filter(({ box }) => box.width > 0 && (Math.round(box.height) < 44 || Math.round(box.width) < 44))
      .map(({ control, box }) => `${control.outerHTML.slice(0, 80)} is ${box.width}x${box.height}`),
  )

const overlaps = (page: Page) =>
  page.locator('aside bdi, aside button, main dt, main dd').evaluateAll((elements) => {
    const texts = elements
      .map((element) => {
        const range = document.createRange()
        range.selectNodeContents(element)
        return { text: element.textContent, box: element.matches('button') ? element.getBoundingClientRect() : range.getBoundingClientRect() }
      })
      .filter(({ box }) => box.width > 0)
    return texts.flatMap((a, i) =>
      texts
        .slice(i + 1)
        .filter(
          (b) =>
            Math.min(a.box.right, b.box.right) - Math.max(a.box.left, b.box.left) > 1 &&
            Math.min(a.box.bottom, b.box.bottom) - Math.max(a.box.top, b.box.top) > 8,
        )
        .map((b) => `${a.text} over ${b.text}`),
    )
  })

const box = async (locator: Locator) => (await locator.boundingBox())!

const style = (locator: Locator, property: string) =>
  locator.evaluate((element, name) => getComputedStyle(element).getPropertyValue(name), property)

const never: Reply = () => new Promise<void>(() => {})

async function tabThrough(page: Page) {
  const count = await page.locator('a[href], button:enabled, input, select, textarea').count()
  const problems: string[] = []
  for (let i = 0; i < count; i++) {
    await page.keyboard.press('Tab')
    const problem = await page.evaluate(
      ({ white, ink }) => {
        const element = document.activeElement as HTMLElement
        const ring = getComputedStyle(element)
        const name = element.outerHTML.slice(0, 80)
        const expected = element.closest('[data-on-banner]') ? white : ink
        if (ring.outlineStyle !== 'solid' || ring.outlineWidth !== '3px') return `${name}: no 3px ring`
        if (parseFloat(ring.outlineOffset) < 2) return `${name}: no gap`
        if (ring.outlineColor !== expected) return `${name}: ring is ${ring.outlineColor}`
        const bar = document.querySelector('nav')
        if (!bar || bar.contains(element) || getComputedStyle(bar).position !== 'fixed') return null
        const hidden = element.getBoundingClientRect().bottom > bar.getBoundingClientRect().top + 1
        return hidden ? `${name}: under the bottom bar` : null
      },
      { white: rgb.white, ink: rgb.ink },
    )
    if (problem) problems.push(problem)
  }
  return problems
}

for (const screen of screens) {
  for (const language of languages) {
    test.describe(`${screen.name}, ${language}`, () => {
      test('fits every width, with controls large enough to touch', async ({ page }) => {
        await open(page, screen, language)
        for (const width of widths) {
          await page.setViewportSize({ width, height: 800 })
          expect(await sidewaysScroll(page), `sideways scroll at ${width}`).toBeLessThanOrEqual(0)
          expect(await smallControls(page), `small controls at ${width}`).toEqual([])
        }
      })

      test('still fits a phone when the text is twice as large', async ({ page }) => {
        await open(page, screen, language)
        await page.addStyleTag({ content: 'html { font-size: 200% }' })
        for (const width of [320, 390]) {
          await page.setViewportSize({ width, height: 800 })
          expect(await sidewaysScroll(page), `sideways scroll at ${width}`).toBeLessThanOrEqual(0)
          expect(await overlaps(page), `texts over each other at ${width}`).toEqual([])
        }
      })

      for (const size of [phone, desktop]) {
        test(`shows where the focus is at ${size.width}`, async ({ page }) => {
          await page.setViewportSize(size)
          await open(page, screen, language)
          expect(await tabThrough(page)).toEqual([])
        })
      }

      test('asks no other address for anything and draws with its own font', async ({ page, baseURL }) => {
        const elsewhere: string[] = []
        page.on('request', (request) => {
          if (new URL(request.url()).origin !== new URL(baseURL!).origin) elsewhere.push(request.url())
        })
        await open(page, screen, language)
        const family = language === 'ar' ? 'Tajawal' : 'Poppins'
        expect(await style(page.locator('body'), 'font-family')).toMatch(new RegExp(`^"?${family}`))
        await expect
          .poll(() =>
            page.evaluate(() => [...document.fonts].filter((f) => f.status === 'loaded').map((f) => f.family)),
          )
          .toContain(family)
        expect(elsewhere).toEqual([])
      })

      test('stays usable when the fonts do not load', async ({ page }) => {
        await page.route('**/*.woff2', (route) => route.abort())
        await page.setViewportSize(phone)
        await open(page, screen, language)
        const control = screen.firstControl?.(page) ?? page.getByRole('navigation').getByRole('link').first()
        await expect(control).toBeVisible()
        expect(await sidewaysScroll(page)).toBeLessThanOrEqual(0)
      })

      test('moves nothing when the system asks for reduced motion', async ({ page }) => {
        await page.emulateMedia({ reducedMotion: 'reduce' })
        await open(page, screen, language)
        const moving = await page.locator('body *').evaluateAll((elements) =>
          elements
            .filter((element) => {
              const { transitionDuration, animationName } = getComputedStyle(element)
              return animationName !== 'none' || transitionDuration.split(', ').some((d) => d !== '0s')
            })
            .map((element) => element.outerHTML.slice(0, 80)),
        )
        expect(moving).toEqual([])
      })
    })
  }
}

test.describe('shell', () => {
  const brand = (page: Page) => page.locator('aside bdi').first()
  const signOut = (page: Page) => page.getByRole('button', { name: en.nav.logout })
  const toArabic = (page: Page) => page.getByRole('button', { name: en.language.ar, exact: true })

  test('is a white side menu that stays in view on a wide screen', async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 400 })
    await open(page, home)
    const menu = page.locator('aside')
    expect(await style(menu, 'background-color')).toBe(rgb.white)
    expect((await box(menu)).width).toBe(232)
    await page.evaluate(() => {
      document.querySelector('main')!.style.height = '2000px'
      window.scrollTo(0, 1000)
    })
    expect((await box(menu)).y).toBe(0)
    await expect(page.locator('aside').getByText('Doctor User')).toBeVisible()
    await expect(signOut(page)).toHaveText(en.nav.logout)
  })

  for (const language of languages) {
    test(`is a top row and a bottom bar below 768, ${language}`, async ({ page }) => {
      await page.setViewportSize({ width: 767, height: 800 })
      await open(page, home, language)
      const t = texts[language]
      const bar = await box(page.getByRole('navigation'))
      expect(bar.y + bar.height).toBe(800)
      expect(bar.width).toBe(767)
      const row = await Promise.all(
        [
          brand(page),
          page.getByRole('button', { name: language === 'ar' ? t.language.en : t.language.ar, exact: true }),
          page.getByRole('button', { name: t.nav.logout }),
        ].map(box),
      )
      const middles = row.map((b) => Math.round(b.y + b.height / 2))
      expect(Math.max(...middles) - Math.min(...middles)).toBeLessThanOrEqual(2)
      expect(row[2].width).toBeLessThanOrEqual(48)
      await expect(page.locator('aside').getByText('Doctor User')).toBeHidden()
    })
  }

  test('keeps the bar at the bottom and clear of the end of the page', async ({ page }) => {
    await page.setViewportSize(phone)
    await open(page, home)
    const bar = page.getByRole('navigation')
    expect((await box(bar)).y + (await box(bar)).height).toBe(phone.height)
    await page.evaluate(() => {
      const end = document.createElement('p')
      end.id = 'end'
      end.textContent = 'end'
      end.style.marginTop = '2000px'
      document.querySelector('main')!.append(end)
      window.scrollTo(0, document.body.scrollHeight)
    })
    const end = await box(page.locator('#end'))
    expect((await box(bar)).y + (await box(bar)).height).toBe(phone.height)
    expect(end.y + end.height).toBeLessThanOrEqual((await box(bar)).y)
  })

  test('turns the language button off while the change runs', async ({ page }) => {
    let release = () => {}
    const held = new Promise<void>((resolve) => {
      release = resolve
    })
    await open(page, home, 'en', {
      api: { 'PUT /api/auth/me/language': (route) => held.then(() => route.fulfill({ status: 500 })) },
    })
    await toArabic(page).click()
    await expect(toArabic(page)).toBeDisabled()
    release()
    await expect(toArabic(page)).toBeEnabled()
  })

  for (const width of [320, 390, 768, 1280]) {
    test(`shows a failed language change without breaking the row at ${width}`, async ({ page }) => {
      await page.setViewportSize({ width, height: 800 })
      await open(page, home, 'en', { api: { 'PUT /api/auth/me/language': { status: 500 } } })
      const before = await box(toArabic(page))
      await toArabic(page).click()
      const error = page.getByRole('alert')
      await expect(error).toHaveText(en.language.changeFailed)
      const button = await box(toArabic(page))
      if (width < 768) expect(button.y).toBe(before.y)
      expect((await box(error)).y).toBeGreaterThanOrEqual(button.y + button.height)
      expect(await sidewaysScroll(page)).toBeLessThanOrEqual(0)
    })
  }
})

test.describe('sign-in', () => {
  const card = (page: Page) => page.locator('main form')
  const drawing = (page: Page) => page.locator('[data-drawing]')

  test('fits a phone without scrolling and without the drawing', async ({ page }) => {
    await page.setViewportSize(phone)
    await open(page, signIn)
    await expect(drawing(page)).toBeHidden()
    expect(await page.evaluate(() => document.documentElement.scrollHeight)).toBe(phone.height)
  })

  for (const language of languages) {
    test(`puts the drawing on a blue panel beside the form from 768, ${language}`, async ({ page }) => {
      await page.setViewportSize({ width: 768, height: 800 })
      await open(page, signIn, language)
      await expect(drawing(page)).toBeVisible()
      expect(await style(drawing(page).locator('..'), 'background-color')).toBe(rgb.main)
      const art = await box(drawing(page))
      const form = await box(card(page))
      expect(art.x > form.x).toBe(language === 'en')
      expect(language === 'en' ? art.x - (form.x + form.width) : form.x - (art.x + art.width)).toBeGreaterThan(0)
    })
  }
})

test.describe('doctor home', () => {
  const drawing = (page: Page) => page.locator('[data-drawing]')

  test('shows the drawing on the blue banner from 768 only', async ({ page }) => {
    await page.setViewportSize({ width: 767, height: 800 })
    await open(page, home)
    await expect(drawing(page)).toBeHidden()
    await page.setViewportSize({ width: 768, height: 800 })
    await expect(drawing(page)).toBeVisible()
    expect(await style(page.locator('header[data-on-banner]'), 'background-color')).toBe(rgb.main)
  })

  test('wraps a 200-character name', async ({ page }) => {
    await page.setViewportSize({ width: 320, height: 800 })
    await open(page, home, 'en', { fullName: 'N'.repeat(200) })
    expect(await sidewaysScroll(page)).toBeLessThanOrEqual(0)
  })
})

test.describe('AI settings page', () => {
  test('keeps a long model name inside its cards at 320', async ({ page }) => {
    const model = `unsloth/${'Qwen'.repeat(25)}`
    await page.setViewportSize({ width: 320, height: 800 })
    await open(page, aiSettings, 'en', { api: aiAnswers(model) })
    expect(await sidewaysScroll(page)).toBeLessThanOrEqual(0)
    const form = await box(page.locator('main form'))
    const select = await box(page.getByLabel(en.aiSettings.model, { exact: true }))
    expect(select.x + select.width).toBeLessThanOrEqual(form.x + form.width)
  })
})

test.describe('patient page', () => {
  const t = en
  const section = (page: Page, title: string) =>
    page.locator('section').filter({ has: page.getByRole('heading', { name: title, exact: true }) })
  const banner = (page: Page) => page.locator('header[data-on-banner]')
  const allergies = (page: Page) => section(page, t.patients.allergies)
  const summary = (page: Page) => section(page, t.copilot.summaryTitle)
  const history = (page: Page) => section(page, t.visits.history)
  const heading = (page: Page) => page.getByRole('heading', { level: 1 })
  const withPatient = (patch: object): Api => ({ 'GET /api/patients/p1': { body: patientRecord('en', patch) } })

  for (const language of languages) {
    test(`puts allergies and conditions in a 260 px side column from 1024, ${language}`, async ({ page }) => {
      await page.setViewportSize({ width: 1024, height: 800 })
      await open(page, patientPage, language)
      const side = await box(section(page, texts[language].patients.allergies))
      const wide = await box(page.locator('section[aria-busy]'))
      expect(side.width).toBe(260)
      expect(side.y).toBe(wide.y)
      expect(side.x > wide.x).toBe(language === 'en')

      await page.setViewportSize({ width: 1023, height: 800 })
      const stacked = await box(section(page, texts[language].patients.allergies))
      expect(stacked.width).toBe((await box(banner(page))).width)
      expect((await box(page.locator('section[aria-busy]'))).y).toBeGreaterThan(stacked.y)
    })
  }

  for (const [name, reply, text] of [
    ['loading', never, t.errors.loading],
    ['failed', { status: 500 }, t.login.failed],
    ['not found', { status: 404 }, t.errors.notFound],
  ] as const) {
    test(`shows that the patient is ${name}`, async ({ page }) => {
      const api: Api = { 'GET /api/patients/p1': reply, 'GET /api/patients/p1/visits': { body: [] } }
      await open(page, { ...patientPage, ready: () => page.getByText(text) }, 'en', { api })
      expect(await sidewaysScroll(page)).toBeLessThanOrEqual(0)
    })
  }

  test('shows allergies in white on solid red, right after the banner', async ({ page }) => {
    await page.setViewportSize(phone)
    await open(page, patientPage)
    expect(await style(allergies(page), 'background-color')).toBe(rgb.danger)
    expect(await style(allergies(page).getByText('Penicillin'), 'color')).toBe(rgb.white)
    const gap = (await box(allergies(page))).y - (await box(banner(page))).y - (await box(banner(page))).height
    expect(gap).toBeGreaterThan(0)
    expect(gap).toBeLessThanOrEqual(24)
  })

  test('shows no allergies on a white card', async ({ page }) => {
    await open(page, patientPage, 'en', { api: withPatient({ allergies: [] }) })
    expect(await style(allergies(page), 'background-color')).toBe(rgb.white)
  })

  test('grows to show 20 allergies of 100 characters', async ({ page }) => {
    await page.setViewportSize({ width: 320, height: 800 })
    const many = Array.from({ length: 20 }, (_, i) => `${i}`.padEnd(100, 'x'))
    await open(page, patientPage, 'en', { api: withPatient({ allergies: many }) })
    const clipped = await allergies(page).evaluate((e) => e.scrollHeight - e.clientHeight + e.scrollWidth - e.clientWidth)
    expect(clipped).toBe(0)
    expect(await sidewaysScroll(page)).toBeLessThanOrEqual(0)
  })

  for (const width of [320, 1280]) {
    test(`breaks a very long name inside the banner and never splits the age at ${width}`, async ({ page }) => {
      await page.setViewportSize({ width, height: 800 })
      await open(page, patientPage, 'en', { api: withPatient({ firstName: 'x'.repeat(100) }) })
      const name = await box(heading(page))
      const card = await box(banner(page))
      expect(name.x + name.width).toBeLessThanOrEqual(card.x + card.width)
      expect(await sidewaysScroll(page)).toBeLessThanOrEqual(0)
      const age = banner(page).getByText(/^\d+ years$/)
      expect(await age.evaluate((e) => e.getClientRects().length)).toBe(1)
    })
  }

  test('turns Start visit off while it runs and shows its failure below the allergies', async ({ page }) => {
    let release = () => {}
    const held = new Promise<void>((resolve) => {
      release = resolve
    })
    await page.setViewportSize(phone)
    await open(page, patientPage, 'en', {
      api: { 'POST /api/visits': (route) => held.then(() => route.fulfill({ status: 500 })) },
    })
    const start = page.getByRole('button', { name: t.visits.start })
    await start.click()
    await expect(start).toBeDisabled()
    release()
    const error = page.getByRole('alert')
    await expect(error).toHaveText(t.login.failed)
    const below = await box(allergies(page))
    expect((await box(error)).y).toBeGreaterThanOrEqual(below.y + below.height)
    expect((await box(section(page, t.patients.conditions))).y).toBeGreaterThan((await box(error)).y)
  })

  for (const [name, job, text] of [
    ['waiting in the queue', { status: 'Queued', position: 2 }, t.copilot.queued.replace('{{position}}', '2')],
    ['being made', { status: 'Running', position: null }, t.copilot.summarizing],
  ] as const) {
    test(`shows a summary that is ${name}`, async ({ page }) => {
      const api = summaryJob(job)
      await open(page, { ...patientPage, ready: () => page.getByText(text) }, 'en', { api })
      await expect(summary(page)).toHaveAttribute('aria-busy', 'true')
      await expect(summary(page).getByRole('button', { name: t.copilot.regenerate })).toBeDisabled()
      await expect(summary(page).getByRole('status').locator('svg')).toBeVisible()
      await expect(page.getByRole('link', { name: t.patients.edit })).toBeEnabled()
    })
  }

  for (const [name, status, code, text] of [
    ['the AI is down', 503, 'ai_unavailable', t.copilot.unavailable],
    ['there are too many requests', 429, 'ai_jobs.too_many', t.copilot.tooMany],
  ] as const) {
    test(`offers to try the summary again when ${name}`, async ({ page }) => {
      const api: Api = { 'POST /api/patients/p1/ai/summary': { status, body: { title: 'x', code } } }
      await open(page, patientPage, 'en', { api })
      await expect(summary(page).getByRole('alert')).toHaveText(text)
      await expect(summary(page).getByRole('button', { name: t.copilot.retry })).toBeEnabled()
      await expect(page.getByRole('button', { name: t.visits.start })).toBeEnabled()
    })
  }

  test('colours draft rows yellow and signed rows white', async ({ page }) => {
    await open(page, patientPage)
    const rows = history(page).getByRole('link')
    await expect(rows.first()).toHaveAccessibleName(/^Dec 28, 2026 .*Draft$/)
    expect(await style(rows.first(), 'background-color')).toBe(rgb.draftPale)
    expect(await style(rows.nth(1), 'background-color')).toBe(rgb.white)
  })

  test('cuts a long assessment after two lines', async ({ page }) => {
    await page.setViewportSize({ width: 320, height: 800 })
    const long = visit('v1', '2026-06-01T09:00:00Z', 'Long assessment. '.repeat(470), 'Signed')
    await open(page, patientPage, 'en', { api: { 'GET /api/patients/p1/visits': { body: [long] } } })
    const text = history(page).getByText(/^Long assessment/)
    const lineHeight = parseFloat(await style(text, 'line-height'))
    expect((await box(text)).height).toBeLessThanOrEqual(lineHeight * 2 + 1)
    expect(await sidewaysScroll(page)).toBeLessThanOrEqual(0)
  })

  for (const [name, reply, text] of [
    ['loading', never, t.errors.loading],
    ['failed', { status: 500 }, t.login.failed],
    ['empty', { body: [] }, t.visits.none],
  ] as const) {
    test(`shows visits that are ${name} inside their card`, async ({ page }) => {
      await open(page, patientPage, 'en', { api: { 'GET /api/patients/p1/visits': reply } })
      await expect(history(page).getByText(text)).toBeVisible()
    })
  }

  test('ends above the bottom bar on a phone', async ({ page }) => {
    await page.setViewportSize(phone)
    await open(page, patientPage)
    await page.evaluate(() => window.scrollTo(0, document.body.scrollHeight))
    const end = await box(history(page))
    const bar = await box(page.getByRole('navigation'))
    expect(bar.y + bar.height).toBe(phone.height)
    expect(end.y + end.height).toBeLessThanOrEqual(bar.y)
  })
})

test.describe('patient list', () => {
  const listed = 'GET /api/patients?search=&page=1'
  const rows = (page: Page) => page.getByRole('list').getByRole('link')

  for (const [name, reply, text] of [
    ['loading', never, en.errors.loading],
    ['failed', { status: 500 }, en.login.failed],
    ['empty', listReply([]), en.patients.empty],
  ] as const) {
    test(`keeps the search when the list is ${name}`, async ({ page }) => {
      await open(page, { ...patientList, ready: (p) => p.getByText(text) }, 'en', { api: { [listed]: reply } })
      await expect(page.getByRole('searchbox')).toBeVisible()
      await expect(page.getByRole('button', { name: en.patients.searchSubmit })).toBeEnabled()
    })
  }

  test('turns Previous off on the first page and Next off on the last', async ({ page }) => {
    const api: Api = {
      'GET /api/patients?search=&page=2': listReply([patientRecord('en')], 45),
      'GET /api/patients?search=&page=3': listReply([patientRecord('en')], 45),
    }
    await open(page, patientList, 'en', { api })
    const previous = page.getByRole('button', { name: en.patients.previous })
    const next = page.getByRole('button', { name: en.patients.next })
    await expect(previous).toBeDisabled()
    await next.click()
    await expect(page.getByText('Page 2 of 3')).toBeVisible()
    await next.click()
    await expect(page.getByText('Page 3 of 3')).toBeVisible()
    await expect(next).toBeDisabled()
    await expect(previous).toBeEnabled()
  })

  test('moves Search to its own line on a narrow phone and keeps New patient whole', async ({ page }) => {
    await page.setViewportSize({ width: 320, height: 800 })
    await open(page, patientList)
    const add = await box(page.getByRole('link', { name: en.patients.new }))
    expect(add.height).toBeLessThanOrEqual(48)
    expect(add.x + add.width).toBeLessThanOrEqual(320)
    const field = await box(page.getByRole('searchbox'))
    const search = await box(page.getByRole('button', { name: en.patients.searchSubmit }))
    expect(search.y).toBeGreaterThanOrEqual(field.y + field.height)
  })

  test('breaks a very long name inside its card', async ({ page }) => {
    await page.setViewportSize({ width: 320, height: 800 })
    await open(page, patientList, 'en', {
      api: { [listed]: listReply([patientRecord('en', { firstName: 'x'.repeat(100) })]) },
    })
    expect(await sidewaysScroll(page)).toBeLessThanOrEqual(0)
    const row = await box(rows(page).first())
    const name = await box(rows(page).first().locator('bdi').first())
    expect(name.x + name.width).toBeLessThanOrEqual(row.x + row.width)
  })
})

test.describe('patient form', () => {
  const field = (page: Page, label: string) => page.getByLabel(label, { exact: true })
  const save = (page: Page) => page.getByRole('button', { name: en.common.save })

  test('has two columns from 768 and one below', async ({ page }) => {
    await page.setViewportSize({ width: 768, height: 900 })
    await open(page, newPatient)
    const first = field(page, en.patients.form.firstName)
    const last = field(page, en.patients.form.lastName)
    expect((await box(last)).y).toBe((await box(first)).y)
    await page.setViewportSize({ width: 767, height: 900 })
    expect((await box(last)).y).toBeGreaterThan((await box(first)).y)
  })

  test('marks wrong fields with a red border', async ({ page }) => {
    await open(page, newPatient)
    await save(page).click()
    const first = field(page, en.patients.form.firstName)
    await expect(first).toHaveAttribute('aria-invalid', 'true')
    expect(await style(first, 'border-top-color')).toBe('rgb(179, 38, 30)')
  })

  for (const [name, reply, text] of [
    ['loading', never, en.errors.loading],
    ['failed', { status: 500 }, en.login.failed],
    ['not found', { status: 404 }, en.errors.notFound],
  ] as const) {
    test(`shows that the patient to edit is ${name}`, async ({ page }) => {
      const api: Api = { 'GET /api/patients/p1': reply }
      await open(page, { ...editPatient, ready: (p) => p.getByText(text) }, 'en', { api })
      await expect(page.locator('form')).toHaveCount(0)
    })
  }

  test('puts Reload below the conflict text on a phone', async ({ page }) => {
    await page.setViewportSize(phone)
    await open(page, editPatient, 'en', {
      api: { 'PUT /api/patients/p1': { status: 409, body: { title: 'x', code: 'patients.stale' } } },
    })
    await field(page, en.patients.form.lastName).fill('Changed')
    await save(page).click()
    const text = await box(page.getByText(en.patients.form.conflict))
    const reload = await box(page.getByRole('button', { name: en.visits.reload }))
    expect(reload.y).toBeGreaterThanOrEqual(text.y + text.height)
  })
})

test.describe('visit page', () => {
  const fields = (page: Page) => page.locator('textarea')
  const buttons = (page: Page) =>
    [en.copilot.draft, en.visits.save, en.visits.sign].map((name) => page.getByRole('button', { name, exact: true }))

  for (const [name, reply, text] of [
    ['loading', never, en.errors.loading],
    ['failed', { status: 500 }, en.login.failed],
    ['not found', { status: 404 }, en.errors.notFound],
  ] as const) {
    test(`shows that the visit is ${name}`, async ({ page }) => {
      const api: Api = { 'GET /api/visits/v1': reply }
      await open(page, { ...visitDraft, ready: (p) => p.getByText(text) }, 'en', { api })
      await expect(fields(page)).toHaveCount(0)
    })
  }

  test('puts a signed note on a grey ground, read-only, in ink, with no actions', async ({ page }) => {
    await open(page, visitSigned)
    for (const field of await fields(page).all()) {
      await expect(field).not.toBeEditable()
      expect(await style(field, 'background-color')).toBe('rgb(237, 242, 249)')
      expect(await style(field, 'color')).toBe(rgb.ink)
    }
    for (const button of buttons(page)) await expect(button).toHaveCount(0)
  })

  test('drops the AI draft label and the yellow once an AI draft is signed', async ({ page }) => {
    await open(page, visitSigned)
    await expect(page.getByText(en.visits.status.Signed, { exact: true })).toBeVisible()
    await expect(page.getByText(en.copilot.badge, { exact: true })).toHaveCount(0)
    const plan = page.getByLabel(en.visits.fields.plan)
    expect(await plan.evaluate((field) => getComputedStyle(field.closest('.shadow-card')!).backgroundColor)).toBe(rgb.white)
  })

  test('puts pale yellow behind the SOAP fields of an AI draft only', async ({ page }) => {
    await open(page, visitDraft)
    const ground = (label: string) =>
      page.getByLabel(label).evaluate((field) => getComputedStyle(field.closest('.shadow-card')!).backgroundColor)
    expect(await ground(en.visits.fields.plan)).toBe(rgb.draftPale)
    expect(await ground(en.visits.fields.rawNotes)).toBe(rgb.white)
    await expect(page.getByText(en.copilot.badge, { exact: true })).toBeVisible()
  })

  test('scrolls 8000 characters inside the field', async ({ page }) => {
    await page.setViewportSize({ width: 320, height: 800 })
    await open(page, visitDraft, 'en', {
      api: { 'GET /api/visits/v1': { body: visitRecord('en', { plan: 'x'.repeat(8000) }) } },
    })
    const plan = page.getByLabel(en.visits.fields.plan)
    expect(await plan.evaluate((e) => e.scrollHeight > e.clientHeight)).toBe(true)
    expect(await plan.evaluate((e) => e.scrollWidth - e.clientWidth)).toBe(0)
    expect(await sidewaysScroll(page)).toBeLessThanOrEqual(0)
  })

  test('wraps the three buttons at 320 in Arabic, each fully readable', async ({ page }) => {
    await page.setViewportSize({ width: 320, height: 800 })
    await open(page, visitDraft, 'ar')
    for (const name of [ar.copilot.draft, ar.visits.save, ar.visits.sign]) {
      const button = page.getByRole('button', { name, exact: true })
      expect(await button.evaluate((e) => e.scrollWidth - e.clientWidth)).toBe(0)
      const shape = await box(button)
      expect(shape.x).toBeGreaterThanOrEqual(0)
      expect(shape.x + shape.width).toBeLessThanOrEqual(320)
    }
  })
})
