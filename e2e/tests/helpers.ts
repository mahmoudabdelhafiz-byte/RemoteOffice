import { expect, type Browser, type Page } from '@playwright/test'

/** Opens a new browser window (own session) and signs in with a demo email. */
export async function signIn(browser: Browser, email: string): Promise<Page> {
  const context = await browser.newContext({ viewport: { width: 1440, height: 1000 } })
  const page = await context.newPage()
  await page.goto('/')
  await page.getByLabel('Work email').fill(email)
  await page.getByRole('button', { name: 'Enter the office' }).click()
  await expect(page.locator('.floor .room').first()).toBeVisible()
  // Wait until the live connection is up (presence for ourselves has arrived).
  await expect(page.locator('.status-trigger .status-text')).not.toHaveText('Offline')
  return page
}

export async function closeAll(...pages: Page[]) {
  for (const p of pages) await p.context().close()
}

/** The door/room card for someone's office. */
export const office = (page: Page, firstName: string) => page.locator(`.room-private:has-text("${firstName}'s office")`)
export const sharedRoom = (page: Page, name: string) => page.locator(`.room:has(h3:has-text("${name}"))`)

export async function setStatus(page: Page, choice: 'Door open' | 'Away' | '1 hour' | '30 minutes') {
  await page.locator('.status-trigger').click()
  if (choice === 'Door open' || choice === 'Away') await page.locator('.status-popover > button', { hasText: choice }).click()
  else await page.locator('.status-popover .chip', { hasText: choice }).click()
}

export interface WalkerInfo {
  x: number
  y: number
  hidden: boolean
  walking: boolean
  knocking: boolean
  bubble: string | null
}

/** Where someone's walking avatar is on a viewer's screen. */
export async function walker(page: Page, name: string): Promise<WalkerInfo | null> {
  return page.evaluate((n) => {
    const w = [...document.querySelectorAll<HTMLElement>('.walker')].find((e) => e.title === n)
    if (!w) return null
    const m = new DOMMatrixReadOnly(getComputedStyle(w).transform)
    return {
      x: Math.round(m.m41),
      y: Math.round(m.m42),
      hidden: w.classList.contains('is-hidden'),
      walking: w.classList.contains('is-walking'),
      knocking: w.classList.contains('is-knocking'),
      bubble: w.querySelector('.walker-bubble')?.textContent ?? null,
    }
  }, name)
}

/** Waits until the walker matches (walks take up to ~4.5 s). */
export async function expectWalker(page: Page, name: string, check: (w: WalkerInfo) => boolean, message: string) {
  await expect.poll(async () => {
    const w = await walker(page, name)
    return !!w && check(w)
  }, { message, timeout: 12_000 }).toBe(true)
}
