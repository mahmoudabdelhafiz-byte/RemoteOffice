import type { Room } from '../../api/types'
import { useOffice } from '../../realtime/OfficeContext'
import { RoomTile } from './RoomTile'

export function FloorPlan({ onKnock, onDecorate }: { onKnock: (userId: string) => void; onDecorate: (room: Room) => void }) {
  const { office } = useOffice()
  if (!office) return <div className="floor-loading">Laying out the floor…</div>

  return (
    <section className="floor" aria-label={`${office.name} floor plan`} style={{ gridTemplateColumns: `repeat(${office.columns}, minmax(0, 1fr))` }}>
      {office.rooms.map((room) => (
        <RoomTile key={room.id} room={room} onKnock={onKnock} onDecorate={onDecorate} />
      ))}
    </section>
  )
}
