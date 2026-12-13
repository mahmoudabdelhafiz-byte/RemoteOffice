import { useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react'
import type { DoorKnock, Member, Room } from '../../api/types'
import { useOffice } from '../../realtime/OfficeContext'
import { initials } from '../presence/status'
import {
  buildPath, isVisibleAtRest, pathLength, restPoint, spotKey,
  type FloorGeometry, type Point, type RoomGeometry, type Spot,
} from './route'

const SPEED = 260 // px per second
const HALLWAY = 64 // must match the row gap in styles.css

/** Measures rooms in the floor element: doors, hallway points and corridors. */
function useFloorGeometry(floor: HTMLElement | null, rooms: Room[] | undefined): FloorGeometry | null {
  const [geo, setGeo] = useState<FloorGeometry | null>(null)

  useLayoutEffect(() => {
    if (!floor || !rooms) return
    const measure = () => {
      const origin = floor.getBoundingClientRect()
      const ox = origin.left - floor.scrollLeft
      const oy = origin.top - floor.scrollTop
      const result: Record<string, RoomGeometry> = {}
      let minX = Infinity
      let maxX = -Infinity
      floor.querySelectorAll<HTMLElement>('[data-room-id]').forEach((el) => {
        const r = el.getBoundingClientRect()
        const left = r.left - ox
        const top = r.top - oy
        const cx = left + r.width / 2
        const bottom = top + r.height
        minX = Math.min(minX, left)
        maxX = Math.max(maxX, left + r.width)
        result[el.dataset.roomId!] = {
          doorIn: { x: cx, y: bottom - 22 },
          doorOut: { x: cx, y: bottom + HALLWAY / 2 },
          inside: { x: cx + Math.min(70, r.width / 4), y: top + r.height * 0.52 },
        }
      })
      const hallwayYs = [...new Set(Object.values(result).map((g) => Math.round(g.doorOut.y)))].sort((a, b) => a - b)
      setGeo({ rooms: result, leftCorridorX: minX - 18, rightCorridorX: maxX + 18, hallwayYs })
    }
    measure()
    const ro = new ResizeObserver(measure)
    ro.observe(floor)
    return () => ro.disconnect()
  }, [floor, rooms])

  return geo
}

/** Where each person should be right now, from presence data: in a room, at a door, or at home. */
function useDesiredSpots(): Record<string, Spot> {
  const office = useOffice()
  return useMemo(() => {
    const rooms = office.office?.rooms ?? []
    const homeOf = new Map(rooms.filter((r) => r.type === 'Private' && r.ownerUserId).map((r) => [r.ownerUserId!, r.id]))
    const roomById = new Map(rooms.map((r) => [r.id, r]))
    const result: Record<string, Spot> = {}

    for (const member of office.office?.members ?? []) {
      const home = homeOf.get(member.id)
      if (!home) continue
      result[member.id] = { kind: 'home', roomId: home }
    }
    for (const knock of Object.values(office.floorKnocks)) {
      const door = homeOf.get(knock.toUserId)
      if (door && result[knock.fromUserId]) result[knock.fromUserId] = { kind: 'door', roomId: door }
    }
    // Being in a room wins over standing at a door: an accepted knock moves the person inside.
    for (const [roomId, userIds] of Object.entries(office.occupancy)) {
      const room = roomById.get(roomId)
      if (!room) continue
      for (const userId of userIds) {
        if (!result[userId]) continue
        result[userId] = { kind: room.type === 'Private' ? 'inside' : 'seat', roomId }
      }
    }
    return result
  }, [office.office, office.floorKnocks, office.occupancy])
}

interface WalkerState {
  spot: Spot
  /** Points to walk through, or null when standing still. */
  path: Point[] | null
  /** Bumped for every new walk so the animation restarts. */
  walk: number
}

/**
 * People walking between rooms. When someone knocks, everyone sees them leave their office, walk along the
 * hallway, and knock at the door; if they're let in they step inside, otherwise they walk back.
 */
export function WalkLayer({ floor }: { floor: HTMLElement | null }) {
  const office = useOffice()
  const geo = useFloorGeometry(floor, office.office?.rooms)
  const desired = useDesiredSpots()
  const [walkers, setWalkers] = useState<Record<string, WalkerState>>({})
  const elements = useRef(new Map<string, HTMLDivElement>())
  const ready = useRef(false)

  useEffect(() => {
    if (!geo) return
    // Until the first live state arrives, place people without walking them around.
    const animate = ready.current
    setWalkers((prev) => {
      const next: Record<string, WalkerState> = {}
      for (const [userId, want] of Object.entries(desired)) {
        const current = prev[userId]
        if (!current || !animate) {
          next[userId] = { spot: want, path: null, walk: current?.walk ?? 0 }
        } else if (spotKey(current.spot) === spotKey(want)) {
          next[userId] = current
        } else {
          const el = elements.current.get(userId)
          const midWalk = current.path && el ? currentPosition(el) : undefined
          next[userId] = { spot: want, path: buildPath(geo, current.spot, want, midWalk ?? undefined), walk: current.walk + 1 }
        }
      }
      return next
    })
    if (office.connected) ready.current = true
  }, [desired, geo, office.connected])

  if (!geo) return null

  const knockBy = new Map<string, DoorKnock>(Object.values(office.floorKnocks).map((k) => [k.fromUserId, k]))

  return (
    <div className="walk-layer" aria-hidden="true">
      <Hallways geo={geo} />
      {Object.entries(walkers).map(([userId, w]) => {
        const member = office.member(userId)
        if (!member) return null
        return (
          <Walker
            key={userId}
            member={member}
            state={w}
            rest={restPoint(geo, w.spot)}
            knock={w.spot.kind === 'door' ? knockBy.get(userId) : undefined}
            register={(el) => (el ? elements.current.set(userId, el) : elements.current.delete(userId))}
            onArrived={() =>
              setWalkers((prev) => (prev[userId]?.walk === w.walk ? { ...prev, [userId]: { ...prev[userId]!, path: null } } : prev))
            }
          />
        )
      })}
    </div>
  )
}

function Walker({ member, state, rest, knock, register, onArrived }: {
  member: Member
  state: WalkerState
  rest: Point | null
  knock: DoorKnock | undefined
  register: (el: HTMLDivElement | null) => void
  onArrived: () => void
}) {
  const ref = useRef<HTMLDivElement | null>(null)
  const walking = !!state.path && state.path.length > 1

  useLayoutEffect(() => {
    const el = ref.current
    const path = state.path
    if (!el || !path || path.length < 2) return
    const reduce = window.matchMedia('(prefers-reduced-motion: reduce)').matches
    const length = pathLength(path)
    const duration = reduce ? 1 : Math.min(4500, Math.max(500, (length / SPEED) * 1000))

    let travelled = 0
    const frames = path.map((p, i) => {
      if (i > 0) travelled += Math.hypot(p.x - path[i - 1]!.x, p.y - path[i - 1]!.y)
      return { transform: translate(p), offset: length ? travelled / length : 1 }
    })
    const animation = el.animate(frames, { duration, easing: 'linear', fill: 'forwards' })
    animation.onfinish = () => {
      animation.commitStyles?.()
      animation.cancel()
      onArrived()
    }
    return () => animation.cancel()
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [state.walk])

  if (!rest) return null
  const visible = walking || isVisibleAtRest(state.spot)
  const waiting = knock && (knock.queued || knock.status === 'Snoozed')
  const knocking = knock && !waiting && !walking

  return (
    <div
      ref={(el) => {
        ref.current = el
        register(el)
      }}
      className={`walker${walking ? ' is-walking' : ''}${visible ? '' : ' is-hidden'}${knocking ? ' is-knocking' : ''}`}
      style={walking ? undefined : { transform: translate(rest) }}
      title={member.displayName}
    >
      <span className="walker-shadow" />
      <span className="walker-feet"><i /><i /></span>
      <span className="walker-head">{member.avatarUrl ? <img src={member.avatarUrl} alt="" /> : initials(member.displayName)}</span>
      {knocking && <span className="walker-bubble">Knock knock</span>}
      {waiting && !walking && <span className="walker-bubble is-waiting">Waiting</span>}
    </div>
  )
}

/** Hallway floor under each row and the two side corridors that link them, drawn beneath the rooms. */
function Hallways({ geo }: { geo: FloorGeometry }) {
  if (geo.hallwayYs.length === 0) return null
  const left = geo.leftCorridorX - 16
  const width = geo.rightCorridorX + 16 - left
  const top = geo.hallwayYs[0]! - HALLWAY / 2
  const bottom = geo.hallwayYs.at(-1)! + HALLWAY / 2
  return (
    <>
      {geo.hallwayYs.map((y) => (
        <span key={y} className="hallway" style={{ left, top: y - HALLWAY / 2, width, height: HALLWAY }} />
      ))}
      <span className="hallway corridor" style={{ left, top, width: 32, height: bottom - top }} />
      <span className="hallway corridor" style={{ left: geo.rightCorridorX - 16, top, width: 32, height: bottom - top }} />
    </>
  )
}

const translate = (p: Point) => `translate(${Math.round(p.x)}px, ${Math.round(p.y)}px)`

function currentPosition(el: HTMLElement): Point | null {
  const t = getComputedStyle(el).transform
  if (!t || t === 'none') return null
  const m = new DOMMatrixReadOnly(t)
  return { x: m.m41, y: m.m42 }
}
