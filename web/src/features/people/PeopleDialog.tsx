import { useEffect, useMemo, useRef, useState } from 'react'
import { api, ApiError } from '../../api/client'
import { useOffice } from '../../realtime/OfficeContext'

const zones = (): string[] => {
  try {
    return Intl.supportedValuesOf('timeZone')
  } catch {
    return ['UTC', 'Africa/Cairo', 'Asia/Riyadh', 'Asia/Dubai', 'Europe/London']
  }
}

/**
 * Admins add people to the office; each gets their own office at once. People from Unifyri arrive by themselves.
 * They sign in with the same email at the company's sign-in (identity provider or Unifyri).
 */
export function PeopleDialog({ onClose }: { onClose: () => void }) {
  const office = useOffice()
  const dialog = useRef<HTMLDialogElement>(null)
  const myZone = office.office?.members.find((m) => m.id === office.me.id)?.timeZone ?? Intl.DateTimeFormat().resolvedOptions().timeZone
  const [form, setForm] = useState({ email: '', name: '', title: '', timeZone: myZone })
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const timeZones = useMemo(() => zones(), [])

  useEffect(() => {
    dialog.current?.showModal()
  }, [])

  const people = (office.office?.members ?? []).filter((m) => !m.isAgent).sort((a, b) => a.displayName.localeCompare(b.displayName))
  const set = (k: keyof typeof form) => (e: React.ChangeEvent<HTMLInputElement | HTMLSelectElement>) => setForm({ ...form, [k]: e.target.value })

  const add = async (e: React.FormEvent) => {
    e.preventDefault()
    setBusy(true)
    setError(null)
    try {
      const added = await api.addMember(form)
      office.notify(`${added.displayName} has an office now. They sign in with ${added.email}.`, 'good')
      setForm({ email: '', name: '', title: '', timeZone: myZone })
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Something went wrong. Try again.')
    } finally {
      setBusy(false)
    }
  }

  const remove = async (id: string, name: string) => {
    if (!window.confirm(`Remove ${name}? They can't sign in any more and their office goes.`)) return
    setError(null)
    try {
      await api.removeMember(id)
      office.notify(`${name} was removed.`, 'good')
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Something went wrong. Try again.')
    }
  }

  return (
    <dialog ref={dialog} className="dialog people-dialog" onClose={onClose} aria-labelledby="people-title">
      <form onSubmit={add}>
        <header className="dialog-head">
          <h2 id="people-title">People</h2>
          <button type="button" className="btn btn-quiet" onClick={() => dialog.current?.close()}>Close</button>
        </header>

        <fieldset className="agent-form">
          <legend>Add a person</legend>
          <p className="status-text">
            They get their own office straight away, and sign in with this email at your company's sign-in. People
            you add in Unifyri arrive here by themselves.
          </p>
          <div className="hire-row">
            <label className="field">
              <span>Work email</span>
              <input type="email" required maxLength={200} value={form.email} onChange={set('email')} placeholder="name@company.com" />
            </label>
            <label className="field">
              <span>Name</span>
              <input required maxLength={60} value={form.name} onChange={set('name')} placeholder="Full name" />
            </label>
          </div>
          <div className="hire-row">
            <label className="field">
              <span>Job title</span>
              <input maxLength={120} value={form.title} onChange={set('title')} placeholder="Yard planner" />
            </label>
            <label className="field">
              <span>Time zone</span>
              <select value={form.timeZone} onChange={set('timeZone')}>
                {timeZones.map((z) => <option key={z} value={z}>{z.replaceAll('_', ' ')}</option>)}
              </select>
            </label>
          </div>
          {error && <p className="form-error" role="alert">{error}</p>}
          <div className="hire-actions">
            <span />
            <button className="btn btn-knock" disabled={busy || !form.email.trim() || !form.name.trim()}>{busy ? 'Adding…' : 'Add person'}</button>
          </div>
        </fieldset>

        <h3 className="people-count">In the office ({people.length})</h3>
        <ul className="agent-list people-list">
          {people.map((p) => (
            <li key={p.id}>
              <div>
                <strong>{p.displayName}</strong>
                {p.isAdmin && <span className="ai-tag">Admin</span>}
                <span className="status-text"> · {p.title || 'No title'} · {p.timeZone.replaceAll('_', ' ')}</span>
              </div>
              {p.id !== office.me.id && !p.isAdmin && (
                <button type="button" className="btn btn-quiet" onClick={() => void remove(p.id, p.displayName)}>Remove</button>
              )}
            </li>
          ))}
        </ul>
      </form>
    </dialog>
  )
}
