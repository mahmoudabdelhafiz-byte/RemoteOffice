import { useEffect, useState } from 'react'
import { api, ApiError } from '../../api/client'
import type { PaperclipHireOptions } from '../../api/types'

const message = (err: unknown) => (err instanceof ApiError ? err.message : 'Something went wrong. Try again.')

/**
 * Hire a new Paperclip agent from the office: a name, a job title, who it reports to, and what it has to do in
 * plain words (that becomes its instructions in Paperclip). Paperclip's approval rule for hires still applies.
 */
export function HireAgentForm({ onDone }: { onDone: (text: string) => void }) {
  const [options, setOptions] = useState<PaperclipHireOptions | null>(null)
  const [form, setForm] = useState({ name: '', title: '', reportsToUserId: '', job: '', engine: '', monthlyBudget: 20 })
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    api.paperclipHireOptions().then(
      (o) => {
        setOptions(o)
        setForm((f) => ({ ...f, engine: o.engines[0]?.id ?? '', reportsToUserId: o.managers[0]?.userId ?? '' }))
      },
      (err) => setError(message(err)),
    )
  }, [])

  const hire = async () => {
    setBusy(true)
    setError(null)
    try {
      const result = await api.hirePaperclipAgent({ ...form, reportsToUserId: form.reportsToUserId || null })
      onDone(result.status === 'waiting_approval'
        ? `${form.name.trim()} is hired and waiting for approval in Paperclip.`
        : `${form.name.trim()} is hired and has an office now.`)
    } catch (err) {
      setError(message(err))
    } finally {
      setBusy(false)
    }
  }

  const set = (patch: Partial<typeof form>) => setForm((f) => ({ ...f, ...patch }))

  return (
    <div className="hire-form">
      <h4>Hire an AI agent</h4>
      <div className="hire-row">
        <label className="field">
          <span>Name</span>
          <input value={form.name} onChange={(e) => set({ name: e.target.value })} maxLength={60} placeholder="Leo" />
        </label>
        <label className="field">
          <span>Job title</span>
          <input value={form.title} onChange={(e) => set({ title: e.target.value })} maxLength={120} placeholder="QA Engineer" />
        </label>
      </div>
      <label className="field">
        <span>What it has to do</span>
        <textarea
          rows={5}
          value={form.job}
          onChange={(e) => set({ job: e.target.value })}
          placeholder="Explain the job as you would to a new colleague: what to work on, who to hand work to, what to report and when."
        />
        <small>This becomes the agent's instructions in Paperclip. It reads them every time it starts work.</small>
      </label>
      <div className="hire-row">
        <label className="field">
          <span>Reports to</span>
          <select value={form.reportsToUserId} onChange={(e) => set({ reportsToUserId: e.target.value })}>
            <option value="">Nobody (top of the org chart)</option>
            {options?.managers.map((m) => <option key={m.userId} value={m.userId}>{m.name} · {m.title}</option>)}
          </select>
        </label>
        <label className="field">
          <span>Runs on</span>
          <select value={form.engine} onChange={(e) => set({ engine: e.target.value })}>
            {options?.engines.map((e) => <option key={e.id} value={e.id}>{e.label}</option>)}
          </select>
        </label>
        <label className="field hire-budget">
          <span>Monthly budget ($)</span>
          <input type="number" min={0} max={10000} value={form.monthlyBudget} onChange={(e) => set({ monthlyBudget: Number(e.target.value) })} />
          <small>0 = no limit. Paperclip stops the agent when it's reached.</small>
        </label>
      </div>
      {error && <p className="form-error" role="alert">{error}</p>}
      <div className="hire-actions">
        <button type="button" className="btn btn-quiet" onClick={() => onDone('')} disabled={busy}>Cancel</button>
        <button type="button" className="btn btn-knock" disabled={busy || !options || !form.name.trim() || form.job.trim().length < 10 || !form.engine}
          onClick={() => void hire()}>
          {busy ? 'Hiring…' : 'Hire'}
        </button>
      </div>
    </div>
  )
}

/** Read and change what an agent has to do (its instructions in Paperclip). */
export function AgentJobEditor({ userId, name, onDone }: { userId: string; name: string; onDone: (text: string) => void }) {
  const [text, setText] = useState<string | null>(null)
  const [editable, setEditable] = useState(true)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    api.paperclipJob(userId).then(
      (j) => {
        setText(j.text)
        setEditable(j.editable)
      },
      (err) => setError(message(err)),
    )
  }, [userId])

  const save = async () => {
    setBusy(true)
    setError(null)
    try {
      await api.setPaperclipJob(userId, text ?? '')
      onDone(`${name}'s job is updated. It follows it from its next piece of work.`)
    } catch (err) {
      setError(message(err))
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="hire-form">
      <h4>{name}'s job</h4>
      {text === null && !error && <p className="status-text">Loading…</p>}
      {text !== null && (
        <label className="field">
          <span>What it has to do</span>
          <textarea rows={6} value={text} onChange={(e) => setText(e.target.value)} />
          <small>
            {editable
              ? 'Saved as a new version of its instructions in Paperclip, so you can always go back there.'
              : 'Its engine has no instructions file, so this is kept as its capabilities in Paperclip.'}
          </small>
        </label>
      )}
      {error && <p className="form-error" role="alert">{error}</p>}
      <div className="hire-actions">
        <button type="button" className="btn btn-quiet" onClick={() => onDone('')} disabled={busy}>Cancel</button>
        <button type="button" className="btn btn-knock" disabled={busy || text === null || text.trim().length < 10} onClick={() => void save()}>
          {busy ? 'Saving…' : 'Save job'}
        </button>
      </div>
    </div>
  )
}
