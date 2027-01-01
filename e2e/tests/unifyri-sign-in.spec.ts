import { expect, test } from '@playwright/test'
import { createHmac, randomUUID } from 'node:crypto'
import http from 'node:http'

const SECRET = 'e2e-unifyri-launch-secret-0123456789abcdef'
const b64 = (v: object | Buffer) => (Buffer.isBuffer(v) ? v : Buffer.from(JSON.stringify(v))).toString('base64url')

/** What Unifyri's server does (docs/UNIFYRI_INTEGRATION.md §7): a 2-minute pass, signed HS256. */
function pass(email: string, sub: string) {
  const now = Math.floor(Date.now() / 1000)
  const head = b64({ alg: 'HS256', typ: 'JWT' })
  const body = b64({ iss: 'unifyri', aud: 'unifyri-office', sub, email, iat: now, nbf: now, exp: now + 120, jti: randomUUID() })
  return `${head}.${body}.${b64(createHmac('sha256', SECRET).update(`${head}.${body}`).digest())}`
}

/** A stand-in for Unifyri's "Open office" page for someone signed in to Unifyri as Sara. */
function fakeUnifyri() {
  return http.createServer((req, res) => {
    const url = new URL(req.url ?? '/', 'http://x')
    const back = url.searchParams.get('return')
    if (url.pathname !== '/office/open' || !back) return res.writeHead(404).end()
    res.writeHead(302, { Location: `${back}#token=${pass('sara@demo.local', 'unifyri-sara')}` }).end()
  })
}

test('People signed in to Unifyri open the office without signing in again', async ({ page }) => {
  const server = fakeUnifyri()
  await new Promise<void>((r) => server.listen(5196, '127.0.0.1', r))

  await page.goto('/')
  await page.getByRole('button', { name: 'Sign in with Unifyri' }).click()
  await expect(page.locator('.floor .room').first()).toBeVisible({ timeout: 20_000 })
  await expect(page).toHaveURL(/\/$/)
  await expect(page.getByText('Sara Hassan').first()).toBeVisible()

  // A link that was already used, or tampered with, gets a clear message
  await page.evaluate(() => localStorage.clear())
  await page.goto('/auth/unifyri#token=not-a-real-pass')
  await expect(page.getByRole('alert')).toContainText('Open the office from Unifyri again')

  server.close()
})
