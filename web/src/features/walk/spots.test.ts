import { describe, expect, it } from 'vitest'
import type { DoorKnock, Member, Room } from '../../api/types'
import { desiredSpots, seatIndexes } from './spots'

const member = (id: string): Member => ({
  id, displayName: id, email: `${id}@demo.local`, title: null, avatarUrl: null, timeZone: 'UTC', isAdmin: false, workStart: '09:00', workEnd: '17:00',
})
const room = (id: string, type: Room['type'], owner: string | null = null): Room => ({
  id, type, name: id, ownerUserId: owner, capacity: 6, x: 0, y: 0, width: 1, height: 1, doorClosed: false, decorVersion: 0,
  theme: { wallColor: '#fff', wallpaper: null, floorType: 'wood' }, decor: [],
})

const rooms = [room('o-sara', 'Private', 'sara'), room('o-omar', 'Private', 'omar'), room('lounge', 'Lounge')]
const members = ['sara', 'omar', 'guest'].map(member)
const knock = (from: string, to: string): DoorKnock => ({ knockId: `${from}-${to}`, fromUserId: from, toUserId: to, status: 'Pending', queued: false })

describe('where people should be', () => {
  it('puts everyone with an office at home, and leaves out people without one', () => {
    const spots = desiredSpots({ rooms, members, floorKnocks: {}, occupancy: {} })
    expect(spots).toEqual({ sara: { kind: 'home', roomId: 'o-sara' }, omar: { kind: 'home', roomId: 'o-omar' } })
  })

  it('puts a knocker at the other person’s door', () => {
    const spots = desiredSpots({ rooms, members, floorKnocks: { k: knock('sara', 'omar') }, occupancy: {} })
    expect(spots.sara).toEqual({ kind: 'door', roomId: 'o-omar' })
  })

  it('being in a room wins over standing at a door', () => {
    const spots = desiredSpots({ rooms, members, floorKnocks: { k: knock('sara', 'omar') }, occupancy: { 'o-omar': ['omar', 'sara'] } })
    expect(spots.sara).toEqual({ kind: 'inside', roomId: 'o-omar' })
    expect(spots.omar).toEqual({ kind: 'inside', roomId: 'o-omar' })
  })

  it('seats people in shared rooms', () => {
    const spots = desiredSpots({ rooms, members, floorKnocks: {}, occupancy: { lounge: ['omar'] } })
    expect(spots.omar).toEqual({ kind: 'seat', roomId: 'lounge' })
  })

  it('gives each person in a shared room their own seat, in the order they came in', () => {
    expect(seatIndexes({ lounge: ['omar', 'sara'], 'o-omar': ['karim'] })).toEqual({ omar: 0, sara: 1, karim: 0 })
  })
})
