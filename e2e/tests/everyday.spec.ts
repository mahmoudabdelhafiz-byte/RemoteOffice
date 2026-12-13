import { expect, test } from '@playwright/test'
import { closeAll, office, setStatus, sharedRoom, signIn } from './helpers'

test('lounge chat and direct messages', async ({ browser }) => {
  const sara = await signIn(browser, 'sara@demo.local')
  const omar = await signIn(browser, 'omar@demo.local')

  await sara.getByLabel('Message Lounge').fill('Standup in 10 in Meeting room A')
  await sara.getByLabel('Message Lounge').press('Enter')
  await expect(omar.locator('.message', { hasText: 'Standup in 10' })).toBeVisible()

  await sara.locator('.channel', { hasText: 'Omar Khaled' }).click()
  await sara.getByLabel('Message Omar Khaled').fill('Can you review my PR?')
  await sara.getByLabel('Message Omar Khaled').press('Enter')
  await expect(omar.locator('.channel', { hasText: 'Sara Hassan' }).locator('.unread')).toHaveText('1')
  await omar.locator('.channel', { hasText: 'Sara Hassan' }).click()
  await expect(omar.locator('.message', { hasText: 'Can you review my PR?' })).toBeVisible()

  await closeAll(sara, omar)
})

test('status: focus and away show on the door for everyone', async ({ browser }) => {
  const sara = await signIn(browser, 'sara@demo.local')
  const lina = await signIn(browser, 'lina@demo.local')

  await setStatus(lina, '30 minutes')
  await expect(office(sara, 'Lina').locator('.status-text')).toContainText('Focusing until')
  await expect(office(sara, 'Lina').locator('.door')).toHaveClass(/door-Focus/)

  await setStatus(lina, 'Away')
  await expect(office(sara, 'Lina').locator('.status-text')).toHaveText('Away')

  await setStatus(lina, 'Door open')
  await expect(office(sara, 'Lina').locator('.door')).toHaveClass(/door-Available/)
  await closeAll(sara, lina)
})

test('decorating my office updates everyone’s floor', async ({ browser }) => {
  const sara = await signIn(browser, 'sara@demo.local')
  const omar = await signIn(browser, 'omar@demo.local')

  await expect(office(sara, 'Omar').getByRole('button', { name: 'Decorate' })).toHaveCount(0)
  await sara.locator('.room.is-mine').getByRole('button', { name: 'Decorate' }).click()
  await sara.locator('.catalog-item', { hasText: 'Tall bookshelf' }).click()

  // Unsafe links are refused by the server
  await sara.locator('.placed-options input[type=url]').fill('http://not-https.example.com')
  await sara.getByRole('button', { name: 'Save office' }).click()
  await expect(sara.locator('.decor-editor .form-error')).toContainText('https')

  await sara.locator('.placed-options input[type=url]').fill('https://en.wikipedia.org/wiki/Clean_Code')
  await sara.locator('.theme-row .chip', { hasText: 'Carpet' }).click()
  await sara.getByRole('button', { name: 'Save office' }).click()
  await expect(sara.locator('.tray-card.notice', { hasText: 'Your office is saved' })).toBeVisible()

  // Omar sees the new bookshelf, which links to the book
  await expect(office(omar, 'Sara').locator('a.scene-link[href="https://en.wikipedia.org/wiki/Clean_Code"]')).toHaveCount(1)
  await closeAll(sara, omar)
})

test('walking into a meeting room seats you at the table', async ({ browser }) => {
  const sara = await signIn(browser, 'sara@demo.local')
  const omar = await signIn(browser, 'omar@demo.local')

  await sharedRoom(sara, 'Meeting room A').getByRole('button', { name: 'Walk in' }).click()
  await expect(sara.locator('.call-panel')).toBeVisible()
  await expect(sharedRoom(omar, 'Meeting room A').locator('.seated')).toHaveCount(1)
  await expect(sharedRoom(omar, 'Meeting room A').locator('.room-time')).toHaveText('1 inside')

  // No call server in tests: the call panel says so instead of vanishing
  await expect(sara.locator('.call-problem')).toContainText("Couldn't connect the call")
  await sara.getByRole('button', { name: 'Leave call' }).click()
  await expect(sharedRoom(omar, 'Meeting room A').locator('.seated')).toHaveCount(0)
  await closeAll(sara, omar)
})
