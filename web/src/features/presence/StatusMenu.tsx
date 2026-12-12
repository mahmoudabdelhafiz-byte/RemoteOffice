import { useState } from 'react'
import type { PresenceStatus } from '../../api/types'
import { useOffice } from '../../realtime/OfficeContext'
import { Avatar } from './Avatar'
import { statusText } from './status'
import { Door } from '../floor/Door'

const FOCUS_OPTIONS = [
  { label: '30 minutes', minutes: 30 },
  { label: '1 hour', minutes: 60 },
  { label: '2 hours', minutes: 120 },
  { label: 'Until I turn it off', minutes: 0 },
]

export function StatusMenu() {
  const office = useOffice()
  const [open, setOpen] = useState(false)
  const status = office.statusOf(office.me.id)

  const choose = async (s: PresenceStatus, minutes?: number) => {
    setOpen(false)
    await office.setStatus(s, minutes || undefined)
  }

  return (
    <div className="status-menu">
      <button className="status-trigger" onClick={() => setOpen((o) => !o)} aria-expanded={open} aria-haspopup="menu">
        <Avatar member={office.me} status={status} size={32} />
        <span>
          <strong>{office.me.displayName}</strong>
          <span className="status-text">{statusText(office.presence[office.me.id])}</span>
        </span>
      </button>
      {open && (
        <div className="status-popover" role="menu">
          <button role="menuitem" onClick={() => choose('Available')}>
            <Door status="Available" /> <span><strong>Door open</strong>Anyone can knock</span>
          </button>
          <div className="focus-group">
            <span className="focus-title"><Door status="Focus" /><span><strong>Focus</strong>Knocks wait until you're done</span></span>
            <div className="focus-options">
              {FOCUS_OPTIONS.map((o) => (
                <button key={o.label} role="menuitem" className="chip" onClick={() => choose('Focus', o.minutes)}>{o.label}</button>
              ))}
            </div>
          </div>
          <button role="menuitem" onClick={() => choose('Away')}>
            <Door status="Away" /> <span><strong>Away</strong>Stepped out for a bit</span>
          </button>
        </div>
      )}
    </div>
  )
}
