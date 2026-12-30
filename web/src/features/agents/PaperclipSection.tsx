import { useEffect, useState } from 'react'
import { api, ApiError } from '../../api/client'
import type { PaperclipCompany, PaperclipLink } from '../../api/types'
import { useOffice } from '../../realtime/OfficeContext'
import { activityText } from './agentText'
import { AgentJobEditor, HireAgentForm } from './HireAgentForm'

const message = (err: unknown) => (err instanceof ApiError ? err.message : 'Something went wrong. Try again.')

/**
 * Admins connect a Paperclip company (open-source orchestration for teams of AI agents): every agent there gets an
 * office, and new hires get one by themselves. Admins can pause or resume each agent from here.
 */
export function PaperclipSection() {
  const office = useOffice()
  const [link, setLink] = useState<PaperclipLink | null | undefined>(undefined)
  const [form, setForm] = useState({ baseUrl: '', apiKey: '', companyId: '' })
  const [companies, setCompanies] = useState<PaperclipCompany[] | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  /** 'hire' = the hire form; an agent's userId = editing its job. */
  const [panel, setPanel] = useState<string | null>(null)

  useEffect(() => {
    api.paperclipLink().then(setLink, () => setLink(null))
  }, [])

  const agents = (office.office?.members ?? []).filter((m) => m.agentSource === 'paperclip')

  const run = async (work: () => Promise<void>) => {
    setBusy(true)
    setError(null)
    try {
      await work()
    } catch (err) {
      setError(message(err))
    } finally {
      setBusy(false)
    }
  }

  const findCompanies = () =>
    run(async () => {
      const list = await api.paperclipCompanies({ baseUrl: form.baseUrl, apiKey: form.apiKey })
      setCompanies(list)
      setForm((f) => ({ ...f, companyId: list[0]?.id ?? '' }))
      if (list.length === 0) setError('That Paperclip has no companies yet. Make one there first.')
    })

  const connect = () =>
    run(async () => {
      const connected = await api.connectPaperclip(form)
      setLink(connected)
      setCompanies(null)
      setForm({ baseUrl: '', apiKey: '', companyId: '' })
      office.notify(`${connected.companyName} is connected: ${connected.agents} agents have offices now.`, 'good')
    })

  const disconnect = () => {
    if (!link || !window.confirm(`Disconnect ${link.companyName}? Its agents leave the office.`)) return
    void run(async () => {
      await api.disconnectPaperclip()
      setLink(null)
    })
  }

  const toggle = (id: string, paused: boolean) =>
    run(() => (paused ? api.resumePaperclipAgent(id) : api.pausePaperclipAgent(id)))

  const closePanel = (text: string) => {
    setPanel(null)
    if (text) office.notify(text, 'good')
  }

  if (link === undefined) return null

  return (
    // It sits inside the dialog's ReachFits form: Enter here mustn't submit that form.
    <fieldset className="agent-form paperclip" onKeyDown={(e) => e.key === 'Enter' && e.target instanceof HTMLInputElement && e.preventDefault()}>
      <legend>Paperclip agents</legend>
      {link ? (
        <>
          <p className="status-text">
            Connected to <strong>{link.companyName}</strong> at {link.baseUrl}. Every agent has an office; new hires get one by themselves.
          </p>
          {agents.length > 0 && (
            <ul className="agent-list">
              {agents.map((a) => {
                const status = office.agentStatus(a.id)
                const paused = status?.state === 'off' || status?.state === 'budget'
                return (
                  <li key={a.id}>
                    <div>
                      <strong>{a.displayName}</strong> <span className="ai-tag">AI</span>
                      <span className="status-text"> · {activityText(status)}</span>
                    </div>
                    <span className="agent-actions">
                      <button type="button" className="btn btn-quiet" disabled={busy} onClick={() => setPanel(a.id)}>Job</button>
                      <button type="button" className="btn btn-quiet" disabled={busy || status?.state === 'waiting'} onClick={() => void toggle(a.id, paused)}>
                        {paused ? 'Resume' : 'Pause'}
                      </button>
                    </span>
                  </li>
                )
              })}
            </ul>
          )}
          {panel === 'hire' && <HireAgentForm onDone={closePanel} />}
          {panel && panel !== 'hire' && (
            <AgentJobEditor key={panel} userId={panel} name={agents.find((a) => a.id === panel)?.displayName ?? 'Agent'} onDone={closePanel} />
          )}
          <div className="hire-actions">
            <button type="button" className="btn btn-quiet" disabled={busy} onClick={disconnect}>Disconnect Paperclip</button>
            {panel !== 'hire' && <button type="button" className="btn btn-knock" onClick={() => setPanel('hire')}>Hire an AI agent</button>}
          </div>
        </>
      ) : (
        <>
          <p className="status-text">Run your AI company in Paperclip and work with it here: each agent gets an office, a door that shows its work, and a chat.</p>
          <label className="field">
            <span>Paperclip address</span>
            <input type="url" value={form.baseUrl} onChange={(e) => setForm({ ...form, baseUrl: e.target.value })} placeholder="https://paperclip.example.com" />
          </label>
          <label className="field">
            <span>User API key</span>
            <input value={form.apiKey} onChange={(e) => setForm({ ...form, apiKey: e.target.value })} placeholder="pcp_board_…" autoComplete="off" />
            <small>Make one on the Paperclip server: paperclipai token board create</small>
          </label>
          {companies && companies.length > 0 && (
            <label className="field">
              <span>Company</span>
              <select value={form.companyId} onChange={(e) => setForm({ ...form, companyId: e.target.value })}>
                {companies.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
              </select>
            </label>
          )}
          {companies && companies.length > 0 ? (
            <button type="button" className="btn btn-knock" disabled={busy || !form.companyId} onClick={() => void connect()}>
              {busy ? 'Connecting…' : 'Connect company'}
            </button>
          ) : (
            <button type="button" className="btn btn-knock" disabled={busy || !form.baseUrl || !form.apiKey} onClick={() => void findCompanies()}>
              {busy ? 'Checking…' : 'Find my companies'}
            </button>
          )}
        </>
      )}
      {error && <p className="form-error" role="alert">{error}</p>}
    </fieldset>
  )
}
