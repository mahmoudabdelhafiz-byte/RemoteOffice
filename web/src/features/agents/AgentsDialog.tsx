import { useEffect, useRef, useState } from 'react'
import { api, ApiError } from '../../api/client'
import { useOffice } from '../../realtime/OfficeContext'
import { activityText } from './agentText'
import { PaperclipSection } from './PaperclipSection'

/** Admins add AI colleagues with their own offices: a ReachFits marketing employee, or a whole Paperclip company. */
export function AgentsDialog({ onClose }: { onClose: () => void }) {
  const office = useOffice()
  const dialog = useRef<HTMLDialogElement>(null)
  const [form, setForm] = useState({ displayName: '', title: 'Marketing employee', baseUrl: '', apiKey: '' })
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  useEffect(() => {
    dialog.current?.showModal()
  }, [])

  const agents = (office.office?.members ?? []).filter((m) => m.isAgent && m.agentSource !== 'paperclip')
  const set = (k: keyof typeof form) => (e: React.ChangeEvent<HTMLInputElement>) => setForm({ ...form, [k]: e.target.value })

  const add = async (e: React.FormEvent) => {
    e.preventDefault()
    setBusy(true)
    setError(null)
    try {
      const added = await api.addAgent(form)
      office.notify(`${added.displayName} has an office now.`, 'good')
      setForm({ displayName: '', title: 'Marketing employee', baseUrl: '', apiKey: '' })
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Something went wrong. Try again.')
    } finally {
      setBusy(false)
    }
  }

  const remove = async (id: string, name: string) => {
    if (!window.confirm(`Remove ${name} and its office?`)) return
    try {
      await api.removeAgent(id)
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Something went wrong.')
    }
  }

  return (
    <dialog ref={dialog} className="dialog agents-dialog" onClose={onClose} aria-labelledby="agents-title">
      <form onSubmit={add}>
        <header>
          <h2 id="agents-title">AI colleagues</h2>
          <p className="status-text">
            An AI colleague gets its own office. Its door shows what it's doing and what waits for people, and anyone can open a chat with it.
          </p>
        </header>

        {agents.length > 0 && (
          <ul className="agent-list">
            {agents.map((a) => (
              <li key={a.id}>
                <div>
                  <strong>{a.displayName}</strong> <span className="ai-tag">AI</span>
                  <span className="status-text"> · {activityText(office.agentStatus(a.id))}</span>
                </div>
                <button type="button" className="btn btn-quiet" onClick={() => void remove(a.id, a.displayName)}>Remove</button>
              </li>
            ))}
          </ul>
        )}

        <PaperclipSection />

        <fieldset className="agent-form">
          <legend>Add a ReachFits marketing employee</legend>
          <label className="field"><span>Name</span><input required maxLength={60} value={form.displayName} onChange={set('displayName')} placeholder="Nadia" /></label>
          <label className="field"><span>Title</span><input maxLength={120} value={form.title} onChange={set('title')} /></label>
          <label className="field">
            <span>ReachFits address</span>
            <input required type="url" value={form.baseUrl} onChange={set('baseUrl')} placeholder="https://marketingiq.example.com" />
          </label>
          <label className="field">
            <span>Office key</span>
            <input required value={form.apiKey} onChange={set('apiKey')} placeholder="rf_emp_…" autoComplete="off" />
            <small>In ReachFits: Marketing employee → Unifyri Office → Make a key.</small>
          </label>
        </fieldset>
        {error && <p className="form-error" role="alert">{error}</p>}

        <footer className="dialog-actions">
          <button type="button" className="btn btn-quiet" onClick={() => dialog.current?.close()}>Close</button>
          <button type="submit" className="btn btn-knock" disabled={busy}>{busy ? 'Connecting…' : 'Add AI colleague'}</button>
        </footer>
      </form>
    </dialog>
  )
}
