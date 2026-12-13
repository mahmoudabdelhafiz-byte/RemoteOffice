import { lazy, Suspense, useEffect, useState } from 'react'
import { api, getToken, setToken } from './api/client'
import type { Member, Room } from './api/types'
import { ChatPanel } from './features/chat/ChatPanel'
import { BrandingDialog } from './features/branding/BrandingDialog'
import { applyBranding } from './features/branding/theme'
import { DecorEditor } from './features/decor/DecorEditor'
import { CoffeeDialog, CupIcon, MeetingDialog, MeetingIcon } from './features/gather/GatherDialogs'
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
  const [branding, setBranding] = useState(false)
  const [gather, setGather] = useState<'coffee' | 'meeting' | null>(null)
  const brand = office.office?.branding

  useEffect(() => {
    if (brand) applyBranding(brand)
  }, [brand])

  return (
    <div className={`app${office.call ? ' has-call' : ''}`}>
      <header className="topbar">
        <div className="brand">
          {brand?.logoUrl ? <img className="brand-logo" src={brand.logoUrl} alt="" /> : <span className="brand-mark" aria-hidden="true" />}
          <span className="brand-names">
            <strong>{brand?.companyName ?? 'Office'}</strong>
            {brand && <span>{brand.officeName}</span>}
          </span>
          {!office.connected && <span className="offline-pill">Reconnecting…</span>}
        </div>
        {office.office && (
          <div className="gather-buttons">
            <button className="btn btn-gather" onClick={() => setGather('coffee')}><CupIcon /> Coffee time</button>
            <button className="btn btn-gather" onClick={() => setGather('meeting')}><MeetingIcon /> Start meeting</button>
          </div>
        )}
        {office.me.isAdmin && office.office && (
          <button className="btn btn-quiet" onClick={() => setBranding(true)}>Company look</button>
        )}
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
      {branding && <BrandingDialog onClose={() => setBranding(false)} />}
      {gather === 'coffee' && <CoffeeDialog onClose={() => setGather(null)} />}
      {gather === 'meeting' && <MeetingDialog onClose={() => setGather(null)} />}
    </div>
  )
}
