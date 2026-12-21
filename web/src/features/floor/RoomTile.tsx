import type { Room } from '../../api/types'
import { useOffice } from '../../realtime/OfficeContext'
import { RoomScene } from '../decor/RoomScene'
import { Avatar } from '../presence/Avatar'
import { isNight, localTime, statusText } from '../presence/status'
import { activityText, waitingText } from '../agents/agentText'
import { Door } from './Door'
import { LoungeScene, MeetingScene, SCENE_H, SCENE_W, loungeSeats, meetingSeats } from './SharedScenes'

interface Props {
  room: Room
  onKnock: (userId: string) => void
  onDecorate: (room: Room) => void
  onChat: (userId: string) => void
}

export function RoomTile({ room, onKnock, onDecorate, onChat }: Props) {
  const office = useOffice()
  // Row 1 of the floor grid holds the company sign, so rooms start on row 2.
  const gridStyle = { gridColumn: `${room.x + 1} / span ${room.width}`, gridRow: `${room.y + 2} / span ${room.height}` }

  if (room.type !== 'Private') return <SharedRoom room={room} style={gridStyle} />

  const owner = room.ownerUserId ? office.member(room.ownerUserId) : undefined
  const status = owner ? office.statusOf(owner.id) : 'Offline'
  const mine = owner?.id === office.me.id
  const knocking = office.outgoing?.toUserId === owner?.id
  const agent = owner?.isAgent ? office.agentStatus(owner.id) : undefined
  const waiting = owner?.isAgent ? waitingText(agent) : ''
  const badge = owner ? office.badges[owner.id] : undefined

  return (
    <article data-room-id={room.id} className={`room room-private status-${status}${mine ? ' is-mine' : ''}${owner?.isAgent ? ' is-agent' : ''}`} style={gridStyle}>
      <header className="room-head">
        <h3>{room.name}</h3>
        {owner && <span className="room-time">{localTime(owner)}</span>}
      </header>

      <RoomScene theme={room.theme} decor={room.decor} night={isNight(owner)} logoUrl={office.office?.branding.logoUrl} title={`${room.name}, decorated`} />

      <footer className="room-foot">
        <div className="occupant">
          <Avatar member={owner} status={status} size={30} />
          <div>
            <strong>{owner?.displayName ?? 'Empty office'}{owner?.isAgent && <span className="ai-tag">AI</span>}</strong>
            <span className="status-text">{owner?.isAgent ? activityText(agent) : statusText(owner ? office.presence[owner.id] : undefined)}</span>
          </div>
        </div>
        {mine ? (
          <button className="btn btn-quiet" onClick={() => onDecorate(room)}>Decorate</button>
        ) : owner?.isAgent ? (
          <button className="btn btn-knock" onClick={() => onChat(owner.id)}>Chat</button>
        ) : owner ? (
          <button className="btn btn-knock" onClick={() => onKnock(owner.id)} disabled={knocking || status === 'Offline'}>
            {knocking ? 'Knocking…' : status === 'Offline' ? 'Offline' : 'Knock'}
          </button>
        ) : null}
      </footer>

      {waiting && <span className="door-badge agent-waiting" title="Waiting for people in ReachFits">{waiting} waiting</span>}
      {!waiting && badge && (
        <a className="door-badge" href={badge.url ?? undefined} target="_blank" rel="noopener noreferrer">{badge.text}</a>
      )}
      <Door status={status} knocking={knocking} />
    </article>
  )
}

function SharedRoom({ room, style }: { room: Room; style: React.CSSProperties }) {
  const office = useOffice()
  const inside = office.occupancy[room.id] ?? []
  const amInside = inside.includes(office.me.id)
  const branding = office.office?.branding
  const isLounge = room.type === 'Lounge'
  const seats = isLounge ? loungeSeats() : meetingSeats(room.capacity).seats
  const seated = inside.slice(0, seats.length)
  const extra = inside.length - seated.length

  return (
    <article data-room-id={room.id} className={`room room-${room.type.toLowerCase()}${inside.length ? ' is-busy' : ''}`} style={style}>
      <header className="room-head">
        <h3>
          {branding?.logoUrl && <img className="room-logo" src={branding.logoUrl} alt="" />}
          {room.name}
        </h3>
        <span className="room-time">{inside.length ? `${inside.length} inside` : 'Empty'}</span>
      </header>

      <div className="scene-wrap">
        {isLounge ? (
          <LoungeScene id={`s${room.id.slice(0, 8)}`} wallColor="#efe6da" night={isNight(office.me)} />
        ) : (
          <MeetingScene id={`s${room.id.slice(0, 8)}`} capacity={room.capacity} wallColor="#e4eaef"
            logoUrl={branding?.logoUrl ?? null} companyName={branding?.companyName ?? ''} />
        )}
        {/* People in the room sit in the chairs */}
        {seated.map((userId, i) => (
          <span key={userId} className="seated" style={{ left: `${(seats[i]!.x / SCENE_W) * 100}%`, top: `${(seats[i]!.y / SCENE_H) * 100}%` }}>
            <Avatar member={office.member(userId)} size={24} />
          </span>
        ))}
        {extra > 0 && <span className="seated-extra">+{extra} more</span>}
      </div>

      <footer className="room-foot">
        <span className="status-text">
          {room.doorClosed ? 'Door closed: knock to join' : isLounge ? 'Drop in any time' : `Up to ${room.capacity} people`}
        </span>
        {amInside ? (
          <button className="btn btn-quiet" onClick={() => office.leaveCall()}>Leave</button>
        ) : (
          <button className="btn btn-enter" onClick={() => office.enterRoom(room.id)}>Walk in</button>
        )}
      </footer>
      <Door status={room.doorClosed ? 'Focus' : 'Available'} />
    </article>
  )
}
