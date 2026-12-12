import { lazy, Suspense, useEffect, useState } from 'react'
import { api, getToken, setToken } from './api/client'
import type { Member, Room } from './api/types'
import { ChatPanel } from './features/chat/ChatPanel'
import { DecorEditor } from './features/decor/DecorEditor'
import { FloorPlan } from './features/floor/FloorPlan'
import { KnockDialog } from './features/knock/KnockDialog'
import { KnockTray } from './features/knock/KnockTray'
import { LoginScreen } from './features/login/LoginScreen'
import { StatusMenu } from './features/presence/StatusMenu'
import { OfficeProvider, useOffice } from './realtime/OfficeContext'

// LiveKit is large; load it only when a call starts.
const CallPanel = lazy(() => import('./features/call/CallPanel').then((m) => ({ default: m.CallPanel })))

export function App() {
  const [me, setMe] = useState<Member | null>(null)
  const [checking, setChecking] = useState(() => !!getToken())

  useEffect(() => {
    if (!getToken()) return
    api.me().then(setMe).catch(() => setToken(null)).finally(() => setChecking(false))
  }, [])

  if (checking) return null
  if (!me) return <LoginScreen onSignedIn={setMe} />

  return (
    <OfficeProvider me={me}>
      <OfficeScreen onSignOut={() => { setToken(null); setMe(null) }} />
    </OfficeProvider>
  )
}

function OfficeScreen({ onSignOut }: { onSignOut: () => void }) {
  const office = useOffice()
  const [knockTarget, setKnockTarget] = useState<string | null>(null)
  const [decorating, setDecorating] = useState<Room | null>(null)

  return (
    <div className={`app${office.call ? ' has-call' : ''}`}>
      <header className="topbar">
        <div className="brand">
          <span className="brand-mark" aria-hidden="true" />
          <span>{office.office?.name ?? 'Office'}</span>
          {!office.connected && <span className="offline-pill">Reconnecting…</span>}
        </div>
        <StatusMenu />
        <button className="btn btn-quiet" onClick={onSignOut}>Sign out</button>
      </header>

      <main className="workspace">
        <FloorPlan onKnock={setKnockTarget} onDecorate={setDecorating} />
        <ChatPanel />
      </main>

      {office.call && (
        <Suspense fallback={null}>
          <CallPanel />
        </Suspense>
      )}
      <KnockTray />
      {knockTarget && <KnockDialog userId={knockTarget} onClose={() => setKnockTarget(null)} />}
      {decorating && <DecorEditor room={decorating} onClose={() => setDecorating(null)} />}
    </div>
  )
}
