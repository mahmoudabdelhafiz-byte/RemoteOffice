import { useEffect, useRef, useState } from 'react'
import { api } from '../../api/client'
import type { WorkTask } from '../../api/types'
import { useOffice } from '../../realtime/OfficeContext'
import { Avatar } from '../presence/Avatar'
import { statusText } from '../presence/status'

const MAX = 140

/** Knock on someone's door with a short reason, so they know what it's about before saying "come in". */
export function KnockDialog({ userId, onClose }: { userId: string; onClose: () => void }) {
  const office = useOffice()
  const member = office.member(userId)
  const [reason, setReason] = useState('')
  const [tasks, setTasks] = useState<WorkTask[] | null>(null)
  const dialog = useRef<HTMLDialogElement>(null)

  useEffect(() => {
    dialog.current?.showModal()
    api.work(userId).then(setTasks).catch(() => setTasks([]))
  }, [userId])

  if (!member) return null
  const status = office.statusOf(userId)

  const submit = async (e: React.FormEvent) => {
    e.preventDefault()
    await office.knock(userId, reason.trim())
    onClose()
  }

  return (
    <dialog ref={dialog} className="dialog" onClose={onClose} aria-labelledby="knock-title">
      <form onSubmit={submit}>
        <header className="dialog-head">
          <Avatar member={member} status={status} size={40} />
          <div>
            <h2 id="knock-title">Knock on {member.displayName.split(' ')[0]}'s door</h2>
            <p className="status-text">{statusText(office.presence[userId])}{member.title ? ` · ${member.title}` : ''}</p>
          </div>
        </header>

        {(status === 'Focus' || status === 'InMeeting') && (
          <p className="hint">They're busy right now. Your knock will wait and ring as soon as they're free.</p>
        )}

        <label className="field">
          <span>What's it about?</span>
          <input
            autoFocus
            value={reason}
            maxLength={MAX}
            onChange={(e) => setReason(e.target.value)}
            placeholder="Quick question about the gate API, 2 min"
          />
          <small>{MAX - reason.length} characters left</small>
        </label>

        {tasks && tasks.length > 0 && (
          <div className="work-context">
            <span>Working on</span>
            <ul>
              {tasks.slice(0, 3).map((t) => (
                <li key={t.id}>
                  {t.url ? <a href={t.url} target="_blank" rel="noopener noreferrer">{t.title}</a> : t.title}
                  {t.projectName && <small> in {t.projectName}</small>}
                </li>
              ))}
            </ul>
          </div>
        )}

        <footer className="dialog-actions">
          <button type="button" className="btn btn-quiet" onClick={() => dialog.current?.close()}>Cancel</button>
          <button type="submit" className="btn btn-knock">Knock</button>
        </footer>
      </form>
    </dialog>
  )
}
