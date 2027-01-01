import { HubConnection, HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr'
import { createContext, useCallback, useContext, useEffect, useMemo, useReducer, useRef, type ReactNode } from 'react'
import { api, getToken } from '../api/client'
import type {
  AgentStatus, Branding, CallJoin, ChannelType, DoorBadge, DoorKnock, GatheringInvite, GatheringStarted, Knock, KnockAnswer, Member, Message, Occupancy, Office, Presence, PresenceStatus, Room,
} from '../api/types'

export interface Notice {
  id: number
  text: string
  tone: 'info' | 'good' | 'bad'
}

interface State {
  me: Member
  office: Office | null
  connected: boolean
  presence: Record<string, Presence>
  occupancy: Record<string, string[]>
  /** Open knocks in the whole office, keyed by knock id: who is standing at whose door. */
  floorKnocks: Record<string, DoorKnock>
  incoming: Knock[]
  /** Coffee time and meeting invitations waiting for an answer. */
  invites: GatheringInvite[]
  outgoing: Knock | null
  call: CallJoin | null
  /** Messages keyed by channel id, oldest first. */
  messages: Record<string, Message[]>
  unread: Record<string, number>
  badges: Record<string, DoorBadge>
  notices: Notice[]
}

type Action =
  | { type: 'office'; office: Office }
  | { type: 'room'; room: Room }
  | { type: 'branding'; branding: Branding }
  | { type: 'connected'; value: boolean }
  | { type: 'state'; presence: Presence[]; occupancy: Occupancy[]; knocks: DoorKnock[] }
  | { type: 'doorKnock'; knock: DoorKnock }
  | { type: 'presence'; presence: Presence }
  | { type: 'occupancy'; occupancy: Occupancy }
  | { type: 'knockIn'; knock: Knock }
  | { type: 'knockClosed'; knock: Knock }
  | { type: 'outgoing'; knock: Knock | null }
  | { type: 'invite'; invite: GatheringInvite }
  | { type: 'inviteDone'; id: string }
  | { type: 'call'; call: CallJoin | null }
  | { type: 'history'; channelId: string; messages: Message[] }
  | { type: 'message'; message: Message; mine: boolean }
  | { type: 'read'; channelId: string }
  | { type: 'badge'; badge: DoorBadge }
  | { type: 'agent'; status: AgentStatus }
  | { type: 'notice'; notice: Notice }
  | { type: 'dismiss'; id: number }

function reducer(s: State, a: Action): State {
  switch (a.type) {
    case 'office':
      return { ...s, office: a.office }
    case 'agent':
      return s.office
        ? { ...s, office: { ...s.office, agents: [...(s.office.agents ?? []).filter((x) => x.userId !== a.status.userId), a.status] } }
        : s
    case 'branding':
      return s.office ? { ...s, office: { ...s.office, name: a.branding.officeName, branding: a.branding } } : s
    case 'room':
      return s.office ? { ...s, office: { ...s.office, rooms: s.office.rooms.map((r) => (r.id === a.room.id ? a.room : r)) } } : s
    case 'connected':
      return { ...s, connected: a.value }
    case 'state':
      return {
        ...s,
        presence: Object.fromEntries(a.presence.map((p) => [p.userId, p])),
        occupancy: Object.fromEntries(a.occupancy.map((o) => [o.roomId, o.userIds])),
        floorKnocks: Object.fromEntries(a.knocks.map((k) => [k.knockId, k])),
      }
    case 'doorKnock': {
      const open = a.knock.status === 'Pending' || a.knock.status === 'Snoozed'
      const next = { ...s.floorKnocks }
      if (open) next[a.knock.knockId] = a.knock
      else delete next[a.knock.knockId]
      return { ...s, floorKnocks: next }
    }
    case 'presence':
      return { ...s, presence: { ...s.presence, [a.presence.userId]: a.presence } }
    case 'occupancy':
      return { ...s, occupancy: { ...s.occupancy, [a.occupancy.roomId]: a.occupancy.userIds } }
    case 'knockIn':
      return { ...s, incoming: [...s.incoming.filter((k) => k.id !== a.knock.id), a.knock] }
    case 'knockClosed':
      return {
        ...s,
        incoming: s.incoming.filter((k) => k.id !== a.knock.id),
        outgoing: s.outgoing?.id === a.knock.id ? null : s.outgoing,
      }
    case 'outgoing':
      return { ...s, outgoing: a.knock }
    case 'invite':
      return { ...s, invites: [...s.invites.filter((i) => i.id !== a.invite.id), a.invite] }
    case 'inviteDone':
      return { ...s, invites: s.invites.filter((i) => i.id !== a.id) }
    case 'call':
      return { ...s, call: a.call }
    case 'history': {
      const existing = s.messages[a.channelId] ?? []
      const ids = new Set(existing.map((m) => m.id))
      const merged = [...a.messages.filter((m) => !ids.has(m.id)), ...existing].sort((x, y) => x.createdAt.localeCompare(y.createdAt))
      return { ...s, messages: { ...s.messages, [a.channelId]: merged } }
    }
    case 'message': {
      const list = s.messages[a.message.channelId] ?? []
      if (list.some((m) => m.id === a.message.id)) return s
      return {
        ...s,
        messages: { ...s.messages, [a.message.channelId]: [...list, a.message] },
        unread: a.mine ? s.unread : { ...s.unread, [a.message.channelId]: (s.unread[a.message.channelId] ?? 0) + 1 },
      }
    }
    case 'read':
      return { ...s, unread: { ...s.unread, [a.channelId]: 0 } }
    case 'badge':
      return { ...s, badges: { ...s.badges, [a.badge.userId]: a.badge } }
    case 'notice':
      return { ...s, notices: [...s.notices.slice(-3), a.notice] }
    case 'dismiss':
      return { ...s, notices: s.notices.filter((n) => n.id !== a.id) }
  }
}

interface OfficeApi extends State {
  statusOf: (userId: string) => PresenceStatus
  member: (userId: string) => Member | undefined
  /** What an AI colleague is doing (undefined for people). */
  agentStatus: (userId: string) => AgentStatus | undefined
  setStatus: (status: PresenceStatus, minutes?: number) => Promise<void>
  knock: (toUserId: string, reason: string) => Promise<void>
  cancelKnock: () => Promise<void>
  answer: (knockId: string, answer: KnockAnswer) => Promise<void>
  enterRoom: (roomId: string) => Promise<void>
  leaveCall: () => Promise<void>
  send: (channel: ChannelType, target: string | null, body: string) => Promise<void>
  loadHistory: (channel: ChannelType, channelId: string, target?: string) => Promise<void>
  markRead: (channelId: string) => void
  roomUpdated: (room: Room) => void
  brandingUpdated: (branding: Branding) => void
  startCoffee: () => Promise<boolean>
  startMeeting: (roomId: string, userIds: string[], topic: string) => Promise<boolean>
  joinGathering: (id: string) => Promise<void>
  declineGathering: (id: string) => Promise<void>
  notify: (text: string, tone?: Notice['tone']) => void
  dismiss: (id: number) => void
}

const Ctx = createContext<OfficeApi | null>(null)

export function useOffice(): OfficeApi {
  const value = useContext(Ctx)
  if (!value) throw new Error('useOffice must be used inside <OfficeProvider>')
  return value
}

let noticeId = 0

function gatheringSummary(g: GatheringStarted, name: (id: string) => string | undefined): string {
  const what = g.kind === 'Coffee' ? 'Coffee time' : 'Meeting'
  const parts = [`${what}: ${g.invited.length + g.busy.length} invited.`]
  if (g.busy.length) parts.push(`${g.busy.map((id) => name(id) ?? 'Someone').join(', ')} ${g.busy.length === 1 ? 'is' : 'are'} busy and will join when ready.`)
  if (g.offline.length && g.kind === 'Meeting') parts.push(`${g.offline.length} offline got a message.`)
  if (!g.invited.length && !g.busy.length) return `${what}: nobody else is online right now.`
  return parts.join(' ')
}

export function OfficeProvider({ me, children }: { me: Member; children: ReactNode }) {
  const [state, dispatch] = useReducer(reducer, {
    me, office: null, connected: false, presence: {}, occupancy: {}, floorKnocks: {}, incoming: [], invites: [], outgoing: null, call: null,
    messages: {}, unread: {}, badges: {}, notices: [],
  })
  const hubRef = useRef<HubConnection | null>(null)
  const callRef = useRef<CallJoin | null>(null)
  callRef.current = state.call

  const notify = useCallback((text: string, tone: Notice['tone'] = 'info') => {
    const id = ++noticeId
    dispatch({ type: 'notice', notice: { id, text, tone } })
    window.setTimeout(() => dispatch({ type: 'dismiss', id }), 6000)
  }, [])

  // Connect once and keep the connection for the whole session.
  useEffect(() => {
    let disposed = false
    const hub = new HubConnectionBuilder()
      .withUrl('/hubs/office', { accessTokenFactory: () => getToken() ?? '' })
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Warning)
      .build()
    hubRef.current = hub

    hub.on('PresenceChanged', (p: Presence) => dispatch({ type: 'presence', presence: p }))
    hub.on('RoomOccupancyChanged', (o: Occupancy) => dispatch({ type: 'occupancy', occupancy: o }))
    hub.on('KnockReceived', (k: Knock) => dispatch({ type: 'knockIn', knock: k }))
    // Outside your work hours: a quiet card (no ring) that you may still answer
    hub.on('KnockWaiting', (k: Knock) => dispatch({ type: 'knockIn', knock: k }))
    hub.on('KnockClosed', (k: Knock) => dispatch({ type: 'knockClosed', knock: k }))
    hub.on('KnockAnswered', (k: Knock) => {
      const finished = k.status !== 'Pending' && k.status !== 'Snoozed'
      dispatch({ type: 'outgoing', knock: finished ? null : k })
      if (k.note) notify(k.note, k.status === 'Accepted' ? 'good' : k.status === 'Declined' || k.status === 'Expired' ? 'bad' : 'info')
    })
    hub.on('CallReady', (c: CallJoin) => dispatch({ type: 'call', call: c }))
    hub.on('MessageCreated', (m: Message) => dispatch({ type: 'message', message: m, mine: m.senderId === me.id }))
    hub.on('DoorBadge', (b: DoorBadge) => dispatch({ type: 'badge', badge: b }))
    hub.on('DoorKnock', (k: DoorKnock) => dispatch({ type: 'doorKnock', knock: k }))
    hub.on('BrandingChanged', (b: Branding) => dispatch({ type: 'branding', branding: b }))
    hub.on('AgentStatusChanged', (st: AgentStatus) => dispatch({ type: 'agent', status: st }))
    // Someone added or removed an AI colleague: load the office again (new member, new room).
    hub.on('OfficeChanged', () => {
      api.office().then((o) => !disposed && dispatch({ type: 'office', office: o })).catch(() => undefined)
    })
    hub.on('GatheringInvite', (i: GatheringInvite) => dispatch({ type: 'invite', invite: i }))
    hub.on('GatheringDeclined', (_id: string, _userId: string, name: string) => notify(`${name} can't join right now.`))
    hub.on('RoomDecorChanged', async (roomId: string) => {
      try {
        dispatch({ type: 'room', room: await api.room(roomId) })
      } catch {
        /* the next full load will pick it up */
      }
    })

    const sync = async () => {
      const s = await hub.invoke<{ presence: Presence[]; occupancy: Occupancy[]; knocks: DoorKnock[] }>('GetState')
      dispatch({ type: 'state', presence: s.presence, occupancy: s.occupancy, knocks: s.knocks })
      dispatch({ type: 'connected', value: true })
    }
    hub.onreconnecting(() => dispatch({ type: 'connected', value: false }))
    hub.onreconnected(() => void sync())
    hub.onclose(() => dispatch({ type: 'connected', value: false }))

    api.office().then((o) => !disposed && dispatch({ type: 'office', office: o })).catch((e) => notify(`Couldn't load the office: ${e.message}`, 'bad'))
    // Start on the next tick: React's development mode mounts, unmounts and remounts once, and starting
    // straight away would begin a connection only to cancel it mid-handshake.
    const startTimer = window.setTimeout(() => {
      hub.start().then(sync).catch((e) => !disposed && notify(`Couldn't connect: ${e.message}`, 'bad'))
    }, 0)

    return () => {
      disposed = true
      window.clearTimeout(startTimer)
      void hub.stop()
    }
  }, [me.id, notify])

  // Tell the server we're still here (at most once a minute) so idle members show as Away.
  useEffect(() => {
    let last = 0
    const onActivity = () => {
      const now = Date.now()
      if (now - last < 60_000) return
      last = now
      const hub = hubRef.current
      if (hub?.state === HubConnectionState.Connected) void hub.invoke('Activity').catch(() => {})
    }
    const events = ['mousemove', 'keydown', 'pointerdown', 'focus'] as const
    events.forEach((e) => window.addEventListener(e, onActivity, { passive: true }))
    return () => events.forEach((e) => window.removeEventListener(e, onActivity))
  }, [])

  const invoke = useCallback(
    async <T,>(method: string, ...args: unknown[]): Promise<T | undefined> => {
      const hub = hubRef.current
      if (!hub || hub.state !== HubConnectionState.Connected) {
        notify('Not connected. Trying to reconnect…', 'bad')
        return undefined
      }
      try {
        return await hub.invoke<T>(method, ...args)
      } catch (e) {
        // HubException text from the server is written for people; strip the transport prefix.
        const text = e instanceof Error ? e.message.replace(/^.*HubException:\s*/, '') : String(e)
        notify(text, 'bad')
        return undefined
      }
    },
    [notify],
  )

  const value = useMemo<OfficeApi>(() => {
    const members = new Map(state.office?.members.map((m) => [m.id, m]))
    return {
      ...state,
      statusOf: (id) => state.presence[id]?.status ?? 'Offline',
      member: (id) => members.get(id),
      agentStatus: (id) => state.office?.agents?.find((a) => a.userId === id),
      setStatus: async (status, minutes) => {
        await invoke('SetStatus', status, minutes ?? null)
      },
      knock: async (toUserId, reason) => {
        const k = await invoke<Knock>('Knock', toUserId, reason || null)
        if (!k) return
        const open = k.status === 'Pending' || k.status === 'Snoozed'
        dispatch({ type: 'outgoing', knock: open ? k : null })
        if (k.note) notify(k.note, open ? 'info' : 'bad')
      },
      cancelKnock: async () => {
        if (!state.outgoing) return
        await invoke('CancelKnock', state.outgoing.id)
        dispatch({ type: 'outgoing', knock: null })
      },
      answer: async (knockId, answer) => {
        await invoke('AnswerKnock', knockId, answer)
        dispatch({ type: 'knockClosed', knock: { id: knockId } as Knock })
      },
      enterRoom: async (roomId) => {
        const join = await invoke<CallJoin>('EnterRoom', roomId)
        if (join) dispatch({ type: 'call', call: join })
      },
      leaveCall: async () => {
        const call = callRef.current
        dispatch({ type: 'call', call: null })
        if (call) await invoke('LeaveCall', call.callId)
      },
      send: async (channel, target, body) => {
        const m = await invoke<Message>('SendMessage', channel, target ?? '00000000-0000-0000-0000-000000000000', body)
        if (m) dispatch({ type: 'message', message: m, mine: true })
      },
      loadHistory: async (channel, channelId, target) => {
        try {
          const list = await api.chat(channel, target)
          dispatch({ type: 'history', channelId, messages: list })
        } catch (e) {
          notify(`Couldn't load messages: ${(e as Error).message}`, 'bad')
        }
      },
      markRead: (channelId) => dispatch({ type: 'read', channelId }),
      roomUpdated: (room) => dispatch({ type: 'room', room }),
      brandingUpdated: (branding) => dispatch({ type: 'branding', branding }),
      startCoffee: async () => {
        const started = await invoke<GatheringStarted>('StartCoffeeTime')
        if (!started) return false
        dispatch({ type: 'call', call: started.join })
        notify(gatheringSummary(started, (id) => members.get(id)?.displayName), 'good')
        return true
      },
      startMeeting: async (roomId, userIds, topic) => {
        const started = await invoke<GatheringStarted>('StartMeeting', roomId, userIds, topic || null)
        if (!started) return false
        dispatch({ type: 'call', call: started.join })
        notify(gatheringSummary(started, (id) => members.get(id)?.displayName), 'good')
        return true
      },
      joinGathering: async (id) => {
        dispatch({ type: 'inviteDone', id })
        const join = await invoke<CallJoin>('JoinGathering', id)
        if (join) dispatch({ type: 'call', call: join })
      },
      declineGathering: async (id) => {
        dispatch({ type: 'inviteDone', id })
        await invoke('DeclineGathering', id)
      },
      notify,
      dismiss: (id) => dispatch({ type: 'dismiss', id }),
    }
  }, [state, invoke, notify])

  return <Ctx.Provider value={value}>{children}</Ctx.Provider>
}
