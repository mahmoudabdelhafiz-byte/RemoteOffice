/**
 * Where people stand and how they walk between rooms on the floor plan.
 * Rooms sit in rows with a hallway under each row; doors are in the middle of each room's bottom wall.
 * Corridors run down the left and right edges of the floor and connect the hallways.
 */

export interface Point {
  x: number
  y: number
}

export interface RoomGeometry {
  /** Just inside the door. */
  doorIn: Point
  /** In the hallway in front of the door, where a knocker stands. */
  doorOut: Point
  /** Somewhere to stand inside the room (used for visitors in a private office). */
  inside: Point
}

export interface FloorGeometry {
  rooms: Record<string, RoomGeometry>
  leftCorridorX: number
  rightCorridorX: number
  /** Centre line of each hallway (one under each row of rooms), top to bottom. */
  hallwayYs: number[]
}

export type SpotKind = 'home' | 'door' | 'inside' | 'seat'

/** Where a person is: in their own office (home), at someone's door, inside someone's office, or seated in a meeting room. */
export interface Spot {
  kind: SpotKind
  roomId: string
}

export const spotKey = (s: Spot) => `${s.kind}:${s.roomId}`

/** A person is drawn on the floor only when standing at a door or visiting an office; otherwise they're at their desk or a seat. */
export const isVisibleAtRest = (s: Spot) => s.kind === 'door' || s.kind === 'inside'

export function restPoint(geo: FloorGeometry, spot: Spot): Point | null {
  const room = geo.rooms[spot.roomId]
  if (!room) return null
  switch (spot.kind) {
    case 'door':
      return room.doorOut
    case 'inside':
      return room.inside
    default:
      return room.doorIn
  }
}

/** The points to walk through to get from one spot to another, along hallways and corridors. */
export function buildPath(geo: FloorGeometry, from: Spot, to: Spot, start?: Point): Point[] {
  const a = geo.rooms[from.roomId]
  const b = geo.rooms[to.roomId]
  if (!a || !b) return []

  const points: Point[] = []
  // Mid-walk changes start from where the person is now and head on via the room they were going to.
  if (start) points.push(start)
  else if (from.kind === 'inside') points.push(a.inside, a.doorIn)
  else if (from.kind !== 'door') points.push(a.doorIn)

  // Out into the hallway, then along hallways and corridors to the other door.
  points.push(a.doorOut)
  points.push(...hallwayRoute(geo, a.doorOut, b.doorOut))

  if (to.kind !== 'door') points.push(b.doorIn)
  if (to.kind === 'inside') points.push(b.inside)
  return dedupe(points)
}

/** From one hallway point to another: straight along a hallway, or via the nearer side corridor. */
export function hallwayRoute(geo: FloorGeometry, a: Point, b: Point): Point[] {
  if (Math.abs(a.y - b.y) < 2) return [a, b]
  const viaLeft = Math.abs(a.x - geo.leftCorridorX) + Math.abs(b.x - geo.leftCorridorX)
  const viaRight = Math.abs(a.x - geo.rightCorridorX) + Math.abs(b.x - geo.rightCorridorX)
  const x = viaLeft <= viaRight ? geo.leftCorridorX : geo.rightCorridorX
  return [a, { x, y: a.y }, { x, y: b.y }, b]
}

export function pathLength(points: Point[]): number {
  let total = 0
  for (let i = 1; i < points.length; i++) total += Math.hypot(points[i]!.x - points[i - 1]!.x, points[i]!.y - points[i - 1]!.y)
  return total
}

function dedupe(points: Point[]): Point[] {
  return points.filter((p, i) => i === 0 || Math.hypot(p.x - points[i - 1]!.x, p.y - points[i - 1]!.y) > 0.5)
}
