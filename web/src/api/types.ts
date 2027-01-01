export type PresenceStatus = 'Offline' | 'Available' | 'Focus' | 'InMeeting' | 'Away'
export type RoomType = 'Private' | 'Meeting' | 'Lounge'
export type KnockStatus = 'Pending' | 'Accepted' | 'Declined' | 'Snoozed' | 'Expired' | 'Cancelled'
export type KnockAnswer = 'Accept' | 'Decline' | 'InFiveMinutes'
export type ChannelType = 'Lounge' | 'Room' | 'Direct'
export type SlotType = 'Wall' | 'Floor' | 'Desk' | 'Window'
export type DecorCategory = 'Plants' | 'Library' | 'WallArt' | 'Furniture' | 'WindowView' | 'Personal'

export interface Member {
  id: string
  displayName: string
  email: string
  title: string | null
  avatarUrl: string | null
  timeZone: string
  isAdmin: boolean
  workStart: string
  workEnd: string
  /** An AI colleague (e.g. a ReachFits marketing employee): you chat with it instead of knocking. */
  isAgent?: boolean
  /** Where an AI colleague runs: 'reachfits' (answers at once) or 'paperclip' (replies on its ticket in its own time). */
  agentSource?: 'reachfits' | 'paperclip' | null
  /** Work days, 0 (Sunday) to 6 (Saturday). */
  workDays?: number[] | null
  /** Off: being online means being in the office. On: knocks follow the work hours. */
  useWorkHours?: boolean
}

export interface PaperclipCompany {
  id: string
  name: string
}

export interface PaperclipLink {
  baseUrl: string
  companyId: string
  companyName: string
  connectedAt: string
  agents: number
}

export interface PaperclipHireOptions {
  engines: { id: string; label: string }[]
  managers: { userId: string; name: string; title: string }[]
}

export interface PaperclipHireRequest {
  name: string
  title: string
  role: string
  reportsToUserId: string | null
  job: string
  engine: string
  monthlyBudget: number
}

export interface AgentChatLine {
  from: 'me' | 'agent'
  text: string
  at: string
}

/** What an AI colleague is doing. state: off, working, waiting_for_you, idle or unreachable. */
export interface AgentStatus {
  userId: string
  state: string
  activity: string
  drafts: number
  replies: number
  followUps: number
}

export interface DecorPlacement {
  itemKey: string
  slotType: SlotType
  slotIndex: number
  rotation: number
  variant: string | null
  assetId: string | null
  imageUrl: string | null
  linkUrl: string | null
  label: string | null
}

export interface Theme {
  wallColor: string
  wallpaper: string | null
  floorType: string
}

export interface Room {
  id: string
  type: RoomType
  name: string
  ownerUserId: string | null
  capacity: number
  x: number
  y: number
  width: number
  height: number
  doorClosed: boolean
  decorVersion: number
  theme: Theme
  decor: DecorPlacement[]
}

export interface Branding {
  companyName: string
  officeName: string
  logoAssetId: string | null
  logoUrl: string | null
  primaryColor: string
  wallColor: string
  backgroundColor: string
}

export interface Office {
  id: string
  name: string
  columns: number
  allowImageUploads: boolean
  branding: Branding
  rooms: Room[]
  members: Member[]
  agents: AgentStatus[]
}

export interface Presence {
  userId: string
  status: PresenceStatus
  until: string | null
}

export interface WorkTask {
  id: string
  title: string
  status: string | null
  projectId: string | null
  projectName: string | null
  url: string | null
  dueAt: string | null
}

export interface Knock {
  id: string
  fromUserId: string
  fromName: string
  toUserId: string
  toName: string
  reason: string | null
  status: KnockStatus
  queued: boolean
  createdAt: string
  ringsUntil: string | null
  snoozedUntil: string | null
  context: WorkTask[] | null
  note: string | null
}

export interface CallJoin {
  callId: string
  liveKitRoom: string
  serverUrl: string
  token: string
  title: string
  roomId: string | null
}

export interface Message {
  id: string
  channelType: ChannelType
  channelId: string
  senderId: string
  body: string
  createdAt: string
}

export interface Occupancy {
  roomId: string
  userIds: string[]
}

/** A knock as everyone on the floor sees it (no reason). Open while Pending or Snoozed. */
export interface DoorKnock {
  knockId: string
  fromUserId: string
  toUserId: string
  status: KnockStatus
  queued: boolean
}

export type GatheringKind = 'Coffee' | 'Meeting'

export interface GatheringInvite {
  id: string
  kind: GatheringKind
  organizerId: string
  organizerName: string
  roomId: string
  roomName: string
  topic: string | null
  /** Seconds before joining automatically; null = don't move this person automatically (they're busy). */
  autoJoinSeconds: number | null
  expiresAt: string
}

export interface GatheringStarted {
  id: string
  kind: GatheringKind
  join: CallJoin
  invited: string[]
  busy: string[]
  offline: string[]
}

export interface DoorBadge {
  userId: string
  text: string
  url: string | null
}

export interface CatalogItem {
  key: string
  category: DecorCategory
  name: string
  slotType: SlotType
  variants: string[]
  acceptsImage: boolean
  acceptsLink: boolean
  acceptsLabel: boolean
}

export const SLOT_COUNTS: Record<SlotType, number> = { Wall: 4, Floor: 6, Desk: 2, Window: 1 }

/** Direct-message channel id, built the same way as the server (sorted, no dashes). */
export function directChannelId(a: string, b: string): string {
  const [x, y] = [a, b].sort()
  return `${x.replace(/-/g, '')}-${y.replace(/-/g, '')}`
}
