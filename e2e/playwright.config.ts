import { defineConfig, devices } from '@playwright/test'
import os from 'node:os'
import path from 'node:path'

/**
 * Browser tests for the whole office. Starts the API (fresh SQLite database with the demo office)
 * and the web app, then drives several people in separate browser windows.
 *   cd e2e && npm install && npx playwright install chromium && npm test
 */
const API_PORT = 5181
const WEB_PORT = 5183
const db = path.join(os.tmpdir(), `unifyri-office-e2e-${process.pid}-${Date.now()}.db`)

export default defineConfig({
  testDir: './tests',
  // Tests share one office (like a real team), so they run one at a time.
  workers: 1,
  fullyParallel: false,
  timeout: 90_000,
  expect: { timeout: 10_000 },
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? [['list'], ['html', { open: 'never' }]] : 'list',
  use: {
    baseURL: `http://localhost:${WEB_PORT}`,
    viewport: { width: 1440, height: 1000 },
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'], viewport: { width: 1440, height: 1000 } } }],
  webServer: [
    {
      command: `dotnet run --project ../src/RemoteOffice.Api --no-launch-profile --urls http://localhost:${API_PORT}`,
      url: `http://localhost:${API_PORT}/health`,
      timeout: 180_000,
      reuseExistingServer: false,
      env: {
        ASPNETCORE_ENVIRONMENT: 'Development',
        Database__Provider: 'Sqlite',
        ConnectionStrings__Default: `Data Source=${db}`,
        Presence__TickSeconds: '1',
        Paperclip__PollSeconds: '1',
        Auth__Unifyri__LaunchSecret: 'e2e-unifyri-launch-secret-0123456789abcdef',
        Auth__Unifyri__LoginUrl: 'http://127.0.0.1:5196/office/open',
        Cors__Origins__0: `http://localhost:${WEB_PORT}`,
        DOTNET_NOLOGO: '1',
      },
    },
    {
      command: `npm run dev -- --port ${WEB_PORT} --strictPort`,
      cwd: '../web',
      url: `http://localhost:${WEB_PORT}`,
      timeout: 120_000,
      reuseExistingServer: false,
      env: { API_URL: `http://localhost:${API_PORT}` },
    },
  ],
})
