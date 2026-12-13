import { expect, test } from '@playwright/test'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { closeAll, signIn } from './helpers'

const logo = path.join(path.dirname(fileURLToPath(import.meta.url)), '..', 'fixtures', 'sample-logo.png')

// Named "zz-" so it runs last: it changes the company look for the rest of the run.
test('company look: admin sets name, logo and colours; everyone sees it; sign-in remembers it', async ({ browser }) => {
  const admin = await signIn(browser, 'admin@demo.local')
  const sara = await signIn(browser, 'sara@demo.local')
  await expect(sara.getByRole('button', { name: 'Company look' })).toHaveCount(0)

  await admin.getByRole('button', { name: 'Company look' }).click()
  await admin.getByLabel('Company name').fill('Blue Harbour Logistics')
  await admin.getByLabel('Office name').fill('Jeddah engineering floor')
  await admin.locator('.branding-dialog .file-btn input').setInputFiles(logo)
  await expect(admin.locator('.logo-preview img')).toBeVisible()

  // A floor colour too dark to read on is blocked before saving
  await admin.locator('.color-field input').nth(2).evaluate((el: HTMLInputElement) => {
    Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value')!.set!.call(el, '#333333')
    el.dispatchEvent(new Event('input', { bubbles: true }))
  })
  await expect(admin.locator('.branding-dialog .form-error', { hasText: 'too dark' })).toBeVisible()
  await expect(admin.getByRole('button', { name: 'Save company look' })).toBeDisabled()

  await admin.locator('.preset', { hasText: 'Harbour' }).click()
  await admin.getByRole('button', { name: 'Save company look' }).click()

  await expect(sara.locator('.brand-names strong')).toHaveText('Blue Harbour Logistics')
  await expect(sara.locator('.floor-sign img')).toBeVisible()
  await expect.poll(() => sara.evaluate(() => getComputedStyle(document.documentElement).getPropertyValue('--brand').trim())).toBe('#1d4e89')
  await expect(sara).toHaveTitle('Jeddah engineering floor · Blue Harbour Logistics')

  await sara.getByRole('button', { name: 'Sign out' }).click()
  await expect(sara.locator('.login-logo')).toBeVisible()
  await closeAll(admin, sara)
})
