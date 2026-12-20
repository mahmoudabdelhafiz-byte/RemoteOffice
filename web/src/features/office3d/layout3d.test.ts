import { describe, expect, it } from 'vitest'
import type { Room, RoomType } from '../../api/types'
import type { Spot } from '../walk/route'
import { buildLayout3d, DOOR_W, HALL, insideBox, spotPoint, walkPath, type Layout3D, type P2 } from './layout3d'

function room(id: string, type: RoomType, x: number, y: number, width = 1, height = 1, capacity = 6, owner: string | null = null): Room {
  return {
    id, type, name: id, ownerUserId: owner, capacity, x, y, width, height, doorClosed: false, decorVersion: 0,
    theme: { wallColor: '#f2efe8', wallpaper: null, floorType: 'wood' }, decor: [],
  }
}

/** The demo floor: six offices on a 4-column grid, two meeting rooms and a lounge. */
const demo: Room[] = [
  ...['sara', 'omar', 'lina', 'youssef', 'nour', 'karim'].map((u, i) => room(`office-${u}`, 'Private', i % 4, Math.floor(i / 4), 1, 1, 6, u)),
  room('meeting-a', 'Meeting', 2, 1, 2, 1, 12),
  room('meeting-b', 'Meeting', 0, 2, 2, 1, 8),
  room('lounge', 'Lounge', 2, 2, 2, 1, 50),
]

const layout = buildLayout3d(demo)

const overlaps = (a: Layout3D['rooms'][string]['box'], b: Layout3D['rooms'][string]['box']) =>
  a.x0 < b.x1 && b.x0 < a.x1 && a.z0 < b.z1 && b.z0 < a.z1

/** Every 5 cm along a path. */
function sample(path: P2[]): P2[] {
  const out: P2[] = []
  for (let i = 1; i < path.length; i++) {
    const a = path[i - 1]!
    const b = path[i]!
    const n = Math.max(1, Math.ceil(Math.hypot(b.x - a.x, b.z - a.z) / 0.05))
    for (let k = 0; k <= n; k++) out.push({ x: a.x + ((b.x - a.x) * k) / n, z: a.z + ((b.z - a.z) * k) / n })
  }
  return out
}

/** Which room a point is in (or null for the hallway). */
function where(p: P2): string | null {
  for (const r of Object.values(layout.rooms)) if (insideBox(r.box, p)) return r.id
  return null
}

/** Walking into or out of a room only happens through its door. */
function expectNoWallCrossing(path: P2[]) {
  const points = sample(path)
  for (let i = 1; i < points.length; i++) {
    const a = where(points[i - 1]!)
    const b = where(points[i]!)
    if (a === b) continue
    // One side must be the hallway: rooms never touch each other directly.
    expect(a === null || b === null, `walked straight from ${a} into ${b}`).toBe(true)
    const r = layout.rooms[(a ?? b)!]!
    const p = points[i]!
    expect(Math.abs(p.x - r.door.x), `crossed ${r.id}'s wall away from its door at x=${p.x.toFixed(2)}`).toBeLessThanOrEqual(DOOR_W / 2)
    expect(Math.abs(p.z - r.box.z1), `crossed ${r.id} through a side or back wall`).toBeLessThan(0.2)
  }
}

describe('3D floor layout', () => {
  it('lays out every room with a hallway between rows and no overlaps', () => {
    expect(Object.keys(layout.rooms)).toHaveLength(demo.length)
    const boxes = Object.values(layout.rooms).map((r) => r.box)
    for (let i = 0; i < boxes.length; i++) for (let j = i + 1; j < boxes.length; j++) expect(overlaps(boxes[i]!, boxes[j]!)).toBe(false)

    const row0 = layout.rooms['office-sara']!.box
    const row1 = layout.rooms['office-nour']!.box
    expect(row1.z0 - row0.z1).toBeCloseTo(HALL)
  })

  it('wide rooms span their grid cells', () => {
    const a = layout.rooms['meeting-a']!.box
    const single = layout.rooms['office-lina']!.box
    expect(a.x1 - a.x0).toBeGreaterThan((single.x1 - single.x0) * 1.9)
  })

  it('puts each door in the middle of the bottom wall, opening onto the hallway', () => {
    for (const r of Object.values(layout.rooms)) {
      expect(r.door.x).toBeCloseTo((r.box.x0 + r.box.x1) / 2)
      expect(r.door.z).toBeCloseTo(r.box.z1)
      expect(insideBox(r.box, r.doorIn)).toBe(true)
      expect(where(r.doorOut)).toBeNull()
    }
  })

  it('gives private offices a desk seat and shared rooms enough separate seats', () => {
    const office = layout.rooms['office-sara']!
    expect(insideBox(office.box, office.desk, 0.4)).toBe(true)

    for (const id of ['meeting-a', 'meeting-b', 'lounge']) {
      const r = layout.rooms[id]!
      expect(r.seats.length).toBeGreaterThanOrEqual(Math.min(r.capacity, 8))
      for (const s of r.seats) expect(insideBox(r.box, s, 0.3), `${id} seat inside the room`).toBe(true)
      for (let i = 0; i < r.seats.length; i++)
        for (let j = i + 1; j < r.seats.length; j++)
          expect(Math.hypot(r.seats[i]!.x - r.seats[j]!.x, r.seats[i]!.z - r.seats[j]!.z)).toBeGreaterThan(0.55)
    }
  })

  it('places people by where they are: at their desk, at a door, inside, or seated', () => {
    const omar = layout.rooms['office-omar']!
    expect(spotPoint(layout, { kind: 'home', roomId: 'office-omar' })).toEqual(omar.desk)
    expect(spotPoint(layout, { kind: 'door', roomId: 'office-omar' })).toEqual(omar.doorOut)
    expect(spotPoint(layout, { kind: 'inside', roomId: 'office-omar' })).toEqual(omar.inside)
    expect(spotPoint(layout, { kind: 'seat', roomId: 'lounge' }, 3)).toEqual(layout.rooms.lounge!.seats[3])
    expect(spotPoint(layout, { kind: 'home', roomId: 'missing' })).toBeNull()
  })

  it('stands several visitors in an office side by side, not on top of each other', () => {
    const first = spotPoint(layout, { kind: 'inside', roomId: 'office-omar' }, 1)!
    const second = spotPoint(layout, { kind: 'inside', roomId: 'office-omar' }, 2)!
    expect(first).toEqual(layout.rooms['office-omar']!.inside)
    expect(Math.hypot(first.x - second.x, first.z - second.z)).toBeGreaterThan(0.55)
    expect(insideBox(layout.rooms['office-omar']!.box, second, 0.3)).toBe(true)
  })
})

describe('walking in 3D', () => {
  const trips: [string, Spot, Spot][] = [
    ['to a neighbour’s door', { kind: 'home', roomId: 'office-sara' }, { kind: 'door', roomId: 'office-omar' }],
    ['to a door in the next row', { kind: 'home', roomId: 'office-sara' }, { kind: 'door', roomId: 'office-nour' }],
    ['from a door into the office', { kind: 'door', roomId: 'office-nour' }, { kind: 'inside', roomId: 'office-nour' }],
    ['from an office to a meeting seat two rows down', { kind: 'home', roomId: 'office-youssef' }, { kind: 'seat', roomId: 'meeting-b' }],
    ['from the lounge back home', { kind: 'seat', roomId: 'lounge' }, { kind: 'home', roomId: 'office-sara' }],
  ]

  it.each(trips)('walks %s through doors and hallways, never through walls', (_name, from, to) => {
    const path = walkPath(layout, from, to)
    expect(path.length).toBeGreaterThan(1)
    expect(path[0]).toEqual(spotPoint(layout, from))
    expect(path.at(-1)).toEqual(spotPoint(layout, to))
    expectNoWallCrossing(path)
  })

  it('starts a changed walk from where the person is now', () => {
    const start = { x: layout.rooms['office-omar']!.doorOut.x - 1, z: layout.rooms['office-omar']!.doorOut.z }
    const path = walkPath(layout, { kind: 'home', roomId: 'office-sara' }, { kind: 'home', roomId: 'office-sara' }, start)
    expect(path[0]).toEqual(start)
    expect(path.at(-1)).toEqual(layout.rooms['office-sara']!.desk)
    expectNoWallCrossing(path)
  })

  it('goes to the given seat in a shared room', () => {
    const path = walkPath(layout, { kind: 'home', roomId: 'office-sara' }, { kind: 'seat', roomId: 'meeting-a' }, undefined, 5)
    expect(path.at(-1)).toEqual(layout.rooms['meeting-a']!.seats[5])
  })
})
