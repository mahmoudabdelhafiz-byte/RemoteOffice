import { useEffect, useMemo, useRef, useState } from 'react'
import { directChannelId, type ChannelType } from '../../api/types'
import { useOffice } from '../../realtime/OfficeContext'
import { Avatar } from '../presence/Avatar'
import { formatTime } from '../presence/status'

interface Channel {
  type: ChannelType
  /** Room id for room chat, the other person's id for direct messages. */
  target: string | null
  channelId: string
  name: string
}

/** Lounge chat for everyone, a chat for the room you're in, and direct messages. */
export function ChatPanel() {
  const office = useOffice()
  const lounge: Channel | null = office.office ? { type: 'Lounge', target: null, channelId: office.office.id, name: 'Lounge' } : null
  const [active, setActive] = useState<Channel | null>(null)
  const current = active ?? lounge

  const roomChannel: Channel | null = useMemo(() => {
    const roomId = office.call?.roomId
    // Meeting rooms get their own chat while you're inside; the lounge already has the lounge channel.
    const room = office.office?.rooms.find((r) => r.id === roomId && r.type === 'Meeting')
    return room ? { type: 'Room', target: room.id, channelId: room.id, name: room.name } : null
  }, [office.call, office.office])

  const people = (office.office?.members ?? []).filter((m) => m.id !== office.me.id && !m.isAgent)

  useEffect(() => {
    if (!current) return
    void office.loadHistory(current.type, current.channelId, current.target ?? undefined)
    office.markRead(current.channelId)
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [current?.channelId])

  if (!current) return <aside className="chat" />

  const dm = (userId: string, name: string): Channel => ({ type: 'Direct', target: userId, channelId: directChannelId(office.me.id, userId), name })

  return (
    <aside className="chat" aria-label="Chat">
      <nav className="chat-channels">
        {[lounge!, ...(roomChannel ? [roomChannel] : [])].map((c) => (
          <ChannelButton key={c.channelId} channel={c} active={current.channelId === c.channelId} onSelect={setActive} />
        ))}
        <span className="chat-divider">Direct</span>
        {people.map((p) => {
          const c = dm(p.id, p.displayName)
          return <ChannelButton key={p.id} channel={c} active={current.channelId === c.channelId} onSelect={setActive} avatarOf={p.id} />
        })}
      </nav>
      <Conversation channel={current} />
    </aside>
  )
}

function ChannelButton({ channel, active, onSelect, avatarOf }: { channel: Channel; active: boolean; onSelect: (c: Channel) => void; avatarOf?: string }) {
  const office = useOffice()
  const unread = office.unread[channel.channelId] ?? 0
  return (
    <button className={`channel${active ? ' is-active' : ''}`} onClick={() => onSelect(channel)} aria-current={active}>
      {avatarOf && <Avatar member={office.member(avatarOf)} status={office.statusOf(avatarOf)} size={20} />}
      <span>{channel.name}</span>
      {unread > 0 && !active && <span className="unread">{unread}</span>}
    </button>
  )
}

function Conversation({ channel }: { channel: Channel }) {
  const office = useOffice()
  const [draft, setDraft] = useState('')
  const list = office.messages[channel.channelId] ?? []
  const bottom = useRef<HTMLDivElement>(null)

  useEffect(() => {
    bottom.current?.scrollIntoView({ block: 'end' })
    office.markRead(channel.channelId)
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [list.length, channel.channelId])

  const send = async (e: React.FormEvent) => {
    e.preventDefault()
    const body = draft.trim()
    if (!body) return
    setDraft('')
    await office.send(channel.type, channel.target, body)
  }

  return (
    <div className="conversation">
      <h2 className="conversation-title">{channel.name}</h2>
      <div className="messages">
        {list.length === 0 && <p className="empty">No messages yet. Say hello.</p>}
        {list.map((m, i) => {
          const sender = office.member(m.senderId)
          const grouped = i > 0 && list[i - 1]!.senderId === m.senderId
          return (
            <div key={m.id} className={`message${grouped ? ' is-grouped' : ''}${m.senderId === office.me.id ? ' is-mine' : ''}`}>
              {!grouped && (
                <div className="message-meta">
                  <Avatar member={sender} size={22} />
                  <strong>{sender?.displayName ?? 'Someone'}</strong>
                  <time dateTime={m.createdAt}>{formatTime(m.createdAt)}</time>
                </div>
              )}
              <p>{m.body}</p>
            </div>
          )
        })}
        <div ref={bottom} />
      </div>
      <form className="composer" onSubmit={send}>
        <input value={draft} onChange={(e) => setDraft(e.target.value)} placeholder={`Message ${channel.name}`} aria-label={`Message ${channel.name}`} maxLength={4000} />
        <button className="btn btn-enter" disabled={!draft.trim()}>Send</button>
      </form>
    </div>
  )
}
