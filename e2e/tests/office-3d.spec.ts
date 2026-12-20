import { expect, test, type Page } from '@playwright/test'
import { closeAll, setStatus, signIn } from './helpers'

interface Info3D {
  rooms: { id: string; name: string; doorAngle: number; door: { x: number; z: number }; desk: { x: number; z: number } | null }[]
  people: { name: string; x: number; z: number; visible: boolean; walking: boolean; bubble: string | null }[]
}

/** What the 3D view is showing, read from its test hook. */
const info = (page: Page) => page.evaluate(() => (window as unknown as { __office3d?: { info(): Info3D } }).__office3d?.info() ?? null)

const renders = (page: Page) => page.evaluate(() => (window as unknown as { __office3d: { renders(): number } }).__office3d.renders())

async function roomOf(page: Page, name: string) {
  const i = await info(page)
  return i?.rooms.find((r) => r.name === name)
}

/** Polls until a person in the 3D view matches. */
async function expectPerson(page: Page, name: string, check: (p: Info3D['people'][number], i: Info3D) => boolean, message: string) {
  await expect.poll(async () => {
    const i = await info(page)
    const p = i?.people.find((x) => x.name === name)
    return !!i && !!p && check(p, i)
  }, { message, timeout: 12_000 }).toBe(true)
}

const near = (a: { x: number; z: number }, b: { x: number; z: number }, d = 0.3) => Math.hypot(a.x - b.x, a.z - b.z) <= d

test('3D view: the same live office in 3D, with doors, walking and click to knock', async ({ browser }) => {
  const lina = await signIn(browser, 'lina@demo.local')
  const sara = await signIn(browser, 'sara@demo.local')
  const omar = await signIn(browser, 'omar@demo.local')

  // Switch Lina to 3D: every room is there
  await lina.getByRole('button', { name: '3D view' }).click()
  await expect(lina.locator('canvas.office3d-canvas')).toBeVisible()
  await expect(lina.locator('.floor')).toHaveCount(0)
  await expect.poll(async () => (await info(lina))?.rooms.length).toBe(9)

  // Doors show status: Omar focusing closes his door, Door open opens it again
  await expect.poll(async () => (await roomOf(lina, "Omar's office"))?.doorAngle).toBe(78)
  await setStatus(omar, '1 hour')
  await expect.poll(async () => (await roomOf(lina, "Omar's office"))?.doorAngle).toBe(0)
  await setStatus(omar, 'Door open')
  await expect.poll(async () => (await roomOf(lina, "Omar's office"))?.doorAngle).toBe(78)

  // People who are online sit at their desks
  const saraDesk = (await roomOf(lina, "Sara's office"))!.desk!
  await expectPerson(lina, 'Sara Hassan', (p) => p.visible && !p.walking && near(p, saraDesk), 'Sara sits at her desk')

  // Sara knocks: Lina sees her walk to Omar's door and knock
  await sara.locator(`.room-private:has-text("Omar's office")`).getByRole('button', { name: 'Knock' }).click()
  await sara.locator('.dialog').getByRole('button', { name: 'Knock' }).click()
  await expectPerson(lina, 'Sara Hassan', (p, i) => {
    const omarRoom = i.rooms.find((r) => r.name === "Omar's office")!
    return !p.walking && p.bubble === 'Knock knock' && near(p, omarRoom.door, 1.6)
  }, 'Sara knocks at Omar’s door in 3D')

  // Not now: she walks back to her desk
  await omar.getByRole('button', { name: 'Not now' }).click()
  await expectPerson(lina, 'Sara Hassan', (p) => !p.walking && p.bubble === null && near(p, saraDesk), 'Sara walks back to her desk')

  // Come in: Sara stands inside Omar's office while Omar stays at his desk
  await sara.locator(`.room-private:has-text("Omar's office")`).getByRole('button', { name: 'Knock' }).click()
  await sara.locator('.dialog').getByRole('button', { name: 'Knock' }).click()
  await omar.getByRole('button', { name: 'Come in' }).click()
  const omarDesk = (await roomOf(lina, "Omar's office"))!.desk!
  await expectPerson(lina, 'Sara Hassan', (p, i) => {
    const r = i.rooms.find((x) => x.name === "Omar's office")!
    return !p.walking && Math.abs(p.x - r.door.x) < 3 && p.z < r.door.z && !near(p, omarDesk, 0.5)
  }, 'Sara stands inside Omar’s office')
  await expectPerson(lina, 'Omar Khaled', (p) => near(p, omarDesk), 'Omar stays at his desk')
  await sara.getByRole('button', { name: 'Leave call' }).click()
  await omar.getByRole('button', { name: 'Leave call' }).click()
  await expectPerson(lina, 'Sara Hassan', (p) => !p.walking && near(p, saraDesk), 'Sara walks back after the call')

  // Clicking Omar's office in 3D opens the knock dialog
  const omarId = (await roomOf(lina, "Omar's office"))!.id
  const point = await lina.evaluate((id) => (window as unknown as { __office3d: { screenOf(id: string): { x: number; y: number } | null } }).__office3d.screenOf(id), omarId)
  expect(point).not.toBeNull()
  await lina.mouse.click(point!.x, point!.y)
  await expect(lina.locator('#knock-title')).toHaveText("Knock on Omar's door")
  await lina.locator('.dialog').getByRole('button', { name: 'Cancel' }).click()

  // When nothing moves, the 3D view stops redrawing (no battery or CPU drain)
  await expect.poll(async () => (await info(lina))?.people.every((p) => !p.walking)).toBe(true)
  await lina.waitForTimeout(1500)
  const before = await renders(lina)
  await lina.waitForTimeout(3000)
  expect((await renders(lina)) - before).toBeLessThanOrEqual(4)
  // ...and draws again as soon as someone moves
  await setStatus(omar, '1 hour')
  await expect.poll(async () => (await renders(lina)) - before).toBeGreaterThan(8)
  await setStatus(omar, 'Door open')

  // The choice is remembered, and the floor plan is one click away
  await lina.reload()
  await expect(lina.locator('canvas.office3d-canvas')).toBeVisible()
  await lina.getByRole('button', { name: 'Floor plan' }).click()
  await expect(lina.locator('.floor .room').first()).toBeVisible()

  await closeAll(lina, sara, omar)
})
