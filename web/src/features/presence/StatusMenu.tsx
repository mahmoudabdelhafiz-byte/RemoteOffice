import { useState } from 'react'
import type { PresenceStatus } from '../../api/types'
import { useOffice } from '../../realtime/OfficeContext'
import { Avatar } from './Avatar'
import { statusText } from './status'
import { Door } from '../floor/Door'
import { WorkHoursDialog } from './WorkHoursDialog'
import { pushStateText, usePush } from '../notify/usePush'

const FOCUS_OPTIONS = [
  { label: '30 minutes', minutes: 30 },
  { label: '1 hour', minutes: 60 },
  { label: '2 hours', minutes: 120 },
  { label: 'Until I turn it off', minutes: 0 },
]

export function StatusMenu() {
  const office = useOffice()
  const [open, setOpen] = useState(false)
  const [hoursOpen, setHoursOpen] = useState(false)
  const status = office.statusOf(office.me.id)
  const push = usePush()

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
          <button role="menuitem" onClick={() => { setOpen(false); setHoursOpen(true) }}>
            <svg width="28" height="28" viewBox="0 0 28 28" aria-hidden="true"><circle cx="14" cy="14" r="10" fill="none" stroke="currentColor" strokeWidth="2" /><path d="M14 8v6l4 3" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" /></svg> <span><strong>Work hours</strong>When knocks ring</span>
          </button>
          {push.state && (
            <button role="menuitem" disabled={push.state !== 'on' && push.state !== 'off'}
              onClick={() => void (push.state === 'on' ? push.turnOff() : push.turnOn())}>
              <svg width="28" height="28" viewBox="0 0 28 28" aria-hidden="true"><path d="M8 19V13a6 6 0 0 1 12 0v6l2 2H6z M12 23h4" fill="none" stroke="currentColor" strokeWidth="2" strokeLinejoin="round" /></svg>
              <span><strong>{push.state === 'on' ? 'Turn off notifications' : 'Turn on notifications'}</strong>{pushStateText[push.state]}</span>
            </button>
          )}
        </div>
      )}
      {hoursOpen && <WorkHoursDialog onClose={() => setHoursOpen(false)} />}
    </div>
  )
}
