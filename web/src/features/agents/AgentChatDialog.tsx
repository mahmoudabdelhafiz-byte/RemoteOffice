import { useEffect, useRef, useState } from 'react'
import { api, ApiError } from '../../api/client'
import { useOffice } from '../../realtime/OfficeContext'
import { Avatar } from '../presence/Avatar'
import { activityText, waitingText } from './agentText'

interface Line {
  from: 'me' | 'agent' | 'note'
  text: string
}

/** While waiting for a Paperclip agent's reply, how often to look and for how long. */
const POLL_MS = 2500
const WAIT_MS = 5 * 60_000

/**
 * Chat with an AI colleague instead of knocking. A ReachFits employee answers at once, only from its own data.
 * A Paperclip agent gets each message as a comment on your own chat ticket and replies when it has worked on it,
 * so the dialog loads the conversation and keeps looking for the reply. You can also give it a task.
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
  const [waitingSince, setWaitingSince] = useState<number | null>(null)
  const paperclip = member?.agentSource === 'paperclip'

  useEffect(() => {
    dialog.current?.showModal()
  }, [])

  // Paperclip: load the conversation, then look for replies while one is awaited.
  const agentLines = useRef(0)
  useEffect(() => {
    if (!paperclip) return
    let stopped = false
    const load = async () => {
      try {
        const history = await api.agentMessages(userId)
        if (stopped) return
        const replies = history.filter((l) => l.from === 'agent').length
        setLines((old) => [...history.map((l) => ({ from: l.from, text: l.text }) as Line), ...old.filter((l) => l.from === 'note')])
        if (replies > agentLines.current) setWaitingSince(null)
        agentLines.current = replies
      } catch {
        // Keep what's shown; the next look may work.
      }
    }
    void load()
    const timer = window.setInterval(() => void load(), POLL_MS)
    return () => {
      stopped = true
      window.clearInterval(timer)
    }
  }, [paperclip, userId])
  useEffect(() => {
    if (waitingSince === null) return
    const t = window.setTimeout(() => setWaitingSince(null), WAIT_MS)
    return () => window.clearTimeout(t)
  }, [waitingSince])
  useEffect(() => {
    // Block body: Chromium's scrollTo can return a Promise, which React would take for a cleanup function.
    log.current?.scrollTo({ top: log.current.scrollHeight })
  }, [lines, busy, waitingSince])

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
      if (answer.pending) setWaitingSince(Date.now())
      else if (answer.reply) setLines((l) => [...l, { from: 'agent', text: answer.reply! }])
    } catch (err) {
      setError(err instanceof ApiError ? err.message : `${first} can't be reached right now.`)
    } finally {
      setBusy(false)
    }
  }

  const giveTask = async () => {
    const title = text.trim()
    if (!title || busy) return
    setBusy(true)
    setError(null)
    try {
      const task = await api.givePaperclipTask(userId, title)
      setText('')
      setLines((l) => [...l, { from: 'note', text: `Task ${task.identifier} given to ${first}: ${task.title}` }])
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
        {!paperclip && waiting && <p className="hint">Waiting for people: {waiting}. Approve them in ReachFits.</p>}

        <div className="agent-chat-log" ref={log} aria-live="polite">
          {lines.length === 0 && paperclip && (
            <p className="muted">
              Messages reach {first} in Paperclip as comments on your own chat ticket, and {first} replies when it has worked on them.
              To hand over real work, write it and press "Give as a task".
            </p>
          )}
          {lines.length === 0 && !paperclip && (
            <p className="muted">
              Ask {first} how the work is going. You can also say "Contact 5 companies for CardIQ" or "Remember: keep emails short".
              Every email still waits for approval in ReachFits.
            </p>
          )}
          {lines.map((l, i) => (
            <p key={i} className={`agent-line from-${l.from}`}>{l.text}</p>
          ))}
          {busy && !paperclip && <p className="agent-line from-agent is-typing">{first} is typing…</p>}
          {waitingSince !== null && <p className="agent-line from-agent is-typing">{first} got your message and will reply here…</p>}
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
          {paperclip && (
            <button type="button" className="btn btn-quiet" disabled={busy || !text.trim()} onClick={() => void giveTask()}>Give as a task</button>
          )}
          <button type="submit" className="btn btn-knock" disabled={busy || !text.trim()}>Send</button>
        </footer>
      </form>
    </dialog>
  )
}
