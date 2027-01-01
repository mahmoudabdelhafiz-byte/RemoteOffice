import { expect, test } from '@playwright/test'
import { closeAll, office, signIn } from './helpers'

const DAYS = ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat']
/** Today in Nour's time zone (Asia/Dubai), as the Work hours dialog labels it. */
const todayInDubai = () => new Intl.DateTimeFormat('en-US', { weekday: 'short', timeZone: 'Asia/Dubai' }).format(new Date())

test('Outside work hours a knock waits quietly, says why, and can still be answered', async ({ browser }) => {
  const sara = await signIn(browser, 'sara@demo.local')
  const nour = await signIn(browser, 'nour@demo.local')

  // Nour sets her work hours: every day except today
  const openHours = async (page: typeof nour) => {
    await page.locator('.status-trigger').click()
    await page.getByRole('menuitem', { name: /Work hours/ }).click()
    return page.locator('.work-hours-dialog')
  }
  let dlg = await openHours(nour)
  // Off by default: online means in the office
  await expect(dlg.getByLabel('Use work hours')).not.toBeChecked()
  await expect(dlg.getByLabel('Start')).toBeDisabled()
  await dlg.getByLabel('Use work hours').check()
  await dlg.getByLabel('Start').fill('08:00')
  await dlg.getByLabel('End').fill('17:00')
  for (const d of DAYS) {
    const box = dlg.getByLabel(d, { exact: true })
    if ((d === todayInDubai()) === (await box.isChecked())) await box.click()
  }
  await dlg.getByRole('button', { name: 'Save' }).click()
  await expect(nour.locator('.notice').filter({ hasText: 'work hours are saved' }).first()).toBeVisible()

  // Sara knocks: it doesn't ring, and she's told why
  await office(sara, 'Nour').getByRole('button', { name: 'Knock' }).click()
  await sara.locator('.dialog').getByRole('button', { name: 'Knock' }).click()
  await expect(sara.locator('.notice').filter({ hasText: "Nour's work hours are over (08:00–17:00 their time)" }).first()).toBeVisible()

  // Nour sees a quiet card and lets her in anyway
  const card = nour.locator('.tray-card.incoming.is-quiet')
  await expect(card).toContainText('Sara Hassan is waiting at your door')
  await expect(card.getByRole('button', { name: 'In 5 min' })).toHaveCount(0)
  await card.getByRole('button', { name: 'Come in' }).click()
  await expect(sara.locator('.call-panel')).toBeVisible()
  await sara.getByRole('button', { name: 'Leave call' }).click()
  await nour.getByRole('button', { name: 'Leave call' }).click()

  // Turn work hours off: being online is enough, and a knock rings again (the browser tests share one office)
  dlg = await openHours(nour)
  await dlg.getByLabel('Use work hours').uncheck()
  await dlg.getByRole('button', { name: 'Save' }).click()
  await expect(dlg).toHaveCount(0)
  await office(sara, 'Nour').getByRole('button', { name: 'Knock' }).click()
  await sara.locator('.dialog').getByRole('button', { name: 'Knock' }).click()
  const ringing = nour.locator('.tray-card.incoming:not(.is-quiet)')
  await expect(ringing).toContainText('Sara Hassan is knocking')
  await ringing.getByRole('button', { name: 'Not now' }).click()

  await closeAll(sara, nour)
})
