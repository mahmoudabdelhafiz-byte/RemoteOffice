import { useEffect, useRef, useState } from 'react'
import { api, ApiError } from '../../api/client'
import { useOffice } from '../../realtime/OfficeContext'
import { Avatar } from '../presence/Avatar'
import { activityText, waitingText } from './agentText'

interface Line {
  from: 'me' | 'agent'
  text: string
}

/**
 * Chat with an AI colleague instead of knocking. Messages go to its service (ReachFits), which answers
 * only from its own data; nothing is sent to customers from here.
 */
export function AgentChatDialog({ userId, onClose }: { userId: string; onClose: () => void }) {
  const office = useOffice()
  const member = office.member(userId)
  const status = office.agentStatus(userId)
  const dialog = useRef<HTMLDialogElement>(null)
  const log = useRef<HTMLDivElement>(null)
  const [lines, setLines] = useState<Line[]>([])
  const [text, setText] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    dialog.current?.showModal()
  }, [])
  useEffect(() => {
    // Block body: Chromium's scrollTo can return a Promise, which React would take for a cleanup function.
    log.current?.scrollTo({ top: log.current.scrollHeight })
  }, [lines, busy])

  if (!member) return null
  const first = member.displayName.split(' ')[0]
  const waiting = waitingText(status)

  const send = async (e?: React.FormEvent) => {
    e?.preventDefault()
    const message = text.trim()
    if (!message || busy) return
    setLines((l) => [...l, { from: 'me', text: message }])
    setText('')
    setBusy(true)
    setError(null)
    try {
      const answer = await api.chatWithAgent(userId, message)
      setLines((l) => [...l, { from: 'agent', text: answer.reply }])
    } catch (err) {
      setError(err instanceof ApiError ? err.message : `${first} can't be reached right now.`)
    } finally {
      setBusy(false)
    }
  }

  return (
    <dialog ref={dialog} className="dialog agent-chat" onClose={onClose} aria-labelledby="agent-chat-title">
      <form onSubmit={send}>
        <header className="dialog-head">
          <Avatar member={member} status={office.statusOf(userId)} size={40} />
          <div>
            <h2 id="agent-chat-title">Chat with {first} <span className="ai-tag">AI</span></h2>
            <p className="status-text">{activityText(status)}{member.title ? ` · ${member.title}` : ''}</p>
          </div>
        </header>
        {waiting && <p className="hint">Waiting for people: {waiting}. Approve them in ReachFits.</p>}

        <div className="agent-chat-log" ref={log} aria-live="polite">
          {lines.length === 0 && (
            <p className="muted">
              Ask {first} how the work is going. You can also say "Contact 5 companies for CardIQ" or "Remember: keep emails short".
              Every email still waits for approval in ReachFits.
            </p>
          )}
          {lines.map((l, i) => (
            <p key={i} className={`agent-line from-${l.from}`}>{l.text}</p>
          ))}
          {busy && <p className="agent-line from-agent is-typing">{first} is typing…</p>}
        </div>
        {error && <p className="form-error" role="alert">{error}</p>}

        <label className="field">
          <span className="sr-only">Message</span>
          <textarea
            autoFocus
            rows={2}
            maxLength={2000}
            value={text}
            placeholder={`Message ${first}…`}
            onChange={(e) => setText(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === 'Enter' && !e.shiftKey) void send(e)
            }}
          />
        </label>
        <footer className="dialog-actions">
          <button type="button" className="btn btn-quiet" onClick={() => dialog.current?.close()}>Close</button>
          <button type="submit" className="btn btn-knock" disabled={busy || !text.trim()}>Send</button>
        </footer>
      </form>
    </dialog>
  )
}
