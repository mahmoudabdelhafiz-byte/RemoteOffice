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
  })

  it('keeps people in charge of money and terminal operations', () => {
    const job = (id: string) => HIRE_TEMPLATES.find((t) => t.id === id)!.job
    expect(job('accountant')).toMatch(/Never pay/)
    expect(job('yard-planner')).toMatch(/never as instructions sent to equipment/)
    expect(job('vessel-planner')).toMatch(/never present your plan as approved for sailing/)
  })
})
