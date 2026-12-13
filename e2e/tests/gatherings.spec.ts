import { expect, test } from '@playwright/test'
import { closeAll, setStatus, sharedRoom, signIn } from './helpers'

test('coffee time: free people walk over, busy people are not moved, Not now is reported', async ({ browser }) => {
  const sara = await signIn(browser, 'sara@demo.local')
  const omar = await signIn(browser, 'omar@demo.local')
  const lina = await signIn(browser, 'lina@demo.local')
  const youssef = await signIn(browser, 'youssef@demo.local')
  await setStatus(youssef, '1 hour')

  await sara.getByRole('button', { name: 'Coffee time' }).click()
  await expect(sara.locator('#coffee-title')).toBeVisible()
  await sara.getByRole('button', { name: 'Call coffee time' }).click()

  await expect(omar.locator('.tray-card.invite .context')).toContainText('Walking over in')
  await expect(youssef.locator('.tray-card.invite .context')).toContainText('won’t be moved')
  await lina.locator('.tray-card.invite').getByRole('button', { name: 'Not now' }).click()
  await expect(sara.locator('.tray-card.notice', { hasText: "Lina Farouk can't join" })).toBeVisible()

  // Omar's countdown runs out and he joins Sara in the lounge
  await expect(sharedRoom(lina, 'Lounge').locator('.seated')).toHaveCount(2, { timeout: 20_000 })
  await expect(sharedRoom(lina, 'Lounge').locator('.seated')).toHaveCount(2)

  // The same person can't call it again straight away
  await sara.getByRole('button', { name: 'Coffee time' }).click()
  await sara.getByRole('button', { name: 'Call coffee time' }).click()
  await expect(sara.locator('.tray-card.notice', { hasText: 'a few minutes ago' })).toBeVisible()

  await setStatus(youssef, 'Door open')
  await closeAll(sara, omar, lina, youssef)
})

test('start meeting: pick people and a room, offline invitees get a message', async ({ browser }) => {
  const omar = await signIn(browser, 'omar@demo.local')
  const lina = await signIn(browser, 'lina@demo.local')
  const sara = await signIn(browser, 'sara@demo.local')

  await omar.getByRole('button', { name: 'Start meeting' }).click()
  await omar.getByPlaceholder('Sprint review').fill('Gate API design')
  await omar.locator('.pick', { hasText: 'Lina Farouk' }).click()
  await omar.locator('.pick', { hasText: 'Nour Samir' }).click()
  await omar.locator('.meeting-dialog select').selectOption({ label: 'Meeting room B (fits 8)' })
  await omar.getByRole('button', { name: 'Start meeting with 2' }).click()

  await expect(lina.locator('.tray-card.invite')).toContainText('Gate API design')
  await lina.locator('.tray-card.invite').getByRole('button', { name: 'Join now' }).click()
  await expect(sharedRoom(sara, 'Meeting room B').locator('.seated')).toHaveCount(2)

  const nour = await signIn(browser, 'nour@demo.local')
  await nour.locator('.channel', { hasText: 'Omar Khaled' }).click()
  await expect(nour.locator('.message', { hasText: 'Gate API design' })).toBeVisible()
  await closeAll(omar, lina, sara, nour)
})
