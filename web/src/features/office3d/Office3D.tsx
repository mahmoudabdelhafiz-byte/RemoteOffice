import { useEffect, useMemo, useRef, useState } from 'react'
import type { PresenceStatus, Room } from '../../api/types'
import { useOffice } from '../../realtime/OfficeContext'
import { DOOR_ANGLE, isNight } from '../presence/status'
import { desiredSpots, seatIndexes } from '../walk/spots'
import { OfficeEngine, type DoorInput, type PersonInput } from './engine'
import { buildLayout3d } from './layout3d'

/** 1 for the first visitor in an office, 2 for the next, and so on (the owner doesn't count). */
function visitorNumber(roomId: string, inside: string[], userId: string, rooms: Room[]) {
  const owner = rooms.find((r) => r.id === roomId)?.ownerUserId
  const visitors = inside.filter((id) => id !== owner)
  return Math.max(0, visitors.indexOf(userId)) + 1
}

/** Door status colours; they stay the same everywhere so they always mean the same thing. */
const STATUS_COLOR: Record<PresenceStatus, string> = {
  Available: '#2a8a6a',
  Away: '#c08419',
  Focus: '#b8433b',
  InMeeting: '#4a58c9',
  Offline: '#8b949b',
}

interface Props {
  onKnock: (userId: string) => void
  onDecorate: (room: Room) => void
  onChat: (userId: string) => void
}

/**
 * The office in 3D. It shows the same live office as the floor plan: doors open and close with
 * people's status, knockers walk to doors along the hallways, and people sit in meeting rooms.
 * Click an office to knock, a shared room to walk in, or your own office to decorate it.
 */
export default function Office3D({ onKnock, onDecorate, onChat }: Props) {
  const office = useOffice()
  const canvasRef = useRef<HTMLCanvasElement | null>(null)
  const wrapRef = useRef<HTMLDivElement | null>(null)
  const engineRef = useRef<OfficeEngine | null>(null)
  const ready = useRef(false)
  const [failed, setFailed] = useState(false)
  const [engineOn, setEngineOn] = useState(false)
  const [hover, setHover] = useState<{ x: number; y: number; text: string } | null>(null)

  const rooms = office.office?.rooms
  const layout = useMemo(() => buildLayout3d(rooms ?? []), [rooms])

  // Start the renderer once.
  useEffect(() => {
    const canvas = canvasRef.current
    const wrap = wrapRef.current
    if (!canvas || !wrap) return
    let engine: OfficeEngine
    try {
      engine = new OfficeEngine(canvas)
    } catch {
      setFailed(true)
      return
    }
    engineRef.current = engine
    setEngineOn(true)
    const ro = new ResizeObserver(() => engine.resize(wrap.clientWidth, wrap.clientHeight))
    ro.observe(wrap)
    engine.resize(wrap.clientWidth, wrap.clientHeight)
    if (import.meta.env.DEV) {
      ;(window as unknown as { __office3d?: unknown }).__office3d = {
        info: () => engine.info(),
        screenOf: (roomId: string) => engine.screenOf(roomId),
        look: (...v: [number, number, number, number, number, number]) => engine.look(...v),
        renders: () => engine.renderCount,
      }
    }
    return () => {
      ro.disconnect()
      engine.dispose()
      engineRef.current = null
      ready.current = false
      if (import.meta.env.DEV) delete (window as unknown as { __office3d?: unknown }).__office3d
    }
  }, [])

  // Rooms, decoration and company look.
  const branding = office.office?.branding
  const members = office.office?.members
  useEffect(() => {
    const engine = engineRef.current
    if (!engine || !rooms || !branding) return
    const byId = new Map((members ?? []).map((m) => [m.id, m]))
    engine.setWorld({ layout, rooms, branding, nightFor: (r) => isNight(r.ownerUserId ? byId.get(r.ownerUserId) : undefined) })
  }, [engineOn, layout, rooms, branding, members])

  // Day or night where you are; checked every minute.
  useEffect(() => {
    const engine = engineRef.current
    if (!engine) return
    const tick = () => {
      const night = isNight(office.me)
      if (engine.isNight() !== night) engine.setNight(night)
    }
    tick()
    const id = window.setInterval(tick, 60_000)
    return () => window.clearInterval(id)
  }, [engineOn, office.me])

  // Doors: how far they're open shows the owner's status.
  useEffect(() => {
    const engine = engineRef.current
    if (!engine || !rooms) return
    const doors: Record<string, DoorInput> = {}
    for (const r of rooms) {
      const status: PresenceStatus = r.type === 'Private'
        ? (r.ownerUserId ? office.statusOf(r.ownerUserId) : 'Offline')
        : r.doorClosed ? 'Focus' : 'Available'
      doors[r.id] = { angle: DOOR_ANGLE[status], color: STATUS_COLOR[status] }
    }
    engine.setDoors(doors)
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [engineOn, layout, rooms, office.presence])

  // People: where they are, from live presence, knocks and who is in which room.
  const spots = useMemo(
    () => desiredSpots({ rooms: rooms ?? [], members: members ?? [], floorKnocks: office.floorKnocks, occupancy: office.occupancy }),
    [rooms, members, office.floorKnocks, office.occupancy],
  )
  useEffect(() => {
    const engine = engineRef.current
    if (!engine || !rooms) return
    const seats = seatIndexes(office.occupancy)
    const knockBy = new Map(Object.values(office.floorKnocks).map((k) => [k.fromUserId, k]))
    const list: PersonInput[] = []
    const homeOf = new Map(rooms.filter((r) => r.type === 'Private' && r.ownerUserId).map((r) => [r.ownerUserId!, r.id]))
    for (const [userId, desired] of Object.entries(spots)) {
      // The owner of an office stays at their desk when someone comes in.
      const spot = desired.kind === 'inside' && homeOf.get(userId) === desired.roomId ? { kind: 'home' as const, roomId: desired.roomId } : desired
      const member = office.member(userId)
      if (!member) continue
      const status = office.statusOf(userId)
      const knock = spot.kind === 'door' ? knockBy.get(userId) : undefined
      list.push({
        id: userId,
        name: member.isAgent ? `${member.displayName} · AI` : member.displayName,
        statusColor: STATUS_COLOR[status],
        spot,
        seat: spot.kind === 'seat' ? seats[userId] ?? 0 : spot.kind === 'inside' ? visitorNumber(spot.roomId, office.occupancy[spot.roomId] ?? [], userId, rooms) : 0,
        visible: status !== 'Offline' || spot.kind !== 'home',
        bubble: knock ? (knock.queued || knock.status === 'Snoozed' ? 'Waiting' : 'Knock knock') : null,
      })
    }
    engine.setPeople(list, ready.current)
    if (office.connected) ready.current = true
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [engineOn, layout, spots, office.presence, office.connected])

  /** What clicking a room does, in words for the hover hint. */
  function actionFor(roomId: string): { text: string; run?: () => void } | null {
    const room = rooms?.find((r) => r.id === roomId)
    if (!room) return null
    if (room.type !== 'Private') {
      if ((office.occupancy[room.id] ?? []).includes(office.me.id)) return { text: `You're in ${room.name}` }
      return { text: `Walk in to ${room.name}`, run: () => office.enterRoom(room.id) }
    }
    const owner = room.ownerUserId ? office.member(room.ownerUserId) : undefined
    if (!owner) return { text: 'Empty office' }
    if (owner.id === office.me.id) return { text: 'Decorate your office', run: () => onDecorate(room) }
    const first = owner.displayName.split(' ')[0]
    if (owner.isAgent) return { text: `Chat with ${first} (AI colleague)`, run: () => onChat(owner.id) }
    if (office.outgoing?.toUserId === owner.id) return { text: `Knocking on ${first}'s door…` }
    if (office.statusOf(owner.id) === 'Offline') return { text: `${first} is offline` }
    return { text: `Knock on ${first}'s door`, run: () => onKnock(owner.id) }
  }

  // Click (not drag) to act; hover shows what a click will do.
  const down = useRef<{ x: number; y: number } | null>(null)
  const onPointerDown = (e: React.PointerEvent) => (down.current = { x: e.clientX, y: e.clientY })
  const onPointerUp = (e: React.PointerEvent) => {
    const start = down.current
    down.current = null
    if (!start || Math.hypot(e.clientX - start.x, e.clientY - start.y) > 6) return
    const roomId = engineRef.current?.pick(e.clientX, e.clientY)
    if (roomId) actionFor(roomId)?.run?.()
  }
  const onPointerMove = (e: React.PointerEvent) => {
    if (e.buttons || e.pointerType === 'touch') return setHover(null)
    const roomId = engineRef.current?.pick(e.clientX, e.clientY)
    const action = roomId ? actionFor(roomId) : null
    const rect = wrapRef.current!.getBoundingClientRect()
    setHover(action ? { x: e.clientX - rect.left, y: e.clientY - rect.top, text: action.text } : null)
    canvasRef.current!.style.cursor = action?.run ? 'pointer' : 'grab'
  }

  return (
    <section ref={wrapRef} className="office3d" aria-label={`${office.office?.name ?? 'Office'} in 3D`}>
      <canvas
        ref={canvasRef}
        className="office3d-canvas"
        onPointerDown={onPointerDown}
        onPointerUp={onPointerUp}
        onPointerMove={onPointerMove}
        onPointerLeave={() => setHover(null)}
      />
      {failed ? (
        <p className="office3d-failed">The 3D view needs WebGL, which is turned off in this browser. The floor plan still shows everything.</p>
      ) : (
        <>
          <div className="office3d-tools">
            <button className="btn btn-quiet" onClick={() => engineRef.current?.resetView()}>Reset view</button>
          </div>
          <p className="office3d-hint">Drag to turn · right-drag or two fingers to move · scroll or pinch to zoom · click an office to knock</p>
        </>
      )}
      {hover && <span className="office3d-tip" style={{ left: hover.x + 14, top: hover.y + 10 }}>{hover.text}</span>}
    </section>
  )
}
