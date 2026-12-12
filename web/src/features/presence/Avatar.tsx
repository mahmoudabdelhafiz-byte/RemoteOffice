import type { Member, PresenceStatus } from '../../api/types'
import { initials } from './status'

export function Avatar({ member, status, size = 28 }: { member: Member | undefined; status?: PresenceStatus; size?: number }) {
  const name = member?.displayName ?? '?'
  return (
    <span className={`avatar${status ? ` status-${status}` : ''}`} style={{ width: size, height: size, fontSize: size * 0.4 }} title={name}>
      {member?.avatarUrl ? <img src={member.avatarUrl} alt="" /> : initials(name)}
    </span>
  )
}
