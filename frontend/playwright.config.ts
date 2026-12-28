import { defineConfig } from '@playwright/test'

export default defineConfig({
  testDir: 'e2e',
  workers: 1,
  timeout: 10 * 60_000,
  forbidOnly: !!process.env.CI,
  reporter: process.env.CI ? [['list'], ['html', { open: 'never' }]] : 'list',
  grepInvert: process.env.E2E_SCREENSHOTS ? undefined : /@screenshots/,
  use: {
    baseURL: process.env.E2E_URL ?? 'http://localhost:8088',
    channel: process.env.E2E_CHANNEL,
    locale: 'en-GB',
    trace: 'retain-on-failure',
    viewport: { width: 1280, height: 900 },
  },
})
