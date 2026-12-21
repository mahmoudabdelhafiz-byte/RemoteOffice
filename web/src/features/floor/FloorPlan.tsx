import { useState } from 'react'
import type { Room } from '../../api/types'
import { useOffice } from '../../realtime/OfficeContext'
import { WalkLayer } from '../walk/WalkLayer'
import { RoomTile } from './RoomTile'

export function FloorPlan({ onKnock, onDecorate, onChat }: { onKnock: (userId: string) => void; onDecorate: (room: Room) => void; onChat: (userId: string) => void }) {
  const { office } = useOffice()
  // A state ref (not useRef) so the walking layer re-measures once the floor element exists.
  const [floorEl, setFloorEl] = useState<HTMLElement | null>(null)
  if (!office) return <div className="floor-loading">Laying out the floor…</div>

  return (
    <section ref={setFloorEl} className="floor" aria-label={`${office.name} floor plan`} style={{ gridTemplateColumns: `repeat(${office.columns}, minmax(0, 1fr))` }}>
      <div className="floor-sign">
        {office.branding.logoUrl && <img src={office.branding.logoUrl} alt="" />}
        <div>
          <strong>{office.branding.companyName}</strong>
          <span>{office.branding.officeName}</span>
        </div>
      </div>
      {office.rooms.map((room) => (
        <RoomTile key={room.id} room={room} onKnock={onKnock} onDecorate={onDecorate} onChat={onChat} />
      ))}
      <WalkLayer floor={floorEl} />
    </section>
  )
}
