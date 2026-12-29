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
}

const home: Screen = {
  name: 'home',
  path: '/',
  api: () => ({}),
  ready: (page) => page.getByRole('heading', { level: 1 }),
}

const screens: Screen[] = [home]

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

const box = async (locator: Locator) => (await locator.boundingBox())!

const style = (locator: Locator, property: string) =>
  locator.evaluate((element, name) => getComputedStyle(element).getPropertyValue(name), property)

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
        await expect(page.getByRole('navigation').getByRole('link').first()).toBeVisible()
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
    await expect(page.getByText('Doctor User')).toBeVisible()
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
      await expect(page.getByText('Doctor User')).toBeHidden()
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
