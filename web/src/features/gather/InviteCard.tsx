import { useEffect, useRef, useState } from 'react'
import type { GatheringInvite } from '../../api/types'
import { useOffice } from '../../realtime/OfficeContext'
import { Avatar } from '../presence/Avatar'
import { CupIcon, MeetingIcon } from './GatherDialogs'

/**
 * An invitation to coffee time or a meeting. Free people walk over automatically after a short countdown
 * (with their mic on) unless they choose "Not now"; busy people just see the invitation.
 */
export function InviteCard({ invite }: { invite: GatheringInvite }) {
  const office = useOffice()
  const [left, setLeft] = useState(invite.autoJoinSeconds)
  const done = useRef(false)
  const coffee = invite.kind === 'Coffee'

  const join = () => {
    if (done.current) return
    done.current = true
    void office.joinGathering(invite.id)
  }
  const decline = () => {
    if (done.current) return
    done.current = true
    void office.declineGathering(invite.id)
  }

  useEffect(() => {
    playChime()
  }, [invite.id])

  // Countdown to joining automatically.
  useEffect(() => {
    if (left === null) return
    if (left <= 0) {
      join()
      return
    }
    const t = window.setTimeout(() => setLeft((s) => (s === null ? null : s - 1)), 1000)
    return () => window.clearTimeout(t)
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [left])

  // Invitations end after a while; quietly drop busy people's cards then.
  useEffect(() => {
    const ms = new Date(invite.expiresAt).getTime() - Date.now()
    const t = window.setTimeout(() => !done.current && office.declineGathering(invite.id), Math.max(0, ms))
    return () => window.clearTimeout(t)
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [invite.id])

  return (
    <div className={`tray-card invite invite-${invite.kind.toLowerCase()}`} role="alertdialog" aria-label={coffee ? 'Coffee time' : 'Meeting invitation'}>
      <div className="incoming-head">
        <span className="gather-icon" aria-hidden="true">{coffee ? <CupIcon /> : <MeetingIcon />}</span>
        <div>
          <strong>{coffee ? `Coffee time in the ${invite.roomName}` : `Meeting in ${invite.roomName}`}</strong>
          <p className="reason">
            <Avatar member={office.member(invite.organizerId)} size={18} /> {invite.organizerName} {coffee ? 'called everyone over' : 'invited you'}
            {invite.topic && <>: “{invite.topic}”</>}
          </p>
        </div>
      </div>
      <p className="context">
        {left !== null
          ? `Walking over in ${left}s with your mic on.`
          : 'You’re busy, so you won’t be moved. Join when you’re ready.'}
      </p>
      <div className="incoming-actions">
        <button className="btn btn-enter" onClick={join}>Join now</button>
        <button className="btn btn-quiet" onClick={decline}>Not now</button>
      </div>
      {left !== null && invite.autoJoinSeconds && (
        <span className="ring-timer" style={{ ['--left' as string]: `${(left / invite.autoJoinSeconds) * 100}%` }} />
      )}
    </div>
  )
}

/** A short two-note chime, made with Web Audio. */
function playChime() {
  try {
    const ctx = new AudioContext()
    ;[[660, 0], [880, 0.16]].forEach(([freq, offset]) => {
      const osc = ctx.createOscillator()
      const gain = ctx.createGain()
      osc.type = 'sine'
      osc.frequency.value = freq!
      gain.gain.setValueAtTime(0.0001, ctx.currentTime + offset!)
      gain.gain.exponentialRampToValueAtTime(0.25, ctx.currentTime + offset! + 0.02)
      gain.gain.exponentialRampToValueAtTime(0.0001, ctx.currentTime + offset! + 0.4)
      osc.connect(gain).connect(ctx.destination)
      osc.start(ctx.currentTime + offset!)
      osc.stop(ctx.currentTime + offset! + 0.45)
    })
    window.setTimeout(() => void ctx.close(), 900)
  } catch {
    /* audio may be blocked until the page has been used */
  }
}
