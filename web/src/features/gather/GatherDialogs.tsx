import { useEffect, useMemo, useRef, useState } from 'react'
import { useOffice } from '../../realtime/OfficeContext'
import { Avatar } from '../presence/Avatar'
import { STATUS_LABEL } from '../presence/status'

/** Confirm "Coffee time": everyone online is invited to the lounge. */
export function CoffeeDialog({ onClose }: { onClose: () => void }) {
  const office = useOffice()
  const dialog = useRef<HTMLDialogElement>(null)
  const [busy, setBusy] = useState(false)
  useEffect(() => dialog.current?.showModal(), [])

  const others = (office.office?.members ?? []).filter((m) => m.id !== office.me.id && !m.isAgent)
  const online = others.filter((m) => office.statusOf(m.id) !== 'Offline')
  const free = online.filter((m) => ['Available', 'Away'].includes(office.statusOf(m.id)))
  const lounge = office.office?.rooms.find((r) => r.type === 'Lounge')

  const start = async () => {
    setBusy(true)
    const ok = await office.startCoffee()
    setBusy(false)
    if (ok) dialog.current?.close()
  }

  return (
    <dialog ref={dialog} className="dialog" onClose={onClose} aria-labelledby="coffee-title">
      <form method="dialog" onSubmit={(e) => { e.preventDefault(); void start() }}>
        <header className="dialog-head gather-head">
          <span className="gather-icon" aria-hidden="true"><CupIcon /></span>
          <div>
            <h2 id="coffee-title">Coffee time?</h2>
            <p className="status-text">Everyone online is invited to the {lounge?.name ?? 'lounge'} for a chat, mics on.</p>
          </div>
        </header>
        {online.length === 0 ? (
          <p className="hint-quiet">Nobody else is online right now.</p>
        ) : (
          <>
            <div className="avatar-row">
              {online.map((m) => <Avatar key={m.id} member={m} status={office.statusOf(m.id)} size={32} />)}
            </div>
            <p className="hint-quiet">
              {free.length} will walk over after a 10-second countdown unless they choose "Not now".
              {online.length > free.length && ` ${online.length - free.length} in Focus or a call will just see the invitation.`}
            </p>
          </>
        )}
        <footer className="dialog-actions">
          <button type="button" className="btn btn-quiet" onClick={() => dialog.current?.close()}>Cancel</button>
          <button type="submit" className="btn btn-primary" disabled={busy || !lounge}>{busy ? 'Calling…' : 'Call coffee time'}</button>
        </footer>
      </form>
    </dialog>
  )
}

/** "Start meeting": choose people, a meeting room and an optional topic. */
export function MeetingDialog({ onClose, preselect }: { onClose: () => void; preselect?: string[] }) {
  const office = useOffice()
  const dialog = useRef<HTMLDialogElement>(null)
  const rooms = useMemo(() => (office.office?.rooms ?? []).filter((r) => r.type === 'Meeting'), [office.office])
  const freeRoom = rooms.find((r) => !(office.occupancy[r.id]?.length)) ?? rooms[0]
  const [roomId, setRoomId] = useState(freeRoom?.id ?? '')
  const [picked, setPicked] = useState<Set<string>>(() => new Set(preselect ?? []))
  const [topic, setTopic] = useState('')
  const [busy, setBusy] = useState(false)
  useEffect(() => dialog.current?.showModal(), [])

  const people = (office.office?.members ?? []).filter((m) => m.id !== office.me.id && !m.isAgent)
  const room = rooms.find((r) => r.id === roomId)
  const inside = room ? office.occupancy[room.id] ?? [] : []
  const total = new Set([...inside, office.me.id, ...picked]).size
  const tooMany = !!room && total > room.capacity

  const toggle = (id: string) =>
    setPicked((prev) => {
      const next = new Set(prev)
      if (next.has(id)) next.delete(id)
      else next.add(id)
      return next
    })

  const start = async (e: React.FormEvent) => {
    e.preventDefault()
    setBusy(true)
    const ok = await office.startMeeting(roomId, [...picked], topic.trim())
    setBusy(false)
    if (ok) dialog.current?.close()
  }

  return (
    <dialog ref={dialog} className="dialog meeting-dialog" onClose={onClose} aria-labelledby="meeting-title">
      <form onSubmit={start}>
        <header>
          <h2 id="meeting-title">Start a meeting</h2>
          <p className="status-text">The people you pick get an invitation and walk to the room with you.</p>
        </header>

        <label className="field">
          <span>Topic (optional)</span>
          <input value={topic} maxLength={140} onChange={(e) => setTopic(e.target.value)} placeholder="Sprint review" />
        </label>

        <fieldset className="pick-list">
          <legend>Who's coming</legend>
          {people.map((m) => {
            const status = office.statusOf(m.id)
            return (
              <label key={m.id} className={`pick${picked.has(m.id) ? ' is-on' : ''}`}>
                <input type="checkbox" checked={picked.has(m.id)} onChange={() => toggle(m.id)} />
                <Avatar member={m} status={status} size={26} />
                <span>
                  <strong>{m.displayName}</strong>
                  <small>{status === 'Offline' ? 'Offline: gets a message' : STATUS_LABEL[status]}</small>
                </span>
              </label>
            )
          })}
        </fieldset>

        <label className="field">
          <span>Room</span>
          <select value={roomId} onChange={(e) => setRoomId(e.target.value)}>
            {rooms.map((r) => {
              const n = office.occupancy[r.id]?.length ?? 0
              return <option key={r.id} value={r.id}>{r.name} (fits {r.capacity}{n ? `, ${n} inside now` : ''})</option>
            })}
          </select>
          {tooMany && <small className="form-error">{room!.name} fits {room!.capacity}. Pick a bigger room or fewer people.</small>}
        </label>

        <footer className="dialog-actions">
          <button type="button" className="btn btn-quiet" onClick={() => dialog.current?.close()}>Cancel</button>
          <button type="submit" className="btn btn-primary" disabled={busy || picked.size === 0 || !roomId || tooMany}>
            {busy ? 'Starting…' : picked.size ? `Start meeting with ${picked.size}` : 'Start meeting'}
          </button>
        </footer>
      </form>
    </dialog>
  )
}

export function CupIcon() {
  return (
    <svg viewBox="0 0 24 24" width="20" height="20" aria-hidden="true">
      <path d="M4 9h12v5a5 5 0 01-5 5H9a5 5 0 01-5-5z" fill="currentColor" />
      <path d="M16 10h1.5a2.5 2.5 0 010 5H16" fill="none" stroke="currentColor" strokeWidth="2" />
      <path d="M8 3c0 1.5 1 1.5 1 3M12 3c0 1.5 1 1.5 1 3" fill="none" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" />
    </svg>
  )
}

export function MeetingIcon() {
  return (
    <svg viewBox="0 0 24 24" width="20" height="20" aria-hidden="true">
      <rect x="5" y="9" width="14" height="7" rx="3.5" fill="currentColor" />
      <circle cx="7" cy="6" r="2" fill="currentColor" />
      <circle cx="12" cy="5.5" r="2" fill="currentColor" />
      <circle cx="17" cy="6" r="2" fill="currentColor" />
      <circle cx="9" cy="19" r="2" fill="currentColor" />
      <circle cx="15" cy="19" r="2" fill="currentColor" />
    </svg>
  )
}
