import { expect, test } from '@playwright/test'
import http from 'node:http'
import { closeAll, office, signIn } from './helpers'

const KEY = 'pcp_board_e2e-test-key'

interface Issue { id: string; identifier: string; title: string; assigneeAgentId: string; kvLabels: Record<string, string> }
interface Comment { id: string; body: string; authorType: 'user' | 'agent'; createdAt: string }

/** A stand-in for a Paperclip server: one company, three agents, live runs, tickets and comments. Agents reply to comments. */
function fakePaperclip() {
  const agents = [
    { id: 'atlas', name: 'Atlas', title: 'CEO', role: 'ceo', status: 'idle', lifecycleState: 'ready', reportsTo: null, adapterType: 'claude_local', adapterConfig: {} },
    { id: 'nova', name: 'Nova', title: 'Backend Engineer', role: 'engineer', status: 'idle', lifecycleState: 'ready', reportsTo: 'atlas', adapterType: 'process', adapterConfig: { command: 'run-agent' } },
    { id: 'mira', name: 'Mira', title: 'Product Designer', role: 'designer', status: 'idle', lifecycleState: 'ready', reportsTo: 'atlas', adapterType: 'process', adapterConfig: { command: 'run-agent' } },
  ]
  const instructions = new Map<string, string>()
  const hires: Record<string, unknown>[] = []
  const issues: Issue[] = []
  const comments = new Map<string, Comment[]>()
  const runs: { agentId: string; issueId: string; status: string }[] = []
  let n = 0
  const json = (res: http.ServerResponse, body: unknown, code = 200) =>
    res.writeHead(code, { 'Content-Type': 'application/json' }).end(JSON.stringify(body))
  const agent = (id: string) => agents.find((a) => a.id === id)!

  const work = (issue: Issue, reply: string) => {
    const a = agent(issue.assigneeAgentId)
    a.status = 'running'
    runs.push({ agentId: a.id, issueId: issue.id, status: 'running' })
    setTimeout(() => {
      comments.get(issue.id)!.unshift({ id: `c${++n}`, body: reply, authorType: 'agent', createdAt: new Date().toISOString() })
      runs.splice(runs.findIndex((r) => r.issueId === issue.id), 1)
      a.status = 'idle'
    }, 3000)
  }

  const server = http.createServer((req, res) => {
    if (req.headers.authorization !== `Bearer ${KEY}`) return json(res, { error: 'Unauthorized' }, 401)
    const url = new URL(req.url ?? '/', 'http://x')
    const p = url.pathname
    let body = ''
    req.on('data', (c) => (body += c))
    req.on('end', () => {
      const data = body ? JSON.parse(body) : {}
      if (req.method === 'GET' && p === '/api/companies') return json(res, [{ id: 'co-1', name: 'Barmageyat AI Studio', status: 'active' }])
      if (req.method === 'GET' && p === '/api/companies/co-1/agents') return json(res, agents)
      if (req.method === 'GET' && p === '/api/adapters')
        return json(res, ['claude_local', 'codex_local', 'process'].map((type) => ({ type, disabled: false, capabilities: { supportsInstructionsBundle: type !== 'process' } })))
      if (req.method === 'POST' && p === '/api/companies/co-1/agent-hires') {
        hires.push(data)
        const a = { id: data.name.toLowerCase(), name: data.name, title: data.title, role: 'general', status: 'idle', lifecycleState: 'ready', reportsTo: data.reportsTo }
        agents.push(a)
        instructions.set(a.id, 'You are an agent in a Paperclip company.')
        return json(res, { agent: a, approval: null }, 201)
      }
      if (req.method === 'GET' && p === '/api/companies/co-1/live-runs') return json(res, runs)
      if (req.method === 'GET' && p === '/api/companies/co-1/issues') {
        const [k, v] = (url.searchParams.get('kvLabel') ?? '=').split('=')
        return json(res, issues.filter((i) => i.assigneeAgentId === url.searchParams.get('assigneeAgentId') && i.kvLabels[k] === v))
      }
      if (req.method === 'POST' && p === '/api/companies/co-1/issues') {
        const issue: Issue = { id: `i${++n}`, identifier: `BAR-${n}`, title: data.title, assigneeAgentId: data.assigneeAgentId, kvLabels: data.kvLabels ?? {} }
        issues.push(issue)
        comments.set(issue.id, [])
        if (!data.kvLabels) work(issue, `Done: ${data.title}`)
        return json(res, issue, 201)
      }
      let m = p.match(/^\/api\/issues\/([^/]+)$/)
      if (req.method === 'GET' && m) return json(res, issues.find((i) => i.id === m![1]))
      m = p.match(/^\/api\/issues\/([^/]+)\/comments$/)
      if (m && req.method === 'GET') return json(res, comments.get(m[1]) ?? [])
      if (m && req.method === 'POST') {
        comments.get(m[1])!.unshift({ id: `c${++n}`, body: data.body, authorType: 'user', createdAt: new Date().toISOString() })
        work(issues.find((i) => i.id === m![1])!, 'Sure. GET /health now returns ok.')
        return json(res, {}, 201)
      }
      m = p.match(/^\/api\/agents\/([^/]+)\/instructions-bundle(\/file)?$/)
      if (m && req.method === 'GET') {
        if (!m[2]) return json(res, { editable: true, entryFile: 'AGENTS.md' })
        return json(res, { path: 'AGENTS.md', content: instructions.get(m[1]), revision: { id: 'rev-1' } })
      }
      if (m && req.method === 'PUT') {
        instructions.set(m[1], data.content)
        return json(res, { path: 'AGENTS.md', content: data.content })
      }
      m = p.match(/^\/api\/agents\/([^/]+)$/)
      if (m && req.method === 'PATCH') return json(res, {})
      m = p.match(/^\/api\/agents\/([^/]+)\/(pause|resume)$/)
      if (m && req.method === 'POST') {
        agent(m[1]).status = m[2] === 'pause' ? 'paused' : 'idle'
        return json(res, {})
      }
      json(res, { error: 'Not found' }, 404)
    })
  })
  return { server, issues, hires, instructions }
}

function fakeOn(port: number) {
  const fake = fakePaperclip()
  return new Promise<ReturnType<typeof fakePaperclip>>((resolve) => fake.server.listen(port, '127.0.0.1', () => resolve(fake)))
}

test('Paperclip: an admin connects a company, agents get offices, doors show their work, and people chat and give tasks', async ({ browser }) => {
  const { server, issues } = fakePaperclip()
  await new Promise<void>((resolve) => server.listen(5198, '127.0.0.1', resolve))
  const admin = await signIn(browser, 'admin@demo.local')
  const sara = await signIn(browser, 'sara@demo.local')

  // The admin connects the Paperclip company
  await admin.getByRole('button', { name: 'AI colleagues' }).click()
  const dlg = admin.locator('.agents-dialog')
  const pc = dlg.locator('.paperclip')
  await pc.getByLabel('Paperclip address').fill('http://127.0.0.1:5198')
  await pc.getByLabel('User API key').fill('wrong')
  await pc.getByRole('button', { name: 'Find my companies' }).click()
  await expect(pc.locator('.form-error')).toContainText("key wasn't accepted")
  await pc.getByLabel('User API key').fill(KEY)
  await pc.getByRole('button', { name: 'Find my companies' }).click()
  await expect(pc.getByLabel('Company')).toHaveValue('co-1')
  await pc.getByRole('button', { name: 'Connect company' }).click()
  await expect(pc).toContainText('Connected to Barmageyat AI Studio')
  await expect(pc.locator('.agent-list li')).toHaveCount(3)
  await dlg.getByRole('button', { name: 'Close' }).click()

  // Everyone sees the agents' offices; doors show they're free
  const nova = office(sara, 'Nova')
  await expect(nova).toBeVisible()
  await expect(office(sara, 'Atlas')).toBeVisible()
  await expect(nova).toContainText('Free for new work')

  // Sara chats with Nova: the reply comes back when Nova has worked on it, and the door shows the work meanwhile
  await nova.getByRole('button', { name: 'Chat' }).click()
  const chat = sara.locator('.agent-chat')
  await chat.getByPlaceholder('Message Nova…').fill('Can you add a health endpoint?')
  await chat.getByPlaceholder('Message Nova…').press('Enter')
  await expect(chat.locator('.agent-line.from-me')).toHaveText('Can you add a health endpoint?')
  await expect(chat.locator('.is-typing')).toContainText('will reply here')
  await expect(nova).toContainText('· Chat: Sara Hassan and Nova (Unifyri Office)')
  await expect(chat.locator('.agent-line.from-agent')).toHaveText('Sure. GET /health now returns ok.', { timeout: 15_000 })
  await expect(chat.locator('.is-typing')).toHaveCount(0)

  // ...and gives Nova a task
  await chat.getByPlaceholder('Message Nova…').fill('Write tests for the health endpoint')
  await chat.getByRole('button', { name: 'Give as a task' }).click()
  await expect(chat.locator('.agent-line.from-note')).toContainText('given to Nova: Write tests for the health endpoint')
  expect(issues.map((i) => i.title)).toEqual(['Chat: Sara Hassan and Nova (Unifyri Office)', 'Write tests for the health endpoint'])
  await expect(nova).toContainText(`Working on ${issues[1].identifier} · Write tests for the health endpoint`)
  await chat.getByRole('button', { name: 'Close' }).click()
  await expect(nova).toContainText('Free for new work', { timeout: 15_000 })

  // The admin pauses Mira; her door says so
  await admin.getByRole('button', { name: 'AI colleagues' }).click()
  const mira = admin.locator('.paperclip .agent-list li', { hasText: 'Mira' })
  await mira.getByRole('button', { name: 'Pause' }).click()
  await expect(office(sara, 'Mira')).toContainText('Paused in Paperclip')
  await expect(mira.getByRole('button', { name: 'Resume' })).toBeVisible()
  await mira.getByRole('button', { name: 'Resume' }).click()
  await expect(office(sara, 'Mira')).toContainText('Free for new work')

  // Disconnecting removes the offices (the browser tests share one office)
  admin.on('dialog', (d) => void d.accept())
  await admin.locator('.paperclip').getByRole('button', { name: 'Disconnect Paperclip' }).click()
  await expect(office(sara, 'Nova')).toHaveCount(0)

  await closeAll(admin, sara)
  server.close()
})

test('Paperclip: an admin hires an agent from the office and explains its job', async ({ browser }) => {
  const { server, hires, instructions } = await fakeOn(5199)
  const admin = await signIn(browser, 'admin@demo.local')
  const sara = await signIn(browser, 'sara@demo.local')

  await admin.getByRole('button', { name: 'AI colleagues' }).click()
  const pc = admin.locator('.agents-dialog .paperclip')
  await pc.getByLabel('Paperclip address').fill('http://127.0.0.1:5199')
  await pc.getByLabel('User API key').fill(KEY)
  await pc.getByRole('button', { name: 'Find my companies' }).click()
  await pc.getByRole('button', { name: 'Connect company' }).click()
  await expect(pc.locator('.agent-list li')).toHaveCount(3)

  // Hire Leo
  await pc.getByRole('button', { name: 'Hire an AI agent' }).click()
  const form = pc.locator('.hire-form')
  // A ready-made job fills the title, role and description
  await form.getByLabel('Start from').selectOption({ label: 'Vessel planner' })
  await expect(form.getByLabel('Job title')).toHaveValue('Vessel Planner')
  await expect(form.getByLabel('What it has to do')).toHaveValue(/BAPLIE/)
  await form.getByLabel('Name').fill('Leo')
  await form.getByLabel('Job title').fill('QA Engineer')
  await form.getByLabel('What it has to do').fill('Test every feature Nova finishes.\nWrite each bug as a task for Nova.')
  await form.getByLabel('Role in Paperclip').selectOption({ label: 'QA' })
  await form.getByLabel('Reports to').selectOption({ label: 'Atlas · CEO' })
  await expect(form.getByLabel('Runs on')).toHaveValue('claude_local')
  for (const engine of ['Claude Code', 'Codex', 'Same setup as Nova']) await expect(form.getByLabel('Runs on')).toContainText(engine)
  await expect(form.getByLabel('Runs on')).not.toContainText('process')
  await form.getByRole('button', { name: 'Hire' }).click()
  await expect(admin.locator('.notice').filter({ hasText: 'Leo is hired' }).first()).toBeVisible()
  await expect(pc.locator('.agent-list li')).toHaveCount(4)
  expect(hires[0]).toMatchObject({ name: 'Leo', title: 'QA Engineer', role: 'qa', reportsTo: 'atlas', adapterType: 'claude_local', budgetMonthlyCents: 2000 })
  expect(instructions.get('leo')).toContain('Write each bug as a task for Nova.')

  // Everyone sees Leo's office
  await expect(office(sara, 'Leo')).toContainText('Free for new work')

  // Change Leo's job later
  await pc.locator('.agent-list li', { hasText: 'Leo' }).getByRole('button', { name: 'Job' }).click()
  const job = pc.locator('.hire-form').getByLabel('What it has to do')
  await expect(job).toHaveValue('Test every feature Nova finishes.\nWrite each bug as a task for Nova.')
  await job.fill('Test the mobile app too, and report to Atlas every Friday.')
  await pc.getByRole('button', { name: 'Save job' }).click()
  await expect(pc.locator('.hire-form')).toHaveCount(0)
  expect(instructions.get('leo')).toContain('report to Atlas every Friday')

  admin.on('dialog', (d) => void d.accept())
  await pc.getByRole('button', { name: 'Disconnect Paperclip' }).click()
  await expect(office(sara, 'Leo')).toHaveCount(0)
  await closeAll(admin, sara)
  server.close()
})
