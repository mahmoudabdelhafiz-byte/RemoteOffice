import type { PresenceStatus } from '../../api/types'
import { DOOR_ANGLE } from '../presence/status'

/**
 * The door in a room's bottom wall, drawn like an architectural plan: a leaf and its swing arc.
 * How far it's open shows the owner's status.
 */
export function Door({ status, knocking }: { status: PresenceStatus; knocking?: boolean }) {
  const angle = DOOR_ANGLE[status]
  const leaf = 34
  const rad = (angle * Math.PI) / 180
  const tipX = leaf * Math.cos(rad)
  const tipY = -leaf * Math.sin(rad)
  return (
    <svg className={`door door-${status}${knocking ? ' is-knocking' : ''}`} viewBox="-4 -40 48 46" aria-hidden="true">
      {/* opening in the wall */}
      <rect x="0" y="-3" width={leaf} height="6" className="door-gap" />
      {angle > 0 && <path d={`M${leaf} 0 A${leaf} ${leaf} 0 0 0 ${tipX} ${tipY}`} className="door-arc" />}
      <line x1="0" y1="0" x2={tipX} y2={tipY} className="door-leaf" />
      <circle cx="0" cy="0" r="2.2" className="door-hinge" />
    </svg>
  )
}
