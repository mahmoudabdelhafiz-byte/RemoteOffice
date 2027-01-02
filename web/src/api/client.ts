import type { AgentChatLine, AgentStatus, PaperclipCompany, PaperclipHireOptions, PaperclipHireRequest, PaperclipLink, Branding, CatalogItem, ChannelType, DecorPlacement, Member, Message, Office, Room, Theme, WorkTask } from './types'

const TOKEN_KEY = 'unifyri-office.token'

export function getToken(): string | null {
  try {
    return localStorage.getItem(TOKEN_KEY)
  } catch {
    return null
  }
}

export function setToken(token: string | null) {
  try {
    if (token) localStorage.setItem(TOKEN_KEY, token)
    else localStorage.removeItem(TOKEN_KEY)
  } catch {
    /* storage can be unavailable (private mode); the session then lasts until reload */
  }
}

export class ApiError extends Error {
  readonly status: number
  constructor(status: number, message: string) {
    super(message)
    this.status = status
  }
}

async function request<T>(path: string, init: RequestInit = {}): Promise<T> {
  const headers = new Headers(init.headers)
  const token = getToken()
  if (token) headers.set('Authorization', `Bearer ${token}`)
  if (init.body && !(init.body instanceof FormData)) headers.set('Content-Type', 'application/json')

  const res = await fetch(path, { ...init, headers })
  if (!res.ok) {
    let message = res.statusText
    try {
      const body = await res.json()
      message =
        (body?.errors && Object.values(body.errors).flat().join(' ')) || body?.detail || body?.title || (typeof body === 'string' ? body : message)
    } catch {
      /* keep the status text */
    }
    throw new ApiError(res.status, message)
  }
  if (res.status === 204) return undefined as T
  return res.json() as Promise<T>
}

export const api = {
  devLogin: (email: string) =>
    request<{ token: string; user: Member }>('/api/auth/dev-login', { method: 'POST', body: JSON.stringify({ email }) }),
  me: () => request<Member>('/api/me'),
  pushKey: () => request<{ enabled: boolean; publicKey: string }>('/api/push/key'),
  pushSubscribe: (sub: PushSubscriptionJSON) => request<void>('/api/push/subscriptions', { method: 'POST', body: JSON.stringify(sub) }),
  pushUnsubscribe: (endpoint: string) =>
    request<void>('/api/push/subscriptions', { method: 'DELETE', body: JSON.stringify({ endpoint }) }),
  office: () => request<Office>('/api/office'),
  work: (userId: string) => request<WorkTask[]>(`/api/users/${userId}/work`),
  chat: (channel: ChannelType, target?: string, before?: string) => {
    const q = new URLSearchParams({ channel })
    if (target) q.set('target', target)
    if (before) q.set('before', before)
    return request<Message[]>(`/api/chat?${q}`)
  },
  catalog: () => request<CatalogItem[]>('/api/decor/catalog'),
  room: (roomId: string) => request<Room>(`/api/rooms/${roomId}/decor`),
  saveDecor: (roomId: string, theme: Theme, items: DecorPlacement[]) =>
    request<Room>(`/api/rooms/${roomId}/decor`, { method: 'PUT', body: JSON.stringify({ theme, items }) }),
  saveBranding: (b: Omit<Branding, 'logoUrl'>) =>
    request<Branding>('/api/admin/branding', { method: 'PUT', body: JSON.stringify(b) }),
  addAgent: (a: { displayName: string; title: string; baseUrl: string; apiKey: string }) =>
    request<Member>('/api/admin/agents', { method: 'POST', body: JSON.stringify(a) }),
  removeAgent: (userId: string) => request<void>(`/api/admin/agents/${userId}`, { method: 'DELETE' }),
  chatWithAgent: (userId: string, message: string) =>
    request<{ reply: string | null; status: AgentStatus | null; pending: boolean }>(`/api/agents/${userId}/chat`, { method: 'POST', body: JSON.stringify({ message }) }),
  agentMessages: (userId: string) => request<AgentChatLine[]>(`/api/agents/${userId}/messages`),
  paperclipCompanies: (c: { baseUrl: string; apiKey: string }) =>
    request<PaperclipCompany[]>('/api/admin/paperclip/companies', { method: 'POST', body: JSON.stringify(c) }),
  paperclipLink: async (): Promise<PaperclipLink | null> => {
    try {
      return await request<PaperclipLink>('/api/admin/paperclip')
    } catch (err) {
      if (err instanceof ApiError && err.status === 404) return null
      throw err
    }
  },
  connectPaperclip: (c: { baseUrl: string; apiKey: string; companyId: string }) =>
    request<PaperclipLink>('/api/admin/paperclip', { method: 'PUT', body: JSON.stringify(c) }),
  disconnectPaperclip: () => request<void>('/api/admin/paperclip', { method: 'DELETE' }),
  pausePaperclipAgent: (userId: string) => request<void>(`/api/admin/paperclip/agents/${userId}/pause`, { method: 'POST' }),
  resumePaperclipAgent: (userId: string) => request<void>(`/api/admin/paperclip/agents/${userId}/resume`, { method: 'POST' }),
  setWorkHours: (h: { enabled: boolean; start: string; end: string; days: number[] }) =>
    request<void>('/api/me/work-hours', { method: 'PUT', body: JSON.stringify(h) }),
  addMember: (m: { email: string; name: string; title: string; timeZone: string }) =>
    request<{ id: string; email: string; displayName: string }>('/api/admin/members', { method: 'POST', body: JSON.stringify(m) }),
  removeMember: (userId: string) => request<void>(`/api/admin/members/${userId}`, { method: 'DELETE' }),
  paperclipHireOptions: () => request<PaperclipHireOptions>('/api/admin/paperclip/hire-options'),
  hirePaperclipAgent: (hire: PaperclipHireRequest) =>
    request<{ userId: string | null; status: 'hired' | 'waiting_approval' }>('/api/admin/paperclip/agents', { method: 'POST', body: JSON.stringify(hire) }),
  paperclipJob: (userId: string) => request<{ text: string; editable: boolean }>(`/api/admin/paperclip/agents/${userId}/job`),
  setPaperclipJob: (userId: string, text: string) =>
    request<void>(`/api/admin/paperclip/agents/${userId}/job`, { method: 'PUT', body: JSON.stringify({ text }) }),
  givePaperclipTask: (userId: string, title: string) =>
    request<{ id: string; identifier: string; title: string }>(`/api/paperclip/agents/${userId}/tasks`, { method: 'POST', body: JSON.stringify({ title }) }),
  uploadImage: (file: File) => {
    const form = new FormData()
    form.append('file', file)
    return request<{ id: string; url: string }>('/api/assets', { method: 'POST', body: form })
  },
}
