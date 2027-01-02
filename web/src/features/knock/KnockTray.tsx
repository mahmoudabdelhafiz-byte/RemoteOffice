import { useEffect, useState } from 'react'
import type { Knock } from '../../api/types'
import { useOffice } from '../../realtime/OfficeContext'
import { InviteCard } from '../gather/InviteCard'
import { Avatar } from '../presence/Avatar'

/** Incoming knocks (with answer buttons), the knock you're waiting on, and short notices. */
export function KnockTray() {
  const office = useOffice()
  return (
    <div className="tray" aria-live="polite">
      {office.invites.map((i) => (
        <InviteCard key={i.id} invite={i} />
      ))}
      {office.incoming.map((k) => (
        <IncomingKnock key={k.id} knock={k} />
      ))}
      {office.outgoing && (
        <div className="tray-card outgoing">
          <p>
            {office.outgoing.queued
              ? `Waiting for ${office.outgoing.toName} to be free`
              : office.outgoing.status === 'Snoozed'
                ? `${office.outgoing.toName} will be free in 5 minutes`
                : `Knocking on ${office.outgoing.toName}'s door`}
          </p>
          <button className="btn btn-quiet" onClick={() => office.cancelKnock()}>Cancel knock</button>
        </div>
      )}
      {office.notices.map((n) => (
        <div key={n.id} className={`tray-card notice tone-${n.tone}`} role="status">
          <p>{n.text}</p>
          <button className="icon-btn" aria-label="Dismiss" onClick={() => office.dismiss(n.id)}>×</button>
        </div>
      ))}
    </div>
  )
}

function IncomingKnock({ knock }: { knock: Knock }) {
  const office = useOffice()
  const remaining = useCountdown(knock.ringsUntil)

  // Outside your work hours the knock waits quietly: no sound, and answering is up to you.
  const quiet = knock.queued
  useEffect(() => {
    if (!quiet) playKnock()
  }, [knock.id, quiet])

  return (
    <div className={`tray-card incoming${quiet ? ' is-quiet' : ''}`} role="alertdialog" data-knock-id={knock.id}
      aria-label={quiet ? `${knock.fromName} is waiting at your door` : `${knock.fromName} is knocking`}>
      <div className="incoming-head">
        <Avatar member={office.member(knock.fromUserId)} size={36} />
        <div>
          <strong>{quiet ? `${knock.fromName} is waiting at your door` : `${knock.fromName} is knocking`}</strong>
          {quiet && <p className="context">It's outside your work hours. Let them in if you like; otherwise it rings when your hours start.</p>}
          {knock.reason && <p className="reason">“{knock.reason}”</p>}
        </div>
      </div>
      {knock.context && knock.context.length > 0 && (
        <p className="context">Working on: {knock.context.map((t) => t.title).join(', ')}</p>
      )}
      <div className="incoming-actions">
        <button className="btn btn-enter" onClick={() => office.answer(knock.id, 'Accept')}>Come in</button>
        {!quiet && <button className="btn btn-quiet" onClick={() => office.answer(knock.id, 'InFiveMinutes')}>In 5 min</button>}
        <button className="btn btn-quiet" onClick={() => office.answer(knock.id, 'Decline')}>Not now</button>
      </div>
      {remaining !== null && <span className="ring-timer" style={{ ['--left' as string]: `${(remaining / 60) * 100}%` }} />}
    </div>
  )
}

function useCountdown(until: string | null): number | null {
  const [now, setNow] = useState(() => Date.now())
  useEffect(() => {
    if (!until) return
    const t = window.setInterval(() => setNow(Date.now()), 1000)
    return () => window.clearInterval(t)
  }, [until])
  if (!until) return null
  return Math.max(0, Math.round((new Date(until).getTime() - now) / 1000))
}

/** Two soft knocks, made with Web Audio so there's no sound file to ship. */
function playKnock() {
  try {
    const ctx = new AudioContext()
    ;[0, 0.18].forEach((offset) => {
      const osc = ctx.createOscillator()
      const gain = ctx.createGain()
      osc.type = 'triangle'
      osc.frequency.value = 170
      gain.gain.setValueAtTime(0.0001, ctx.currentTime + offset)
      gain.gain.exponentialRampToValueAtTime(0.5, ctx.currentTime + offset + 0.01)
      gain.gain.exponentialRampToValueAtTime(0.0001, ctx.currentTime + offset + 0.12)
      osc.connect(gain).connect(ctx.destination)
      osc.start(ctx.currentTime + offset)
      osc.stop(ctx.currentTime + offset + 0.14)
    })
    window.setTimeout(() => void ctx.close(), 600)
  } catch {
    /* audio may be blocked until the user interacts with the page */
  }
}
