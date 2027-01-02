import { lazy, Suspense, useEffect, useState } from 'react'
import { api, getToken, setToken } from './api/client'
import type { Member, Room } from './api/types'
import { ChatPanel } from './features/chat/ChatPanel'
import { BrandingDialog } from './features/branding/BrandingDialog'
import { applyBranding } from './features/branding/theme'
import { AgentChatDialog } from './features/agents/AgentChatDialog'
import { AgentsDialog } from './features/agents/AgentsDialog'
import { PeopleDialog } from './features/people/PeopleDialog'
import { DecorEditor } from './features/decor/DecorEditor'
import { CoffeeDialog, CupIcon, MeetingDialog, MeetingIcon } from './features/gather/GatherDialogs'
import { FloorPlan } from './features/floor/FloorPlan'
import { KnockDialog } from './features/knock/KnockDialog'
import { KnockTray } from './features/knock/KnockTray'
import { Notifications } from './features/notify/Notifications'
import { turnOffPush } from './features/notify/push'
import { LoginScreen } from './features/login/LoginScreen'
import { loadAuthConfig, resumeSignIn, signOut, SignInProblem, type AuthConfig } from './features/login/signIn'
import { StatusMenu } from './features/presence/StatusMenu'
import { OfficeProvider, useOffice } from './realtime/OfficeContext'

// LiveKit is large; load it only when a call starts.
const CallPanel = lazy(() => import('./features/call/CallPanel').then((m) => ({ default: m.CallPanel })))
// three.js is large too; load the 3D view only when someone switches to it.
const Office3D = lazy(() => import('./features/office3d/Office3D'))

type FloorView = 'plan' | '3d'
const VIEW_KEY = 'unifyri-office.view'

function savedView(): FloorView {
  try {
    return localStorage.getItem(VIEW_KEY) === '3d' ? '3d' : 'plan'
  } catch {
    return 'plan'
  }
}

export function App() {
  const [me, setMe] = useState<Member | null>(null)
  const [auth, setAuth] = useState<AuthConfig | null>(null)
  const [checking, setChecking] = useState(true)
  const [signInError, setSignInError] = useState<string | null>(null)

  useEffect(() => {
    void (async () => {
      const config = await loadAuthConfig()
      setAuth(config)
      try {
        await resumeSignIn(config)
      } catch (err) {
        setSignInError(err instanceof SignInProblem ? err.message : "Signing in didn't finish. Try again.")
      }
      if (getToken()) {
        try {
          setMe(await api.me())
        } catch (err) {
          setToken(null)
          if ((err as { status?: number }).status === 401 && config.authority)
            setSignInError("You're signed in, but this account isn't a member of the office yet. Ask an admin to add you.")
        }
      }
      setChecking(false)
    })()
  }, [])

  if (checking || !auth) return null
  if (!me) return <LoginScreen auth={auth} error={signInError} onSignedIn={setMe} />

  return (
    <OfficeProvider me={me}>
      <OfficeScreen onSignOut={async () => { await turnOffPush().catch(() => undefined); setMe(null); void signOut(auth) }} />
    </OfficeProvider>
  )
}

function OfficeScreen({ onSignOut }: { onSignOut: () => void | Promise<void> }) {
  const office = useOffice()
  const [knockTarget, setKnockTarget] = useState<string | null>(null)
  const [decorating, setDecorating] = useState<Room | null>(null)
  const [branding, setBranding] = useState(false)
  const [agentsOpen, setAgentsOpen] = useState(false)
  const [peopleOpen, setPeopleOpen] = useState(false)
  const [chatWith, setChatWith] = useState<string | null>(null)
  const [gather, setGather] = useState<'coffee' | 'meeting' | null>(null)
  const [view, setView] = useState<FloorView>(savedView)
  const chooseView = (v: FloorView) => {
    setView(v)
    try {
      localStorage.setItem(VIEW_KEY, v)
    } catch {
      // private browsing: the choice just isn't remembered
    }
  }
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
        {office.me.isAdmin && office.office && (
          <button className="btn btn-quiet" onClick={() => setPeopleOpen(true)}>People</button>
        )}
        {office.me.isAdmin && office.office && (
          <button className="btn btn-quiet" onClick={() => setAgentsOpen(true)}>AI colleagues</button>
        )}
        <StatusMenu />
        <button className="btn btn-quiet" onClick={() => void onSignOut()}>Sign out</button>
      </header>

      <main className="workspace">
        <div className="floor-area">
          <div className="view-switch" role="group" aria-label="How to show the office">
            <button className={`chip${view === 'plan' ? ' is-on' : ''}`} aria-pressed={view === 'plan'} onClick={() => chooseView('plan')}>Floor plan</button>
            <button className={`chip${view === '3d' ? ' is-on' : ''}`} aria-pressed={view === '3d'} onClick={() => chooseView('3d')}>3D view</button>
          </div>
          {view === '3d' && office.office ? (
            <Suspense fallback={<div className="floor-loading">Building the 3D office…</div>}>
              <Office3D onKnock={setKnockTarget} onDecorate={setDecorating} onChat={setChatWith} />
            </Suspense>
          ) : (
            <FloorPlan onKnock={setKnockTarget} onDecorate={setDecorating} onChat={setChatWith} />
          )}
        </div>
        <ChatPanel />
      </main>

      {office.call && (
        <Suspense fallback={null}>
          <CallPanel />
        </Suspense>
      )}
      <KnockTray />
      <Notifications />
      {knockTarget && <KnockDialog userId={knockTarget} onClose={() => setKnockTarget(null)} />}
      {decorating && <DecorEditor room={decorating} onClose={() => setDecorating(null)} />}
      {branding && <BrandingDialog onClose={() => setBranding(false)} />}
      {agentsOpen && <AgentsDialog onClose={() => setAgentsOpen(false)} />}
      {peopleOpen && <PeopleDialog onClose={() => setPeopleOpen(false)} />}
      {chatWith && <AgentChatDialog userId={chatWith} onClose={() => setChatWith(null)} />}
      {gather === 'coffee' && <CoffeeDialog onClose={() => setGather(null)} />}
      {gather === 'meeting' && <MeetingDialog onClose={() => setGather(null)} />}
    </div>
  )
}
