import { expect, test } from '@playwright/test'
import { closeAll, office, signIn } from './helpers'

test('An admin adds a person, everyone sees their new office, and the admin can remove them', async ({ browser }) => {
  const admin = await signIn(browser, 'admin@demo.local')
  const sara = await signIn(browser, 'sara@demo.local')
  const email = `karim.${Date.now()}@demo.local`

  // Only admins see People
  await expect(sara.getByRole('button', { name: 'People', exact: true })).toHaveCount(0)

  await admin.getByRole('button', { name: 'People', exact: true }).click()
  const dlg = admin.locator('.people-dialog')
  await expect(dlg.locator('.people-list li', { hasText: 'Admin User' })).toContainText('Admin')
  await dlg.getByLabel('Work email', { exact: true }).fill(email)
  await dlg.getByLabel('Name', { exact: true }).fill('Karim Nabil')
  await dlg.getByLabel('Job title', { exact: true }).fill('Yard planner')
  await dlg.getByLabel('Time zone').selectOption('Africa/Cairo')
  await dlg.getByRole('button', { name: 'Add person' }).click()
  await expect(admin.locator('.notice').filter({ hasText: 'Karim Nabil has an office now' }).first()).toBeVisible()
  await expect(dlg.locator('.people-list li', { hasText: 'Karim Nabil' })).toContainText('Yard planner')

  // Everyone sees Karim's office straight away, and Karim can sign in
  await expect(office(sara, 'Karim')).toBeVisible()
  const karim = await signIn(browser, email)
  await expect(office(karim, 'Karim')).toBeVisible()

  // The same email twice is refused
  await dlg.getByLabel('Work email', { exact: true }).fill(email)
  await dlg.getByLabel('Name', { exact: true }).fill('Karim Again')
  await dlg.getByRole('button', { name: 'Add person' }).click()
  await expect(dlg.getByRole('alert')).toContainText('already a member')

  // Remove Karim: the office goes for everyone
  admin.on('dialog', (d) => void d.accept())
  await dlg.locator('.people-list li', { hasText: 'Karim Nabil' }).getByRole('button', { name: 'Remove' }).click()
  await expect(office(sara, 'Karim')).toHaveCount(0)
  await expect(dlg.locator('.people-list li', { hasText: 'Karim Nabil' })).toHaveCount(0)

  await closeAll(admin, sara, karim)
})
