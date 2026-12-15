import { expect, test } from '@playwright/test'

test('the app is called Unifyri Office', async ({ browser }) => {
  // A brand-new browser: no company look remembered yet
  const page = await (await browser.newContext()).newPage()
  await page.goto('/')
  await expect(page).toHaveTitle('Unifyri Office')
  await expect(page.locator('.login-product')).toHaveText('Unifyri Office')
  await page.context().close()
})
