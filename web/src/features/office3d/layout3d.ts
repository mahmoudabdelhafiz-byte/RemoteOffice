import type { Room, RoomType } from '../../api/types'
import type { Spot } from '../walk/route'

/**
 * The floor plan in metres for the 3D view. Rooms keep their grid positions from the floor plan:
 * each row of rooms has a hallway below it, doors sit in the middle of each room's bottom wall,
 * and corridors down the left and right edges link the hallways.
 * Axes: x to the right, z towards the viewer, y up.
 */

/** Size of one grid cell. */
export const CELL_W = 6
export const CELL_D = 5
/** Gap between rooms in the same row (room for both walls). */
export const COL_GAP = 0.3
/** Width of the hallway under each row. */
export const HALL = 2.4
/** Width of the opening in the wall for a door. */
export const DOOR_W = 1.1
export const WALL_H = 1.15
export const WALL_T = 0.12

export interface P2 {
  x: number
  z: number
}

export interface Box {
  x0: number
  x1: number
  z0: number
  z1: number
}

export interface Room3D {
  id: string
  type: RoomType
  name: string
  ownerUserId: string | null
  capacity: number
  box: Box
  /** Middle of the door opening, on the bottom wall. */
  door: P2
  /** Just inside the door. */
  doorIn: P2
  /** In the hallway in front of the door, where a knocker stands. */
  doorOut: P2
  /** Where a visitor stands inside a private office. */
  inside: P2
  /** The owner's chair (private offices). */
  desk: P2
  /** Chairs and sofa seats (meeting rooms and lounge), in the order people take them. */
  seats: P2[]
}

export interface Layout3D {
  rooms: Record<string, Room3D>
  bounds: Box
  leftCorridorX: number
  rightCorridorX: number
  /** Centre line of each hallway, top to bottom. */
  hallwayZs: number[]
}

export function insideBox(box: Box, p: P2, margin = 0): boolean {
  return p.x > box.x0 + margin && p.x < box.x1 - margin && p.z > box.z0 + margin && p.z < box.z1 - margin
}

export function roomBox(room: Pick<Room, 'x' | 'y' | 'width' | 'height'>): Box {
  const x0 = room.x * (CELL_W + COL_GAP)
  const z0 = room.y * (CELL_D + HALL)
  return {
    x0,
    x1: x0 + room.width * CELL_W + (room.width - 1) * COL_GAP,
    z0,
    z1: z0 + room.height * CELL_D + (room.height - 1) * HALL,
  }
}

export function buildLayout3d(rooms: Room[]): Layout3D {
  const result: Record<string, Room3D> = {}
  const bounds: Box = { x0: Infinity, x1: -Infinity, z0: Infinity, z1: -Infinity }

  for (const room of rooms) {
    const box = roomBox(room)
    const cx = (box.x0 + box.x1) / 2
    const w = box.x1 - box.x0
    const d = box.z1 - box.z0
    bounds.x0 = Math.min(bounds.x0, box.x0)
    bounds.x1 = Math.max(bounds.x1, box.x1)
    bounds.z0 = Math.min(bounds.z0, box.z0)
    bounds.z1 = Math.max(bounds.z1, box.z1)
    result[room.id] = {
      id: room.id,
      type: room.type,
      name: room.name,
      ownerUserId: room.ownerUserId,
      capacity: room.capacity,
      box,
      door: { x: cx, z: box.z1 },
      doorIn: { x: cx, z: box.z1 - 0.8 },
      doorOut: { x: cx, z: box.z1 + HALL / 2 },
      inside: { x: cx + Math.min(1.5, w / 4), z: box.z0 + d * 0.55 },
      desk: { x: cx, z: box.z0 + 1.25 },
      seats: room.type === 'Meeting' ? meetingSeats(box, room.capacity) : room.type === 'Lounge' ? loungeSeats(box, room.capacity) : [],
    }
  }
  if (rooms.length === 0) Object.assign(bounds, { x0: 0, x1: CELL_W, z0: 0, z1: CELL_D })

  const hallwayZs = [...new Set(Object.values(result).map((r) => r.doorOut.z))].sort((a, b) => a - b)
  return { rooms: result, bounds, leftCorridorX: bounds.x0 - HALL / 2, rightCorridorX: bounds.x1 + HALL / 2, hallwayZs }
}

/**
 * The conference table runs along the room, sized for the room's capacity; chairs sit evenly on both
 * long sides, and at the two ends when the sides are full.
 */
export function meetingTable(box: Box, capacity: number) {
  const cx = (box.x0 + box.x1) / 2
  const cz = (box.z0 + box.z1) / 2 - 0.2
  const room = Math.max(1.6, box.x1 - box.x0 - 2.6)
  const maxPerSide = Math.max(1, Math.floor(room / 0.85))
  const perSide = Math.max(1, Math.min(maxPerSide, Math.ceil(capacity / 2)))
  const length = Math.min(room, Math.max(1.6, perSide * 0.85 + 0.3))
  return { cx, cz, length, depth: 1.3, perSide, ends: capacity > perSide * 2 }
}

function meetingSeats(box: Box, capacity: number): P2[] {
  const t = meetingTable(box, capacity)
  const step = (t.length - 0.3) / t.perSide
  const seats: P2[] = []
  for (let i = 0; i < t.perSide; i++) {
    const x = t.cx - (t.length - 0.3) / 2 + step * (i + 0.5)
    seats.push({ x, z: t.cz - t.depth / 2 - 0.45 }, { x, z: t.cz + t.depth / 2 + 0.45 })
  }
  if (t.ends) seats.push({ x: t.cx - t.length / 2 - 0.5, z: t.cz }, { x: t.cx + t.length / 2 + 0.5, z: t.cz })
  return seats.slice(0, Math.max(capacity, 2))
}

/** Sofa seats in rows across the lounge, leaving the right-hand end for the coffee corner. */
export function loungeSofas(box: Box): { cx: number; z: number; seats: number }[] {
  const left = box.x0 + 0.9
  const right = box.x1 - 2.6
  const rows = [box.z0 + 1.3, box.z0 + 2.9].filter((z) => z < box.z1 - 1.4)
  const sofas: { cx: number; z: number; seats: number }[] = []
  for (const z of rows) {
    for (let x = left; x + 2.1 <= right; x += 2.7) sofas.push({ cx: x + 1.05, z, seats: 3 })
  }
  return sofas
}

function loungeSeats(box: Box, capacity: number): P2[] {
  const seats: P2[] = []
  for (const sofa of loungeSofas(box)) for (let i = 0; i < sofa.seats; i++) seats.push({ x: sofa.cx + (i - 1) * 0.68, z: sofa.z })
  return seats.slice(0, Math.max(2, Math.min(capacity, seats.length)))
}

export function spotPoint(layout: Layout3D, spot: Spot, seatIndex = 0): P2 | null {
  const room = layout.rooms[spot.roomId]
  if (!room) return null
  switch (spot.kind) {
    case 'home':
      return room.desk
    case 'door':
      return room.doorOut
    case 'inside': {
      // Seat 1 is the first visitor; more visitors stand beside them.
      const k = Math.max(0, seatIndex - 1)
      if (k === 0) return room.inside
      return { x: room.inside.x - (k % 4) * 0.75, z: room.inside.z + Math.floor(k / 4) * 0.8 }
    }
    case 'seat':
      return room.seats.length ? room.seats[seatIndex % room.seats.length]! : room.doorIn
  }
}

export function roomAt(layout: Layout3D, p: P2): Room3D | null {
  for (const r of Object.values(layout.rooms)) if (insideBox(r.box, p)) return r
  return null
}

/**
 * The points to walk through from one spot to another: out of the room through its door, along the
 * hallways (and a side corridor to change rows), and in through the other door.
 * `start` is where the person is now when a walk changes half-way.
 */
export function walkPath(layout: Layout3D, from: Spot, to: Spot, start?: P2, seatIndex = 0, fromSeatIndex = 0): P2[] {
  const origin = start ?? spotPoint(layout, from, fromSeatIndex)
  const target = layout.rooms[to.roomId]
  const dest = spotPoint(layout, to, seatIndex)
  if (!origin || !target || !dest) return []

  const here = roomAt(layout, origin)
  if (here && here.id === target.id && to.kind !== 'door') return dedupe([origin, dest])

  const points: P2[] = [origin]
  let hall = origin
  if (here) {
    points.push(here.doorIn, here.doorOut)
    hall = here.doorOut
  }
  points.push(...hallwayRoute(layout, hall, target.doorOut))
  if (to.kind !== 'door') points.push(target.doorIn, dest)
  return dedupe(points)
}

/** Straight along a hallway, or via the nearer side corridor to another row. */
function hallwayRoute(layout: Layout3D, a: P2, b: P2): P2[] {
  if (Math.abs(a.z - b.z) < 0.01) return [a, b]
  const viaLeft = Math.abs(a.x - layout.leftCorridorX) + Math.abs(b.x - layout.leftCorridorX)
  const viaRight = Math.abs(a.x - layout.rightCorridorX) + Math.abs(b.x - layout.rightCorridorX)
  const x = viaLeft <= viaRight ? layout.leftCorridorX : layout.rightCorridorX
  return [a, { x, z: a.z }, { x, z: b.z }, b]
}

export function pathLength(points: P2[]): number {
  let total = 0
  for (let i = 1; i < points.length; i++) total += Math.hypot(points[i]!.x - points[i - 1]!.x, points[i]!.z - points[i - 1]!.z)
  return total
}

/** Position a given distance along a path. */
export function pointAlong(points: P2[], distance: number): { p: P2; heading: number } {
  let left = distance
  for (let i = 1; i < points.length; i++) {
    const a = points[i - 1]!
    const b = points[i]!
    const seg = Math.hypot(b.x - a.x, b.z - a.z)
    const heading = Math.atan2(b.x - a.x, b.z - a.z)
    if (left <= seg || i === points.length - 1) {
      const t = seg ? Math.min(1, left / seg) : 1
      return { p: { x: a.x + (b.x - a.x) * t, z: a.z + (b.z - a.z) * t }, heading }
    }
    left -= seg
  }
  return { p: points[0] ?? { x: 0, z: 0 }, heading: 0 }
}

function dedupe(points: P2[]): P2[] {
  return points.filter((p, i) => i === 0 || Math.hypot(p.x - points[i - 1]!.x, p.z - points[i - 1]!.z) > 0.005)
}
