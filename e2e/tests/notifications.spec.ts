import { expect, test } from '@playwright/test'
import { closeAll, office, signIn } from './helpers'

test('notifications: offered once, and a knock can be answered from its notification', async ({ browser }) => {
  const sara = await signIn(browser, 'sara@demo.local')
  const omar = await signIn(browser, 'omar@demo.local')

  // Test browsers start with notifications blocked; act like a fresh browser that hasn't been asked yet.
  await omar.context().addInitScript(() => {
    Object.defineProperty(Notification, 'permission', { get: () => 'default' })
  })
  await omar.reload()
  await expect(omar.locator('.status-trigger .status-text')).not.toHaveText('Offline')

  // The office offers notifications once; "Not now" is remembered.
  const prompt = omar.getByRole('region', { name: 'Notifications' })
  await expect(prompt).toContainText('Hear knocks while you work in other apps')
  await prompt.getByRole('button', { name: 'Not now' }).click()
  await expect(prompt).toHaveCount(0)
  await omar.reload()
  await expect(omar.locator('.status-trigger .status-text')).not.toHaveText('Offline')
  await expect(prompt).toHaveCount(0)
  // ...and stays in the status menu for later.
  await omar.locator('.status-trigger').click()
  await expect(omar.getByRole('menuitem', { name: /Turn on notifications/ })).toBeVisible()
  await omar.keyboard.press('Escape')
  await omar.locator('.status-trigger').click()

  // Sara knocks. Omar clicks "Come in" on the system notification, which opens the office with the answer.
  await office(sara, 'Omar').getByRole('button', { name: 'Knock' }).click()
  await sara.locator('.dialog').getByRole('button', { name: 'Knock' }).click()
  const card = omar.locator('.tray-card.incoming')
  await expect(card).toBeVisible()
  const knockId = await card.getAttribute('data-knock-id')
  expect(knockId).toMatch(/^[0-9a-f-]{36}$/)
  await omar.close()

  const fromNotification = await omar.context().newPage()
  await fromNotification.goto(`/?knock=${knockId}&answer=accept`)
  await expect(sara.locator('.call-panel')).toBeVisible()
  await expect(fromNotification.locator('.call-panel')).toBeVisible()
  // The answer is taken out of the address, so a reload doesn't answer again.
  await expect(fromNotification).toHaveURL(/\/$/)

  await sara.getByRole('button', { name: 'Leave call' }).click()
  await fromNotification.getByRole('button', { name: 'Leave call' }).click()
  await closeAll(sara, fromNotification)
})
