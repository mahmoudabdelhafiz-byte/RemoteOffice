import type { DoorKnock, Member, Room } from '../../api/types'
import type { Spot } from './route'

/**
 * Where each person should be right now, from live presence data: at their own desk, at someone's door,
 * inside someone's office, or seated in a meeting room or the lounge. Shared by the floor plan and the 3D view.
 */
export function desiredSpots({ rooms, members, floorKnocks, occupancy }: {
  rooms: Room[]
  members: Member[]
  floorKnocks: Record<string, DoorKnock>
  occupancy: Record<string, string[]>
}): Record<string, Spot> {
  const homeOf = new Map(rooms.filter((r) => r.type === 'Private' && r.ownerUserId).map((r) => [r.ownerUserId!, r.id]))
  const roomById = new Map(rooms.map((r) => [r.id, r]))
  const result: Record<string, Spot> = {}

  for (const member of members) {
    const home = homeOf.get(member.id)
    if (!home) continue
    result[member.id] = { kind: 'home', roomId: home }
  }
  for (const knock of Object.values(floorKnocks)) {
    const door = homeOf.get(knock.toUserId)
    if (door && result[knock.fromUserId]) result[knock.fromUserId] = { kind: 'door', roomId: door }
  }
  // Being in a room wins over standing at a door: an accepted knock moves the person inside.
  for (const [roomId, userIds] of Object.entries(occupancy)) {
    const room = roomById.get(roomId)
    if (!room) continue
    for (const userId of userIds) {
      if (!result[userId]) continue
      result[userId] = { kind: room.type === 'Private' ? 'inside' : 'seat', roomId }
    }
  }
  return result
}

/** Which seat each person takes in the room they're in: the order they came in. */
export function seatIndexes(occupancy: Record<string, string[]>): Record<string, number> {
  const result: Record<string, number> = {}
  for (const userIds of Object.values(occupancy)) userIds.forEach((id, i) => (result[id] = i))
  return result
}
