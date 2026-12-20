import * as THREE from 'three'
import type { Branding, DecorPlacement, Room } from '../../api/types'
import { DOOR_W, HALL, WALL_H, WALL_T, loungeSofas, meetingTable, type Layout3D, type P2, type Room3D } from './layout3d'
import * as tex from './textures'

/** Floor colours, matching the floor plan's room scenes. */
const FLOORS: Record<string, string> = { wood: '#d9bf98', carpet: '#9aa79a', tiles: '#e4e2db', concrete: '#bfc2c0' }

/** Colour names used by decoration variants. */
const COLORS: Record<string, string> = {
  terracotta: '#c46a43', white: '#efeeea', charcoal: '#3a3f44', sage: '#9db39a', oak: '#c49a6c', walnut: '#7a5236',
  black: '#2b2b2b', grey: '#8e959b', navy: '#2f4366', olive: '#6f7a45', rust: '#a4532e', sand: '#d9c7a3', green: '#5f8a5b',
  brass: '#b8964f', gold: '#c9a227', silver: '#c0c5c9', bronze: '#a0673a', brown: '#7a5a3e', blue: '#4c6fa8', red: '#c0413a',
  yellow: '#e0b93a', purple: '#7b5aa6', wood: '#b48a5c',
}
const color = (variant: string | null | undefined, fallback: string) => (variant && COLORS[variant]) || fallback

export interface DoorRig {
  pivot: THREE.Object3D
  lamp: THREE.MeshStandardMaterial
  strip: THREE.MeshBasicMaterial
  angle: number
  target: number
}

export interface World {
  group: THREE.Group
  /** Room floors, for clicking. */
  floors: THREE.Mesh[]
  doors: Map<string, DoorRig>
  dispose(): void
}

export interface WorldInput {
  layout: Layout3D
  rooms: Room[]
  branding: Branding
  /** Whether it's night where a room's owner is (for window views). */
  nightFor: (room: Room) => boolean
}

/** Builds everything that doesn't move: floor, rooms, walls, doors, furniture and decoration. */
export function buildWorld({ layout, rooms, branding, nightFor }: WorldInput): World {
  const group = new THREE.Group()
  const floors: THREE.Mesh[] = []
  const doors = new Map<string, DoorRig>()
  const mats = new Map<string, THREE.MeshStandardMaterial>()

  const mat = (hex: string, opts: { rough?: number; emissive?: string } = {}) => {
    const key = `${hex}|${opts.rough ?? 0.85}|${opts.emissive ?? ''}`
    let m = mats.get(key)
    if (!m) {
      m = new THREE.MeshStandardMaterial({ color: hex, roughness: opts.rough ?? 0.85, emissive: opts.emissive ?? '#000000', emissiveIntensity: opts.emissive ? 0.6 : 0 })
      mats.set(key, m)
    }
    return m
  }
  const texMat = (t: THREE.Texture, emissive = false) =>
    emissive ? new THREE.MeshBasicMaterial({ map: t }) : new THREE.MeshStandardMaterial({ map: t, roughness: 0.9 })

  /** A box resting at (x, y0, z), y0 = bottom. */
  const box = (parent: THREE.Object3D, w: number, h: number, d: number, m: THREE.Material, x = 0, y0 = 0, z = 0, shadow = true) => {
    const mesh = new THREE.Mesh(new THREE.BoxGeometry(w, h, d), m)
    mesh.position.set(x, y0 + h / 2, z)
    mesh.castShadow = shadow
    mesh.receiveShadow = true
    parent.add(mesh)
    return mesh
  }
  const cyl = (parent: THREE.Object3D, rTop: number, rBottom: number, h: number, m: THREE.Material, x = 0, y0 = 0, z = 0) => {
    const mesh = new THREE.Mesh(new THREE.CylinderGeometry(rTop, rBottom, h, 18), m)
    mesh.position.set(x, y0 + h / 2, z)
    mesh.castShadow = true
    parent.add(mesh)
    return mesh
  }
  const ball = (parent: THREE.Object3D, r: number, m: THREE.Material, x: number, y: number, z: number, sy = 1) => {
    const mesh = new THREE.Mesh(new THREE.IcosahedronGeometry(r, 1), m)
    mesh.position.set(x, y, z)
    mesh.scale.y = sy
    mesh.castShadow = true
    parent.add(mesh)
    return mesh
  }
  /** A flat plane lying on the floor. */
  const flat = (parent: THREE.Object3D, w: number, d: number, m: THREE.Material, x: number, z: number, y = 0.012) => {
    const mesh = new THREE.Mesh(new THREE.PlaneGeometry(w, d), m)
    mesh.rotation.x = -Math.PI / 2
    mesh.position.set(x, y, z)
    mesh.receiveShadow = true
    parent.add(mesh)
    return mesh
  }
  /** An upright plane facing +z. */
  const panel = (parent: THREE.Object3D, w: number, h: number, m: THREE.Material, x: number, y: number, z: number) => {
    const mesh = new THREE.Mesh(new THREE.PlaneGeometry(w, h), m)
    mesh.position.set(x, y, z)
    parent.add(mesh)
    return mesh
  }

  // ---------- ground, hallways, corridors ----------
  const { bounds } = layout
  const margin = 6
  const ground = flat(group, bounds.x1 - bounds.x0 + margin * 2 + HALL * 2, bounds.z1 - bounds.z0 + margin * 2 + HALL * 2,
    mat(branding.backgroundColor, { rough: 1 }), (bounds.x0 + bounds.x1) / 2, (bounds.z0 + bounds.z1) / 2, 0)
  ground.receiveShadow = true
  const hallMat = mat(mixHex(branding.backgroundColor, branding.wallColor, 0.1), { rough: 1 })
  const hallLeft = layout.leftCorridorX - HALL / 2
  const hallRight = layout.rightCorridorX + HALL / 2
  for (const z of layout.hallwayZs) flat(group, hallRight - hallLeft, HALL, hallMat, (hallLeft + hallRight) / 2, z, 0.004)
  if (layout.hallwayZs.length) {
    const top = bounds.z0
    const bottom = layout.hallwayZs.at(-1)! + HALL / 2
    for (const x of [layout.leftCorridorX, layout.rightCorridorX]) flat(group, HALL, bottom - top, hallMat, x, (top + bottom) / 2, 0.004)
  }

  // ---------- company sign at the top of the floor ----------
  {
    const w = Math.min(9, Math.max(4, (bounds.x1 - bounds.x0) * 0.55))
    const h = w * (192 / 1024)
    const cx = (bounds.x0 + bounds.x1) / 2
    const z = bounds.z0 - 1.4
    const sign = panel(group, w, h, texMat(tex.companySign(branding.companyName, branding.officeName, branding.logoUrl, branding.primaryColor, inkOn(branding.primaryColor)), true), cx, 0.55 + h / 2, z)
    sign.name = 'company-sign'
    box(group, w + 0.1, h + 0.1, 0.08, mat(branding.wallColor), cx, 0.5, z - 0.06)
    for (const dx of [-w / 3, w / 3]) box(group, 0.08, 0.55, 0.08, mat(branding.wallColor), cx + dx, 0, z - 0.06)
  }

  // ---------- rooms ----------
  const byId = new Map(rooms.map((r) => [r.id, r]))
  for (const r3 of Object.values(layout.rooms)) {
    const room = byId.get(r3.id)
    if (!room) continue
    const roomGroup = new THREE.Group()
    roomGroup.name = `room:${room.id}`
    group.add(roomGroup)
    const { box: b } = r3
    const cx = (b.x0 + b.x1) / 2
    const cz = (b.z0 + b.z1) / 2
    const w = b.x1 - b.x0
    const d = b.z1 - b.z0
    const wallColor = room.type === 'Private' ? room.theme.wallColor : room.type === 'Meeting' ? '#e4eaef' : '#efe6da'
    const floorHex = room.type === 'Private' ? FLOORS[room.theme.floorType] ?? FLOORS.wood! : room.type === 'Meeting' ? '#c9ced2' : '#cdb99b'

    const floor = flat(roomGroup, w, d, mat(floorHex, { rough: 0.95 }), cx, cz)
    floor.userData.roomId = room.id
    floors.push(floor)

    // Walls: low cut-away walls so you can see in, capped in the company's wall colour.
    const paint = room.type === 'Private' && room.theme.wallpaper === 'stripes'
      ? new THREE.MeshStandardMaterial({ map: stripedMap(wallColor, w), roughness: 0.9 })
      : mat(wallColor)
    const cap = mat(branding.wallColor, { rough: 0.6 })
    const wall = (xa: number, za: number, xb: number, zb: number, m: THREE.Material = mat(wallColor)) => {
      const horizontal = Math.abs(za - zb) < 1e-6
      const len = horizontal ? Math.abs(xb - xa) : Math.abs(zb - za)
      if (len < 0.05) return
      const mx = (xa + xb) / 2
      const mz = (za + zb) / 2
      const ww = horizontal ? len + WALL_T : WALL_T
      const dd = horizontal ? WALL_T : len + WALL_T
      box(roomGroup, ww, WALL_H, dd, m, mx, 0, mz)
      box(roomGroup, ww + 0.01, 0.04, dd + 0.01, cap, mx, WALL_H, mz, false)
    }
    wall(b.x0, b.z0, b.x1, b.z0, paint)
    wall(b.x0, b.z0, b.x0, b.z1)
    wall(b.x1, b.z0, b.x1, b.z1)
    wall(b.x0, b.z1, r3.door.x - DOOR_W / 2, b.z1)
    wall(r3.door.x + DOOR_W / 2, b.z1, b.x1, b.z1)

    // The door: how far it's open shows the status.
    const pivot = new THREE.Group()
    pivot.position.set(r3.door.x - DOOR_W / 2, 0, b.z1)
    roomGroup.add(pivot)
    box(pivot, DOOR_W - 0.04, WALL_H * 0.96, 0.05, mat('#b48a5c', { rough: 0.6 }), (DOOR_W - 0.04) / 2 + 0.02, 0, 0)
    const lamp = new THREE.MeshStandardMaterial({ color: '#8b949b', emissive: '#8b949b', emissiveIntensity: 0.9 })
    const lampMesh = new THREE.Mesh(new THREE.SphereGeometry(0.08, 16, 12), lamp)
    lampMesh.position.set(r3.door.x + DOOR_W / 2 + 0.25, WALL_H + 0.12, b.z1)
    roomGroup.add(lampMesh)
    const strip = new THREE.MeshBasicMaterial({ color: '#8b949b', transparent: true, opacity: 0.45 })
    flat(roomGroup, DOOR_W, 0.5, strip, r3.door.x, b.z1 + 0.3, 0.014)
    doors.set(room.id, { pivot, lamp, strip, angle: 0, target: 0 })

    // Room name on the hallway floor, left of the door: flat, never turning with the camera.
    const labelW = Math.min(2.8, r3.door.x - DOOR_W / 2 - b.x0 - 0.3)
    if (labelW > 0.8) {
      const label = flat(roomGroup, labelW, labelW * (96 / 512), new THREE.MeshBasicMaterial({ map: tex.floorLabel(room.name, '#1f2a33'), transparent: true, depthWrite: false }),
        b.x0 + 0.15 + labelW / 2, b.z1 + 0.42, 0.016)
      label.name = 'floor-label'
    }

    if (room.type === 'Private') furnishOffice(roomGroup, room, r3, nightFor(room))
    else if (room.type === 'Meeting') furnishMeeting(roomGroup, r3)
    else furnishLounge(roomGroup, r3)
  }

  // ---------- furniture ----------
  function chair(parent: THREE.Object3D, p: P2, facing: number, fabric = '#46525c') {
    const g = new THREE.Group()
    g.position.set(p.x, 0, p.z)
    g.rotation.y = facing
    parent.add(g)
    cyl(g, 0.04, 0.04, 0.4, mat('#2f3a42', { rough: 0.4 }))
    box(g, 0.48, 0.07, 0.46, mat(fabric), 0, 0.4, 0)
    box(g, 0.46, 0.46, 0.06, mat(fabric), 0, 0.5, -0.24)
    return g
  }

  function deskWithMonitor(parent: THREE.Object3D, x: number, z: number, wood: string) {
    const top = mat(wood, { rough: 0.6 })
    box(parent, 1.6, 0.05, 0.72, top, x, 0.7, z)
    for (const dx of [-0.74, 0.74]) box(parent, 0.05, 0.7, 0.66, top, x + dx, 0, z)
    box(parent, 0.6, 0.36, 0.04, mat('#22282d', { rough: 0.4 }), x, 0.86, z + 0.18)
    const screen = panel(parent, 0.56, 0.32, mat('#7fa6c9', { emissive: '#3a6b96' }), x, 1.04, z + 0.155)
    screen.rotation.y = Math.PI
    box(parent, 0.06, 0.12, 0.06, mat('#22282d'), x, 0.74, z + 0.2)
  }

  function furnishOffice(parent: THREE.Object3D, room: Room, r3: Room3D, night: boolean) {
    const { box: b } = r3
    const cx = (b.x0 + b.x1) / 2
    const w = b.x1 - b.x0
    const deskItem = room.decor.find((d) => d.itemKey === 'furniture-desk')
    const deskZ = r3.desk.z + 0.62
    deskWithMonitor(parent, cx, deskZ, color(deskItem?.variant, '#c49a6c'))
    chair(parent, r3.desk, 0)

    const backZ = b.z0 + WALL_T / 2 + 0.006
    for (const item of room.decor) {
      if (item.slotType === 'Window') {
        const view = panel(parent, 1.5, 0.55, texMat(tex.windowView(item.itemKey, night), true), cx, 0.72, backZ + 0.012)
        view.name = 'window'
        box(parent, 1.62, 0.67, 0.02, mat('#f7f7f4'), cx, 0.385, backZ, false)
      }
    }
    const wallXs = [0.11, 0.26, 0.74, 0.89].map((f) => b.x0 + w * f)
    const floorSpots: [number, number, number][] = [
      [b.x0 + 0.7, b.z0 + 0.7, 0], [b.x1 - 0.7, b.z0 + 0.7, 0], [b.x0 + 0.7, b.z0 + 2.5, Math.PI / 2],
      [b.x0 + 0.75, b.z1 - 0.75, Math.PI], [b.x1 - 0.75, b.z1 - 0.75, Math.PI], [b.x1 - 0.7, b.z0 + 2.5, -Math.PI / 2],
    ]
    const deskSpots = [cx - 0.58, cx + 0.58]

    for (const item of room.decor) {
      if (item.slotType === 'Wall') {
        const x = wallXs[item.slotIndex]
        if (x === undefined) continue
        const obj = wallItem(item)
        if (!obj) continue
        obj.position.set(x, 0.62, backZ)
        parent.add(obj)
      } else if (item.slotType === 'Floor') {
        const spot = floorSpots[item.slotIndex]
        if (!spot) continue
        const obj = floorItem(item)
        if (!obj) continue
        obj.position.set(spot[0], 0, spot[1])
        obj.rotation.y = spot[2]
        parent.add(obj)
      } else if (item.slotType === 'Desk') {
        const x = deskSpots[item.slotIndex]
        if (x === undefined) continue
        const obj = deskItemObj(item)
        if (!obj) continue
        obj.position.set(x, 0.725, deskZ - 0.12)
        parent.add(obj)
      }
    }
  }

  function furnishMeeting(parent: THREE.Object3D, r3: Room3D) {
    const t = meetingTable(r3.box, r3.capacity)
    const wood = mat('#8a6a4b', { rough: 0.5 })
    box(parent, t.length, 0.06, t.depth, wood, t.cx, 0.7, t.cz)
    for (const dx of [-t.length / 3, t.length / 3]) box(parent, 0.5, 0.7, 0.5, mat('#5b4532'), t.cx + dx, 0, t.cz)
    for (const s of r3.seats) chair(parent, s, Math.atan2(t.cx - s.x, t.cz - s.z) , '#3e4a6b')
    // A screen with the company logo at the far end of the room.
    const z = r3.box.z0 + 0.45
    box(parent, 0.1, 0.9, 0.1, mat('#2b2f33'), t.cx, 0, z - 0.05)
    box(parent, 2.0, 1.16, 0.06, mat('#1d2226', { rough: 0.3 }), t.cx, 0.85, z - 0.05)
    const screen = panel(parent, 1.9, 1.07, texMat(tex.meetingScreen(branding.companyName, branding.logoUrl), true), t.cx, 1.43, z - 0.015)
    screen.name = 'meeting-screen'
    plant(parent, r3.box.x0 + 0.55, r3.box.z0 + 0.55, 'terracotta')
    plant(parent, r3.box.x1 - 0.55, r3.box.z0 + 0.55, 'white')
  }

  function furnishLounge(parent: THREE.Object3D, r3: Room3D) {
    const { box: b } = r3
    const fabrics = ['#7b8f7a', '#c4875a', '#5c6f8a', '#a8846a']
    const sofas = loungeSofas(b)
    if (sofas.length) {
      const minX = Math.min(...sofas.map((s) => s.cx)) - 1.25
      const maxX = Math.max(...sofas.map((s) => s.cx)) + 1.25
      flat(parent, maxX - minX, 3.4, mat('#d8c3a0', { rough: 1 }), (minX + maxX) / 2, b.z0 + 2.2, 0.014)
    }
    sofas.forEach((s, i) => {
      const f = mat(fabrics[i % fabrics.length]!)
      box(parent, 2.1, 0.42, 0.78, f, s.cx, 0, s.z - 0.02)
      box(parent, 2.1, 0.42, 0.2, f, s.cx, 0.42, s.z - 0.33)
      for (const dx of [-1.0, 1.0]) box(parent, 0.18, 0.62, 0.78, f, s.cx + dx, 0, s.z - 0.02)
      cyl(parent, 0.32, 0.32, 0.04, mat('#8a6a4b', { rough: 0.5 }), s.cx, 0.38, s.z + 0.78)
      cyl(parent, 0.05, 0.05, 0.38, mat('#3a3f44'), s.cx, 0, s.z + 0.78)
    })
    // Coffee corner
    const kx = b.x1 - 1.25
    box(parent, 1.9, 0.95, 0.62, mat('#efe9df'), kx, 0, b.z0 + 0.45)
    box(parent, 1.96, 0.05, 0.68, mat('#5b4532', { rough: 0.4 }), kx, 0.95, b.z0 + 0.45)
    box(parent, 0.34, 0.42, 0.3, mat('#2b2f33', { rough: 0.3 }), kx - 0.45, 1.0, b.z0 + 0.4)
    for (let i = 0; i < 3; i++) cyl(parent, 0.045, 0.04, 0.1, mat(['#ffffff', '#c46a43', '#4a58c9'][i]!), kx + 0.15 + i * 0.16, 1.0, b.z0 + 0.5)
    // Bean bags and plants
    ball(parent, 0.4, mat('#c4875a'), b.x1 - 0.9, 0.28, b.z1 - 1.1, 0.65)
    ball(parent, 0.4, mat('#5c6f8a'), b.x1 - 1.9, 0.28, b.z1 - 0.95, 0.65)
    plant(parent, b.x0 + 0.55, b.z0 + 0.55, 'terracotta')
    plant(parent, b.x1 - 0.5, b.z1 - 2.1, 'sage')
  }

  // ---------- decoration ----------
  function plant(parent: THREE.Object3D, x: number, z: number, pot: string, kind = 'plant-monstera') {
    const g = new THREE.Group()
    g.position.set(x, 0, z)
    parent.add(g)
    cyl(g, 0.21, 0.16, 0.36, mat(color(pot, '#c46a43')))
    const leaf = mat('#4f8a4f')
    if (kind === 'plant-snake') {
      for (let i = 0; i < 5; i++) {
        const c = new THREE.Mesh(new THREE.ConeGeometry(0.06, 0.8, 6), mat('#5f8f52'))
        c.position.set(Math.cos(i * 1.3) * 0.09, 0.75, Math.sin(i * 1.3) * 0.09)
        c.rotation.z = Math.cos(i) * 0.15
        c.castShadow = true
        g.add(c)
      }
    } else if (kind === 'plant-fiddle') {
      cyl(g, 0.03, 0.03, 0.7, mat('#6b4f36'), 0, 0.36, 0)
      ball(g, 0.42, leaf, 0, 1.25, 0, 1.1)
    } else {
      ball(g, 0.42, leaf, 0, 0.72, 0, 0.75)
      ball(g, 0.25, mat('#5f9a58'), 0.22, 0.9, 0.1)
    }
    return g
  }

  function books(parent: THREE.Object3D, width: number, y: number, z: number) {
    const palette = ['#a4532e', '#2f4366', '#6f7a45', '#c9a227', '#7b5aa6', '#3a3f44']
    let x = -width / 2 + 0.04
    let i = 0
    while (x < width / 2 - 0.08) {
      const bw = 0.05 + ((i * 7) % 4) * 0.012
      const bh = 0.2 + ((i * 5) % 3) * 0.03
      box(parent, bw, bh, 0.2, mat(palette[i % palette.length]!), x + bw / 2, y, z, false)
      x += bw + 0.008
      i++
    }
  }

  function floorItem(item: DecorPlacement): THREE.Object3D | null {
    const g = new THREE.Group()
    const key = item.itemKey
    if (key.startsWith('plant-')) {
      const p = plant(g, 0, 0, item.variant ?? 'terracotta', key)
      p.position.set(0, 0, 0)
      return g
    }
    switch (key) {
      case 'library-shelf-tall':
      case 'library-shelf-small': {
        const tall = key === 'library-shelf-tall'
        const h = tall ? 1.6 : 0.8
        const wood = mat(color(item.variant, '#c49a6c'), { rough: 0.6 })
        box(g, 0.92, h, 0.34, wood, 0, 0, -0.02)
        const shelves = tall ? [0.12, 0.62, 1.12] : [0.12]
        for (const y of shelves) books(g, 0.84, y, 0.03)
        return g
      }
      case 'library-reading-lamp': {
        cyl(g, 0.15, 0.18, 0.04, mat('#2b2b2b'))
        cyl(g, 0.02, 0.02, 1.35, mat(color(item.variant, '#b8964f'), { rough: 0.3 }), 0, 0.04, 0)
        const shade = new THREE.Mesh(new THREE.ConeGeometry(0.22, 0.25, 18, 1, true), mat('#f3ead6', { emissive: '#f0d9a0' }))
        shade.position.y = 1.45
        g.add(shade)
        return g
      }
      case 'furniture-chair':
        chair(g, { x: 0, z: 0 }, 0, color(item.variant, '#46525c'))
        return g
      case 'furniture-sofa': {
        const f = mat(color(item.variant, '#8e959b'))
        box(g, 1.4, 0.4, 0.7, f, 0, 0, 0)
        box(g, 1.4, 0.4, 0.18, f, 0, 0.4, -0.27)
        return g
      }
      case 'furniture-rug':
        flat(g, 1.6, 1.0, mat(color(item.variant, '#d9c7a3'), { rough: 1 }), 0, 0, 0.016)
        return g
      case 'furniture-side-table':
        cyl(g, 0.28, 0.28, 0.04, mat(color(item.variant, '#c49a6c'), { rough: 0.5 }), 0, 0.5, 0)
        cyl(g, 0.04, 0.04, 0.5, mat('#3a3f44'))
        return g
      case 'personal-pet-bed': {
        const m = mat(color(item.variant, '#8e959b'))
        const ring = new THREE.Mesh(new THREE.TorusGeometry(0.34, 0.1, 10, 24), m)
        ring.rotation.x = -Math.PI / 2
        ring.position.y = 0.1
        ring.castShadow = true
        g.add(ring)
        cyl(g, 0.33, 0.33, 0.05, m)
        return g
      }
      default:
        return null // the desk is always there
    }
  }

  function wallItem(item: DecorPlacement): THREE.Object3D | null {
    const g = new THREE.Group()
    const key = item.itemKey
    const framed = (w: number, h: number, picture: THREE.Material, frame: string) => {
      box(g, w + 0.06, h + 0.06, 0.03, mat(frame, { rough: 0.5 }), 0, -0.03, 0.015, false)
      panel(g, w, h, picture, 0, h / 2, 0.032)
    }
    switch (key) {
      case 'art-frame':
      case 'art-poster':
      case 'art-certificate': {
        const [w, h] = key === 'art-poster' ? [0.34, 0.46] : key === 'art-certificate' ? [0.4, 0.3] : [0.36, 0.36]
        framed(w, h, texMat(tex.framePicture(item.imageUrl, key === 'art-certificate' ? '#f6f0dc' : '#e9e4da')), color(item.variant, '#2b2b2b'))
        return g
      }
      case 'art-company-logo':
        framed(0.38, 0.38, texMat(tex.logoPicture(branding.logoUrl)), color(item.variant, '#2b2b2b'))
        return g
      case 'art-world-map':
        framed(0.6, 0.35, texMat(tex.worldMap()), '#c49a6c')
        return g
      case 'art-whiteboard':
        framed(0.6, 0.4, texMat(tex.whiteboard(item.label)), '#c0c5c9')
        return g
      case 'art-clock': {
        const face = new THREE.Mesh(new THREE.CircleGeometry(0.16, 32), texMat(tex.clockFace()))
        face.position.set(0, 0.2, 0.03)
        g.add(face)
        const rim = new THREE.Mesh(new THREE.TorusGeometry(0.165, 0.018, 8, 32), mat(color(item.variant, '#2b2b2b')))
        rim.position.set(0, 0.2, 0.03)
        g.add(rim)
        return g
      }
      case 'library-wall-shelf':
        box(g, 0.7, 0.03, 0.22, mat(color(item.variant, '#c49a6c')), 0, 0.05, 0.11, false)
        books(g, 0.66, 0.08, 0.11)
        return g
      case 'plant-hanging': {
        cyl(g, 0.12, 0.09, 0.16, mat(color(item.variant, '#efeeea')), 0, 0.25, 0.14)
        for (let i = 0; i < 4; i++) ball(g, 0.08, mat('#5f9a58'), -0.1 + i * 0.07, 0.24 - i * 0.07, 0.16)
        return g
      }
      default:
        return null
    }
  }

  function deskItemObj(item: DecorPlacement): THREE.Object3D | null {
    const g = new THREE.Group()
    const v = item.variant
    switch (item.itemKey) {
      case 'plant-cactus':
        cyl(g, 0.06, 0.05, 0.08, mat(color(v, '#c46a43')))
        cyl(g, 0.035, 0.035, 0.16, mat('#5f8f52'), 0, 0.08, 0)
        return g
      case 'plant-bonsai':
        cyl(g, 0.09, 0.08, 0.05, mat(color(v, '#3a3f44')))
        ball(g, 0.1, mat('#4f8a4f'), 0, 0.17, 0, 0.7)
        return g
      case 'plant-flowers':
        cyl(g, 0.04, 0.05, 0.14, mat('#cfe3ec', { rough: 0.2 }))
        for (let i = 0; i < 4; i++) ball(g, 0.035, mat(color(v, '#c0413a')), Math.cos(i * 1.6) * 0.04, 0.2 + (i % 2) * 0.03, Math.sin(i * 1.6) * 0.04)
        return g
      case 'library-book-stack':
        for (let i = 0; i < 3; i++) box(g, 0.2 - i * 0.02, 0.035, 0.15, mat(['#2f4366', '#a4532e', '#6f7a45'][i]!), 0, i * 0.035, 0, false)
        return g
      case 'furniture-coffee':
        box(g, 0.16, 0.22, 0.18, mat(color(v, '#c0c5c9'), { rough: 0.3 }))
        return g
      case 'furniture-lamp':
        cyl(g, 0.06, 0.07, 0.02, mat(color(v, '#2b2b2b')))
        cyl(g, 0.012, 0.012, 0.3, mat(color(v, '#2b2b2b')), 0, 0.02, 0)
        cyl(g, 0.05, 0.09, 0.08, mat('#f3ead6', { emissive: '#f0d9a0' }), 0, 0.3, 0)
        return g
      case 'personal-nameplate':
        box(g, 0.22, 0.06, 0.05, mat(color(v, '#b8964f'), { rough: 0.3 }), 0, 0, 0.05, false)
        return g
      case 'personal-flag':
        cyl(g, 0.006, 0.006, 0.22, mat('#2b2b2b'))
        panel(g, 0.12, 0.08, mat('#2a8a6a'), 0.06, 0.18, 0)
        return g
      case 'personal-trophy':
        cyl(g, 0.05, 0.06, 0.04, mat('#2b2b2b'))
        cyl(g, 0.07, 0.03, 0.12, mat(color(v, '#c9a227'), { rough: 0.25 }), 0, 0.04, 0)
        return g
      case 'personal-headphones': {
        const band = new THREE.Mesh(new THREE.TorusGeometry(0.07, 0.012, 8, 20, Math.PI), mat(color(v, '#2b2b2b')))
        band.position.y = 0.07
        g.add(band)
        return g
      }
      default:
        return null
    }
  }

  return {
    group,
    floors,
    doors,
    dispose() {
      const seen = new Set<unknown>()
      group.traverse((o) => {
        const mesh = o as THREE.Mesh
        if (!mesh.isMesh) return
        mesh.geometry.dispose()
        const ms = Array.isArray(mesh.material) ? mesh.material : [mesh.material]
        for (const m of ms) {
          if (seen.has(m)) continue
          seen.add(m)
          ;(m as THREE.MeshStandardMaterial).map?.dispose()
          m.dispose()
        }
      })
    },
  }
}

function stripedMap(base: string, width: number) {
  const t = tex.stripes(base)
  t.repeat.set(width * 3, 2)
  return t
}

/** Text colour that reads on a background. */
function inkOn(hex: string) {
  const c = new THREE.Color(hex)
  const l = 0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b
  return l > 0.45 ? '#1f2a33' : '#ffffff'
}

function mixHex(a: string, b: string, t: number) {
  return `#${new THREE.Color(a).lerp(new THREE.Color(b), t).getHexString()}`
}
