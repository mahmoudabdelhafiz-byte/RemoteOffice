import { expect, test } from '@playwright/test'
import http from 'node:http'
import { closeAll, office, signIn } from './helpers'

const KEY = 'rf_emp_e2e-test-key'

/** A stand-in for ReachFits' marketing employee office API. */
function fakeReachFits() {
  const status = {
    name: 'Nadia',
    title: 'Marketing employee',
    state: 'waiting_for_you',
    activity: 'Waiting for you: 2 drafts',
    needs_you: { drafts: 2, replies: 0, follow_ups: 0 },
  }
  const asked: { message: string; asker: string }[] = []
  const server = http.createServer((req, res) => {
    if (req.headers['x-api-key'] !== KEY) {
      res.writeHead(401).end()
      return
    }
    if (req.method === 'GET' && req.url === '/api/v1/employee/office/status') {
      res.writeHead(200, { 'Content-Type': 'application/json' }).end(JSON.stringify(status))
      return
    }
    if (req.method === 'POST' && req.url === '/api/v1/employee/office/chat') {
      let body = ''
      req.on('data', (c) => (body += c))
      req.on('end', () => {
        const { message, asker } = JSON.parse(body)
        asked.push({ message, asker })
        res.writeHead(200, { 'Content-Type': 'application/json' }).end(JSON.stringify({
          reply: `Hi ${asker}, 2 drafts are waiting for your approval in ReachFits.`,
          actions: [],
          status,
        }))
      })
      return
    }
    res.writeHead(404).end()
  })
  return { server, asked }
}

test('AI colleague: an admin adds it, its office shows its work, and people chat with it', async ({ browser }) => {
  const { server, asked } = fakeReachFits()
  await new Promise<void>((resolve) => server.listen(5199, '127.0.0.1', resolve))
  const admin = await signIn(browser, 'admin@demo.local')
  const sara = await signIn(browser, 'sara@demo.local')

  // The admin adds Nadia with the ReachFits address and key
  await admin.getByRole('button', { name: 'AI colleagues' }).click()
  const dlg = admin.locator('.agents-dialog')
  await dlg.getByLabel('Name').fill('Nadia')
  await dlg.getByLabel('ReachFits address').fill('http://127.0.0.1:5199')
  await dlg.getByLabel('Office key').fill('wrong-key')
  await dlg.getByRole('button', { name: 'Add AI colleague' }).click()
  await expect(dlg.locator('.form-error')).toContainText("key wasn't accepted")
  await dlg.getByLabel('Office key').fill(KEY)
  await dlg.getByRole('button', { name: 'Add AI colleague' }).click()
  await expect(dlg.locator('.agent-list')).toContainText('Nadia')
  await dlg.getByRole('button', { name: 'Close' }).click()

  // Everyone sees Nadia's office appear, with what waits for people on the door
  const nadia = office(sara, 'Nadia')
  await expect(nadia).toBeVisible()
  await expect(nadia.locator('.ai-tag')).toHaveText('AI')
  await expect(nadia.locator('.agent-waiting')).toHaveText('2 drafts waiting')
  await expect(nadia.getByRole('button', { name: 'Knock' })).toHaveCount(0)

  // Sara chats instead of knocking
  await nadia.getByRole('button', { name: 'Chat' }).click()
  const chat = sara.locator('.agent-chat')
  await expect(chat.locator('#agent-chat-title')).toContainText('Chat with Nadia')
  await chat.getByPlaceholder('Message Nadia…').fill('Anything for me?')
  await chat.getByPlaceholder('Message Nadia…').press('Enter')
  await expect(chat.locator('.agent-line.from-agent')).toHaveText('Hi Sara Hassan, 2 drafts are waiting for your approval in ReachFits.')
  expect(asked).toEqual([{ message: 'Anything for me?', asker: 'Sara Hassan' }])
  await chat.getByRole('button', { name: 'Close' }).click()

  // In 3D, clicking Nadia's office opens the chat too
  await sara.getByRole('button', { name: '3D view' }).click()
  await expect(sara.locator('canvas.office3d-canvas')).toBeVisible()
  await expect.poll(async () => sara.evaluate(() => {
    const w = window as unknown as { __office3d?: { info(): { rooms: { id: string; name: string }[] }; screenOf(id: string): { x: number; y: number } | null } }
    const room = w.__office3d?.info().rooms.find((r) => r.name === "Nadia's office")
    return room ? w.__office3d!.screenOf(room.id) : null
  })).not.toBeNull()
  const p = await sara.evaluate(() => {
    const w = window as unknown as { __office3d: { info(): { rooms: { id: string; name: string }[] }; screenOf(id: string): { x: number; y: number } | null } }
    return w.__office3d.screenOf(w.__office3d.info().rooms.find((r) => r.name === "Nadia's office")!.id)
  })
  await sara.mouse.click(p!.x, p!.y)
  await expect(sara.locator('#agent-chat-title')).toContainText('Chat with Nadia')
  await sara.locator('.agent-chat').getByRole('button', { name: 'Close' }).click()
  await sara.getByRole('button', { name: 'Floor plan' }).click()

  // Removing Nadia removes the office for everyone (the browser tests share one office)
  admin.on('dialog', (d) => void d.accept())
  await admin.getByRole('button', { name: 'AI colleagues' }).click()
  await admin.locator('.agents-dialog .agent-list').getByRole('button', { name: 'Remove' }).click()
  await expect(office(sara, 'Nadia')).toHaveCount(0)

  await closeAll(admin, sara)
  server.close()
})
