import type { Member, Presence, PresenceStatus } from '../../api/types'

export const STATUS_LABEL: Record<PresenceStatus, string> = {
  Available: 'Door open',
  Away: 'Away',
  Focus: 'Focusing',
  InMeeting: 'In a call',
  Offline: 'Offline',
}

/** How far the door swings open, in degrees. The door is the status. */
export const DOOR_ANGLE: Record<PresenceStatus, number> = {
  Available: 78,
  Away: 28,
  Focus: 0,
  InMeeting: 0,
  Offline: 0,
}

export function statusText(p: Presence | undefined): string {
  const status = p?.status ?? 'Offline'
  if (status === 'Focus' && p?.until) return `Focusing until ${formatTime(p.until)}`
  return STATUS_LABEL[status]
}

export function formatTime(iso: string, timeZone?: string): string {
  return new Date(iso).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit', timeZone })
}

export function localTime(member: Member, now = new Date()): string {
  try {
    return now.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit', timeZone: member.timeZone })
  } catch {
    return ''
  }
}

export function isNight(member: Member | undefined, now = new Date()): boolean {
  if (!member) return false
  try {
    const hour = Number(new Intl.DateTimeFormat('en-GB', { hour: 'numeric', hourCycle: 'h23', timeZone: member.timeZone }).format(now))
    return hour < 6 || hour >= 19
  } catch {
    return false
  }
}

export function initials(name: string): string {
  return name
    .split(/\s+/)
    .filter(Boolean)
    .slice(0, 2)
    .map((p) => p[0]!.toUpperCase())
    .join('')
}
