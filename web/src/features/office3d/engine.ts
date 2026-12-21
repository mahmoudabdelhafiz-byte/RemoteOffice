import * as THREE from 'three'
import { OrbitControls } from 'three/examples/jsm/controls/OrbitControls.js'
import type { Spot } from '../walk/route'
import { spotKey } from '../walk/route'
import { meetingTable, pathLength, pointAlong, spotPoint, walkPath, type Layout3D, type P2 } from './layout3d'
import * as tex from './textures'
import { buildWorld, type World, type WorldInput } from './world'

const SPEED = 1.7 // metres per second
const MAX_WALK = 4.5 // seconds, like the floor plan

export interface PersonInput {
  id: string
  name: string
  statusColor: string
  spot: Spot
  seat: number
  /** Online, or away from their desk. */
  visible: boolean
  bubble: 'Knock knock' | 'Waiting' | null
}

export interface DoorInput {
  angle: number
  color: string
}

interface Walk {
  path: P2[]
  length: number
  start: number
  duration: number
}

const SHIRTS = ['#4a58c9', '#2a8a6a', '#c46a43', '#7b5aa6', '#c9a227', '#3f7fa6', '#a4532e', '#5f8a5b', '#b8433b', '#46525c']
const SKINS = ['#f1d3b8', '#e2b593', '#c99572', '#a8734f', '#7d5137', '#5e3a26']
const HAIR = ['#2b211c', '#4a3426', '#1b1b1b', '#7a5236', '#b98a52', '#3a3f44']

function hash(s: string) {
  let h = 2166136261
  for (let i = 0; i < s.length; i++) h = Math.imul(h ^ s.charCodeAt(i), 16777619)
  return h >>> 0
}

/** A simple person: legs, body, arms, head with hair and eyes (so you can tell which way they face). */
class Avatar {
  readonly root = new THREE.Group()
  private readonly body = new THREE.Group()
  private readonly legs: THREE.Group[] = []
  private readonly arms: THREE.Group[] = []
  private readonly ring: THREE.Mesh
  private readonly tag: THREE.Sprite
  private bubbleSprite: THREE.Sprite | null = null
  private bubbleText: string | null = null
  private tagKey = ''
  readonly disposables: { dispose(): void }[] = []

  name = ''
  spot: Spot = { kind: 'home', roomId: '' }
  seat = 0
  walk: Walk | null = null
  pos: P2 = { x: 0, z: 0 }
  heading = 0
  visible = true
  bubble: string | null = null

  readonly id: string

  constructor(id: string) {
    this.id = id
    const h = hash(id)
    const shirt = this.m(SHIRTS[h % SHIRTS.length]!)
    const skin = this.m(SKINS[(h >>> 4) % SKINS.length]!)
    const hair = this.m(HAIR[(h >>> 8) % HAIR.length]!)
    const trousers = this.m('#2f3a42')
    this.root.add(this.body)

    for (const side of [-1, 1]) {
      const hip = new THREE.Group()
      hip.position.set(side * 0.1, 0.5, 0)
      const leg = this.mesh(new THREE.BoxGeometry(0.13, 0.5, 0.15), trousers)
      leg.position.y = -0.25
      hip.add(leg)
      const shoe = this.mesh(new THREE.BoxGeometry(0.14, 0.07, 0.22), this.m('#1f2326'))
      shoe.position.set(0, -0.47, 0.04)
      hip.add(shoe)
      this.body.add(hip)
      this.legs.push(hip)
    }
    const torso = this.mesh(new THREE.CapsuleGeometry(0.19, 0.32, 6, 14), shirt)
    torso.position.y = 0.78
    torso.scale.z = 0.75
    this.body.add(torso)
    for (const side of [-1, 1]) {
      const shoulder = new THREE.Group()
      shoulder.position.set(side * 0.25, 0.98, 0)
      const arm = this.mesh(new THREE.CapsuleGeometry(0.055, 0.34, 4, 8), shirt)
      arm.position.y = -0.2
      shoulder.add(arm)
      const hand = this.mesh(new THREE.SphereGeometry(0.055, 10, 8), skin)
      hand.position.y = -0.42
      shoulder.add(hand)
      this.body.add(shoulder)
      this.arms.push(shoulder)
    }
    const head = this.mesh(new THREE.SphereGeometry(0.15, 20, 14), skin)
    head.position.y = 1.24
    this.body.add(head)
    const hairCap = this.mesh(new THREE.SphereGeometry(0.155, 20, 10, 0, Math.PI * 2, 0, Math.PI * 0.55), hair)
    hairCap.position.set(0, 1.25, -0.01)
    hairCap.rotation.x = -0.25
    this.body.add(hairCap)
    for (const side of [-1, 1]) {
      const eye = this.mesh(new THREE.SphereGeometry(0.018, 8, 6), this.m('#1f2326'))
      eye.position.set(side * 0.055, 1.26, 0.135)
      eye.castShadow = false
      this.body.add(eye)
    }

    const ringMat = new THREE.MeshBasicMaterial({ color: '#8b949b', transparent: true, opacity: 0.85 })
    this.disposables.push(ringMat)
    this.ring = new THREE.Mesh(new THREE.RingGeometry(0.26, 0.33, 32), ringMat)
    this.disposables.push(this.ring.geometry)
    this.ring.rotation.x = -Math.PI / 2
    this.ring.position.y = 0.02
    this.root.add(this.ring)

    this.tag = new THREE.Sprite(new THREE.SpriteMaterial({ transparent: true, depthWrite: false }))
    this.tag.scale.set(1.5, 0.375, 1)
    this.tag.position.y = 1.74
    this.tag.renderOrder = 2
    this.root.add(this.tag)
  }

  private m(hex: string) {
    const m = new THREE.MeshStandardMaterial({ color: hex, roughness: 0.8 })
    this.disposables.push(m)
    return m
  }

  private mesh(geo: THREE.BufferGeometry, m: THREE.Material) {
    const mesh = new THREE.Mesh(geo, m)
    mesh.castShadow = true
    this.disposables.push(geo)
    return mesh
  }

  setLabel(name: string, statusColor: string) {
    const key = `${name}|${statusColor}`
    if (key === this.tagKey) return
    this.tagKey = key
    this.name = name
    const mat = this.tag.material
    mat.map?.dispose()
    mat.map = tex.nameTag(name, statusColor)
    mat.needsUpdate = true
    ;(this.ring.material as THREE.MeshBasicMaterial).color.set(statusColor)
  }

  setBubble(text: string | null) {
    if (text === this.bubbleText) return
    this.bubbleText = text
    if (this.bubbleSprite) {
      this.root.remove(this.bubbleSprite)
      this.bubbleSprite.material.map?.dispose()
      this.bubbleSprite.material.dispose()
      this.bubbleSprite = null
    }
    if (!text) return
    this.bubbleSprite = new THREE.Sprite(new THREE.SpriteMaterial({ map: tex.bubble(text, text === 'Waiting'), transparent: true, depthWrite: false }))
    this.bubbleSprite.scale.set(1.3, 0.41, 1)
    this.bubbleSprite.position.y = 2.12
    this.bubbleSprite.renderOrder = 3
    this.root.add(this.bubbleSprite)
  }

  /** Moves the person along their walk, and poses them: walking, sitting, standing or knocking. */
  update(now: number, layout: Layout3D) {
    let walking = false
    if (this.walk) {
      const t = Math.min(1, (now - this.walk.start) / this.walk.duration)
      const { p, heading } = pointAlong(this.walk.path, this.walk.length * t)
      this.pos = p
      this.heading = heading
      if (t >= 1) {
        this.walk = null
        this.heading = restHeading(layout, this.spot, this.pos, this.heading)
      } else walking = true
    }
    const sitting = !walking && (this.spot.kind === 'home' || this.spot.kind === 'seat')
    const knocking = !walking && this.spot.kind === 'door' && this.bubble === 'Knock knock'

    this.root.visible = this.visible
    this.root.position.set(this.pos.x, 0, this.pos.z)
    this.root.rotation.y = this.heading
    this.setBubble(walking ? null : this.bubble)

    const s = now / 1000
    const swing = walking ? Math.sin(s * 9) * 0.6 : 0
    this.body.position.y = walking ? Math.abs(Math.sin(s * 9)) * 0.04 : sitting ? -0.04 : 0
    this.legs[0]!.rotation.x = sitting ? -Math.PI / 2 : swing
    this.legs[1]!.rotation.x = sitting ? -Math.PI / 2 : -swing
    this.arms[0]!.rotation.x = sitting ? -0.7 : -swing * 0.8
    this.arms[1]!.rotation.x = knocking ? -1.6 + Math.max(0, Math.sin(s * 10)) * 0.45 : sitting ? -0.7 : swing * 0.8
    // Neighbours on a sofa or at a table sit closer than a name tag is wide: every other seat's tag sits higher.
    // (Meeting chairs are numbered in pairs across the table, so neighbours along one side are two apart.)
    const meeting = layout.rooms[this.spot.roomId]?.type === 'Meeting'
    const neighbourIndex = meeting ? Math.floor(this.seat / 2) : this.seat
    const lift = sitting && this.spot.kind === 'seat' && neighbourIndex % 2 === 1 ? 0.36 : 0
    this.tag.position.y = (sitting ? 1.66 : 1.74) + lift
    if (this.bubbleSprite) this.bubbleSprite.position.y = (sitting ? 2.04 : 2.12) + lift
    return walking
  }

  /** Whether the person is moving on screen (walking, or knocking with their arm). */
  get animating() {
    return this.visible && (!!this.walk || (this.spot.kind === 'door' && this.bubble === 'Knock knock'))
  }

  dispose() {
    this.setBubble(null)
    this.tag.material.map?.dispose()
    this.tag.material.dispose()
    for (const d of this.disposables) d.dispose()
  }
}

/** Which way someone faces when they've arrived. */
function restHeading(layout: Layout3D, spot: Spot, pos: P2, fallback: number) {
  const room = layout.rooms[spot.roomId]
  if (!room) return fallback
  switch (spot.kind) {
    case 'home':
      return 0 // at the desk, facing into the room
    case 'door':
      return Math.PI // facing the door
    case 'inside':
      return Math.atan2(room.desk.x - pos.x, room.desk.z - pos.z)
    case 'seat': {
      if (room.type === 'Meeting') {
        const t = meetingTable(room.box, room.capacity)
        return Math.atan2(t.cx - pos.x, t.cz - pos.z)
      }
      return 0
    }
  }
}

export class OfficeEngine {
  readonly renderer: THREE.WebGLRenderer
  readonly scene = new THREE.Scene()
  readonly camera = new THREE.PerspectiveCamera(38, 1, 0.1, 400)
  readonly controls: OrbitControls
  private readonly hemi = new THREE.HemisphereLight('#ffffff', '#b9b2a4', 1.6)
  private readonly sun = new THREE.DirectionalLight('#fff6e8', 2.2)
  private world: World | null = null
  private layout: Layout3D | null = null
  private readonly people = new Map<string, Avatar>()
  private readonly raycaster = new THREE.Raycaster()
  private fitted = false
  private disposed = false
  private night = false
  /** Draw only when something changed: idle offices cost no CPU, GPU or battery. */
  private dirty = true
  private lastRender = 0
  renderCount = 0

  readonly canvas: HTMLCanvasElement

  constructor(canvas: HTMLCanvasElement) {
    this.canvas = canvas
    // Phones and small screens: fewer pixels and a smaller shadow map keep it smooth and cool.
    const small = Math.min(window.screen.width, window.screen.height) < 820 || window.matchMedia('(pointer: coarse)').matches
    this.renderer = new THREE.WebGLRenderer({ canvas, antialias: !small, powerPreference: 'low-power' })
    this.renderer.setPixelRatio(Math.min(window.devicePixelRatio, small ? 1.5 : 2))
    this.renderer.shadowMap.enabled = true
    this.renderer.shadowMap.type = THREE.PCFSoftShadowMap
    this.renderer.outputColorSpace = THREE.SRGBColorSpace

    this.controls = new OrbitControls(this.camera, canvas)
    this.controls.enableDamping = true
    this.controls.dampingFactor = 0.08
    this.controls.screenSpacePanning = false
    this.controls.maxPolarAngle = 1.32
    this.controls.minDistance = 3
    this.controls.addEventListener('change', () => this.invalidate())

    this.sun.castShadow = true
    this.sun.shadow.mapSize.set(small ? 1024 : 2048, small ? 1024 : 2048)
    this.sun.shadow.bias = -0.0005
    this.sun.shadow.normalBias = 0.02
    this.scene.add(this.hemi, this.sun, this.sun.target)
    this.setNight(false)
    this.renderer.setAnimationLoop(() => this.frame())
  }

  /** Asks for one more frame. */
  invalidate() {
    this.dirty = true
  }

  setNight(night: boolean) {
    this.night = night
    this.invalidate()
    this.scene.background = new THREE.Color(night ? '#1c2430' : '#e9edf0')
    this.hemi.intensity = night ? 0.9 : 1.35
    this.sun.intensity = night ? 0.8 : 1.9
    this.sun.color.set(night ? '#b8c6ff' : '#fff6e8')
  }

  isNight() {
    return this.night
  }

  setWorld(input: WorldInput) {
    if (this.world) {
      this.scene.remove(this.world.group)
      this.world.dispose()
    }
    const old = this.layout
    this.layout = input.layout
    this.world = buildWorld(input)
    this.scene.add(this.world.group)

    const { bounds } = input.layout
    const cx = (bounds.x0 + bounds.x1) / 2
    const cz = (bounds.z0 + bounds.z1) / 2
    const r = Math.hypot(bounds.x1 - bounds.x0, bounds.z1 - bounds.z0) / 2 + 3
    this.sun.position.set(cx - r * 0.5, r * 1.4, cz - r * 0.2)
    this.sun.target.position.set(cx, 0, cz)
    const cam = this.sun.shadow.camera
    cam.left = -r
    cam.right = r
    cam.top = r
    cam.bottom = -r
    cam.near = 0.5
    cam.far = r * 4
    cam.updateProjectionMatrix()
    this.controls.maxDistance = r * 4

    // Keep people where they are when only decoration or colours changed.
    for (const p of this.people.values()) {
      if (!old || !input.layout.rooms[p.spot.roomId]) continue
      if (!p.walk) p.pos = spotPoint(input.layout, p.spot, p.seat) ?? p.pos
    }
    if (!this.fitted) this.resetView()
    this.invalidate()
  }

  /** Looks at the whole floor from the front, high enough to see into every room. */
  resetView() {
    if (!this.layout) return
    const { bounds } = this.layout
    const cx = (bounds.x0 + bounds.x1) / 2
    const cz = (bounds.z0 + bounds.z1) / 2 + 0.6
    const w = bounds.x1 - bounds.x0 + 4
    const d = bounds.z1 - bounds.z0 + 6
    const vfov = (this.camera.fov * Math.PI) / 180
    const hfov = 2 * Math.atan(Math.tan(vfov / 2) * this.camera.aspect)
    const dist = Math.max((w / 2) / Math.tan(hfov / 2), (d / 2) / Math.tan(vfov / 2)) * 0.95
    const elev = 0.95 // radians above the floor
    this.camera.position.set(cx, Math.sin(elev) * dist, cz + Math.cos(elev) * dist)
    this.controls.target.set(cx, 0, cz)
    this.controls.update()
    this.fitted = true
    this.invalidate()
  }

  /** Puts the camera at a point looking at another (used by tests and screenshots). */
  look(px: number, py: number, pz: number, tx: number, ty: number, tz: number) {
    this.camera.position.set(px, py, pz)
    this.controls.target.set(tx, ty, tz)
    this.controls.update()
    this.invalidate()
  }

  setDoors(doors: Record<string, DoorInput>) {
    if (!this.world) return
    for (const [roomId, d] of Object.entries(doors)) {
      const rig = this.world.doors.get(roomId)
      if (!rig) continue
      rig.target = d.angle
      rig.lamp.color.set(d.color)
      rig.lamp.emissive.set(d.color)
      rig.strip.color.set(d.color)
    }
    this.invalidate()
  }

  /** Updates who is where. New spots start a walk along hallways; the first update places people without walking. */
  setPeople(list: PersonInput[], animate: boolean) {
    const layout = this.layout
    if (!layout) return
    const now = performance.now()
    const reduce = window.matchMedia('(prefers-reduced-motion: reduce)').matches
    const seen = new Set<string>()
    for (const input of list) {
      seen.add(input.id)
      let p = this.people.get(input.id)
      const target = spotPoint(layout, input.spot, input.seat)
      if (!target) continue
      if (!p) {
        p = new Avatar(input.id)
        p.spot = input.spot
        p.seat = input.seat
        p.pos = target
        p.heading = restHeading(layout, input.spot, target, 0)
        this.people.set(input.id, p)
        this.scene.add(p.root)
      } else if (spotKey(p.spot) !== spotKey(input.spot) || p.seat !== input.seat) {
        if (animate && !reduce) {
          p.update(now, layout) // settle the current position first
          const path = walkPath(layout, p.spot, input.spot, p.walk ? p.pos : undefined, input.seat, p.seat)
          const length = pathLength(path)
          if (path.length > 1 && length > 0.01) {
            p.walk = { path, length, start: now, duration: Math.min(MAX_WALK, Math.max(0.5, length / SPEED)) * 1000 }
          } else p.walk = null
        } else {
          p.walk = null
        }
        p.spot = input.spot
        p.seat = input.seat
        if (!p.walk) {
          p.pos = target
          p.heading = restHeading(layout, input.spot, target, p.heading)
        }
      }
      p.visible = input.visible
      p.bubble = input.bubble
      p.setLabel(input.name, input.statusColor)
    }
    for (const [id, p] of this.people) {
      if (seen.has(id)) continue
      this.scene.remove(p.root)
      p.dispose()
      this.people.delete(id)
    }
    this.invalidate()
  }

  resize(width: number, height: number) {
    if (width < 2 || height < 2) return
    this.renderer.setSize(width, height, false)
    this.camera.aspect = width / height
    this.camera.updateProjectionMatrix()
    if (!this.fitted) this.resetView()
    this.invalidate()
  }

  private frame() {
    if (this.disposed) return
    const now = performance.now()
    this.controls.update() // fires 'change' while the camera is still gliding
    let moving = false
    if (this.layout) {
      for (const p of this.people.values()) {
        if (p.animating) {
          p.update(now, this.layout)
          moving = true
        }
      }
    }
    if (this.world) {
      for (const rig of this.world.doors.values()) {
        if (rig.angle === rig.target) continue
        rig.angle += (rig.target - rig.angle) * 0.15
        if (Math.abs(rig.target - rig.angle) < 0.05) rig.angle = rig.target
        rig.pivot.rotation.y = (rig.angle * Math.PI) / 180
        moving = true
      }
    }
    // Idle: one quiet frame a second picks up late-loading pictures (logos, photos).
    if (!moving && !this.dirty && now - this.lastRender < 1000) return
    if (this.layout) for (const p of this.people.values()) if (!p.animating) p.update(now, this.layout)
    this.dirty = false
    this.lastRender = now
    this.renderCount++
    this.renderer.render(this.scene, this.camera)
  }

  /** The room under a point on the screen (client coordinates). */
  pick(clientX: number, clientY: number): string | null {
    if (!this.world) return null
    const rect = this.canvas.getBoundingClientRect()
    const ndc = new THREE.Vector2(((clientX - rect.left) / rect.width) * 2 - 1, -((clientY - rect.top) / rect.height) * 2 + 1)
    this.raycaster.setFromCamera(ndc, this.camera)
    const hit = this.raycaster.intersectObjects(this.world.floors, false)[0]
    return (hit?.object.userData.roomId as string | undefined) ?? null
  }

  /** Where a room's floor is on the screen (client coordinates), or null if it's out of view. */
  screenOf(roomId: string): { x: number; y: number } | null {
    const room = this.layout?.rooms[roomId]
    if (!room) return null
    const rect = this.canvas.getBoundingClientRect()
    // A point on the floor towards the front of the room, clear of the desk.
    const candidates: P2[] = [
      { x: room.box.x0 + 0.9, z: room.box.z1 - 1.4 },
      { x: (room.box.x0 + room.box.x1) / 2, z: (room.box.z0 + room.box.z1) / 2 },
    ]
    for (const c of candidates) {
      const v = new THREE.Vector3(c.x, 0.02, c.z).project(this.camera)
      if (Math.abs(v.x) > 1 || Math.abs(v.y) > 1) continue
      const x = rect.left + ((v.x + 1) / 2) * rect.width
      const y = rect.top + ((1 - v.y) / 2) * rect.height
      if (this.pick(x, y) === roomId) return { x, y }
    }
    return null
  }

  /** For tests: what is shown right now. */
  info() {
    const now = performance.now()
    const layout = this.layout
    return {
      rooms: layout
        ? Object.values(layout.rooms).map((r) => ({
          id: r.id,
          name: r.name,
          doorAngle: this.world?.doors.get(r.id)?.target ?? 0,
          door: r.door,
          desk: r.type === 'Private' ? r.desk : null,
        }))
        : [],
      people: [...this.people.values()].map((p) => {
        const walking = layout ? p.update(now, layout) : false
        return { name: p.name, x: p.pos.x, z: p.pos.z, visible: p.visible, walking, bubble: walking ? null : p.bubble }
      }),
    }
  }

  dispose() {
    this.disposed = true
    this.renderer.setAnimationLoop(null)
    this.controls.dispose()
    for (const p of this.people.values()) p.dispose()
    this.people.clear()
    this.world?.dispose()
    this.renderer.dispose()
  }
}
