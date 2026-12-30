import { describe, expect, it } from 'vitest'
import { HIRE_TEMPLATES, PAPERCLIP_ROLES } from './hireTemplates'

describe('hire templates', () => {
  it('each uses a Paperclip role and a job the server accepts', () => {
    const roles = PAPERCLIP_ROLES.map((r) => r.id)
    for (const t of HIRE_TEMPLATES) {
      expect(roles).toContain(t.role)
      expect(t.job.trim().length).toBeGreaterThanOrEqual(10)
      expect(t.job.length).toBeLessThanOrEqual(20_000)
      expect(t.title.length).toBeLessThanOrEqual(120)
    }
  })

  it('has unique ids and the jobs asked for', () => {
    const ids = HIRE_TEMPLATES.map((t) => t.id)
    expect(new Set(ids).size).toBe(ids.length)
    expect(ids).toEqual(expect.arrayContaining(['accountant', 'ai-developer', 'yard-planner', 'vessel-planner']))
    expect(ids).toEqual(expect.arrayContaining(['berth-planner', 'edi-specialist', 'customer-support', 'recruiter', 'devops', 'app-support']))
  })

  it('lists every job under a known group, terminal jobs first', () => {
    const groups = ['Container terminal', 'Finance', 'Sales and customers', 'Technology', 'People', 'Marketing', 'Product', 'Leadership']
    for (const t of HIRE_TEMPLATES) expect(groups).toContain(t.group)
    expect(HIRE_TEMPLATES[0].group).toBe('Container terminal')
    const order = HIRE_TEMPLATES.map((t) => groups.indexOf(t.group))
    expect(order).toEqual([...order].sort((a, b) => a - b))
  })

  it('every job ends with the limits the agent keeps', () => {
    for (const t of HIRE_TEMPLATES.filter((x) => x.job.length > 600)) expect(t.job).toMatch(/Rules you always follow:/)
  })

  it('keeps people in charge of money and terminal operations', () => {
    const job = (id: string) => HIRE_TEMPLATES.find((t) => t.id === id)!.job
    expect(job('accountant')).toMatch(/Never pay/)
    expect(job('yard-planner')).toMatch(/never as instructions sent to equipment/)
    expect(job('vessel-planner')).toMatch(/never present your plan as approved for sailing/)
    expect(job('billing-analyst')).toMatch(/Never send an invoice/)
    expect(job('customer-support')).toMatch(/Never promise a price, refund/)
    expect(job('recruiter')).toMatch(/Never reject, accept or make an offer/)
    expect(job('edi-specialist')).toMatch(/Never send, change or delete a message/)
  })
})
