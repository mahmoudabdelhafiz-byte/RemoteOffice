import { useEffect, useRef, useState } from 'react'
import { api, ApiError } from '../../api/client'
import { useOffice } from '../../realtime/OfficeContext'

const DAYS = ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat']

/**
 * Your work hours, in your own time zone. Off (the default): being online means being in the office, and knocks
 * ring whenever your door is open. On: knocks outside your hours don't ring; you see a quiet card saying someone is
 * at your door, which you can still answer.
 */
export function WorkHoursDialog({ onClose }: { onClose: () => void }) {
  const office = useOffice()
  const dialog = useRef<HTMLDialogElement>(null)
  const me = office.office?.members.find((m) => m.id === office.me.id) ?? office.me
  const [enabled, setEnabled] = useState(me.useWorkHours ?? false)
  const [start, setStart] = useState(me.workStart || '09:00')
  const [end, setEnd] = useState(me.workEnd || '18:00')
  const [days, setDays] = useState<number[]>(me.workDays ?? [0, 1, 2, 3, 4])
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    dialog.current?.showModal()
  }, [])

  const toggle = (d: number) => setDays((ds) => (ds.includes(d) ? ds.filter((x) => x !== d) : [...ds, d].sort()))

  const save = async (e: React.FormEvent) => {
    e.preventDefault()
    setBusy(true)
    setError(null)
    try {
      await api.setWorkHours({ enabled, start, end, days })
      office.notify(enabled ? 'Your work hours are saved.' : "Work hours are off: when you're online, you're in the office.", 'good')
      dialog.current?.close()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Something went wrong. Try again.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <dialog ref={dialog} className="dialog work-hours-dialog" onClose={onClose} aria-labelledby="work-hours-title">
      <form onSubmit={save}>
        <header className="dialog-head">
          <h2 id="work-hours-title">Work hours</h2>
          <button type="button" className="btn btn-quiet" onClick={() => dialog.current?.close()}>Close</button>
        </header>
        <label className="work-hours-switch">
          <input type="checkbox" checked={enabled} onChange={(e) => setEnabled(e.target.checked)} />
          <span>
            <strong>Use work hours</strong>
            <span className="status-text">
              {enabled
                ? ` In your time zone (${me.timeZone.replaceAll('_', ' ')}). Outside these hours knocks don't ring: you see who is waiting at your door and can still let them in.`
                : " Off: when you're online, you're in the office. Knocks ring whenever your door is open."}
            </span>
          </span>
        </label>
        <fieldset className="work-hours-fields" disabled={!enabled}>
        <div className="hire-row">
          <label className="field">
            <span>Start</span>
            <input type="time" required value={start} onChange={(e) => setStart(e.target.value)} />
          </label>
          <label className="field">
            <span>End</span>
            <input type="time" required value={end} onChange={(e) => setEnd(e.target.value)} />
          </label>
        </div>
        <fieldset className="work-days">
          <legend className="status-text">Days</legend>
          {DAYS.map((d, i) => (
            <label key={d}>
              <input type="checkbox" checked={days.includes(i)} onChange={() => toggle(i)} /> {d}
            </label>
          ))}
        </fieldset>
        </fieldset>
        {error && <p className="form-error" role="alert">{error}</p>}
        <div className="hire-actions">
          <span />
          <button className="btn btn-knock" disabled={busy || (enabled && (days.length === 0 || start === end))}>{busy ? 'Saving…' : 'Save'}</button>
        </div>
      </form>
    </dialog>
  )
}
