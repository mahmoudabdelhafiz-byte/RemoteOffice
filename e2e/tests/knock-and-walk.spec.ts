import { expect, test } from '@playwright/test'
import { closeAll, expectWalker, office, setStatus, signIn, walker } from './helpers'

test('knocking: walk to the door, come in, walk home', async ({ browser }) => {
  const sara = await signIn(browser, 'sara@demo.local')
  const omar = await signIn(browser, 'omar@demo.local')
  const lina = await signIn(browser, 'lina@demo.local') // just watching

  await expectWalker(lina, 'Sara Hassan', (w) => w.hidden, 'Sara starts at her desk')
  const home = (await walker(lina, 'Sara Hassan'))!

  // Sara knocks with a reason
  await office(sara, 'Omar').getByRole('button', { name: 'Knock' }).click()
  await sara.getByLabel("What's it about?").fill('Quick question about the gate API')
  await sara.locator('.dialog').getByRole('button', { name: 'Knock' }).click()

  // Everyone sees her walk over and knock; only Omar sees the reason
  await expectWalker(lina, 'Sara Hassan', (w) => w.knocking && w.bubble === 'Knock knock', 'Sara knocks at Omar’s door')
  await expect(omar.locator('.tray-card.incoming')).toContainText('Quick question about the gate API')
  await expect(lina.locator('.tray-card.incoming')).toHaveCount(0)

  // Omar lets her in: she steps inside his office, both are in a call
  await omar.getByRole('button', { name: 'Come in' }).click()
  await expect(sara.locator('.call-panel')).toBeVisible()
  await expectWalker(lina, 'Sara Hassan', (w) => !w.hidden && !w.walking && w.bubble === null, 'Sara stands inside Omar’s office')
  await expect(office(lina, 'Omar').locator('.status-text')).toHaveText('In a call')

  // Call ends: she walks home
  await sara.getByRole('button', { name: 'Leave call' }).click()
  await omar.getByRole('button', { name: 'Leave call' }).click()
  await expectWalker(lina, 'Sara Hassan', (w) => w.hidden && w.x === home.x && w.y === home.y, 'Sara walks back to her office')

  await closeAll(sara, omar, lina)
})

test('knocking: another row, Not now, and waiting while someone focuses', async ({ browser }) => {
  const sara = await signIn(browser, 'sara@demo.local')
  const youssef = await signIn(browser, 'youssef@demo.local')
  const omar = await signIn(browser, 'omar@demo.local')
  const lina = await signIn(browser, 'lina@demo.local')

  // Youssef is in the next row: Sara walks via the corridor, then gets "Not now" and walks back
  await office(sara, 'Youssef').getByRole('button', { name: 'Knock' }).click()
  await sara.locator('.dialog').getByRole('button', { name: 'Knock' }).click()
  await expectWalker(lina, 'Sara Hassan', (w) => w.knocking, 'Sara knocks at Youssef’s door')
  await youssef.getByRole('button', { name: 'Not now' }).click()
  await expect(sara.locator('.tray-card.notice', { hasText: "can't talk right now" })).toBeVisible()
  await expectWalker(lina, 'Sara Hassan', (w) => w.hidden, 'Sara walks back')

  // Omar focuses: the knock waits at his door, and someone arriving later sees her waiting
  await setStatus(omar, '1 hour')
  await expect(office(sara, 'Omar').locator('.status-text')).toContainText('Focusing until')
  await office(sara, 'Omar').getByRole('button', { name: 'Knock' }).click()
  await expect(sara.locator('.dialog .hint')).toContainText('busy')
  await sara.locator('.dialog').getByRole('button', { name: 'Knock' }).click()
  await expect(omar.locator('.tray-card.incoming')).toHaveCount(0)

  const nour = await signIn(browser, 'nour@demo.local')
  await expectWalker(nour, 'Sara Hassan', (w) => w.bubble === 'Waiting', 'late joiner sees Sara waiting')

  // Clean up: cancel the waiting knock and end the focus
  await sara.getByRole('button', { name: 'Cancel knock' }).click()
  await expectWalker(nour, 'Sara Hassan', (w) => w.hidden, 'Sara walks back after cancelling')
  await setStatus(omar, 'Door open')

  await closeAll(sara, youssef, omar, lina, nour)
})
