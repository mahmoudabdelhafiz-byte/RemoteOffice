import { UserManager, WebStorageStateStore } from 'oidc-client-ts'
import { setToken } from '../../api/client'

/** Which sign-in this server uses (GET /api/auth/config). */
export interface AuthConfig {
  devLogin: boolean
  authority: string | null
  clientId: string | null
  scope: string
  /** Unifyri's page that signs someone in from Unifyri, when set up. */
  unifyriLoginUrl: string | null
}

/** Why a sign-in from Unifyri didn't work, in words for the login screen. */
export class SignInProblem extends Error {}

const CALLBACK_PATH = '/auth/callback'
/** Where Unifyri sends people with a pass: /auth/unifyri#token=<pass>. */
export const UNIFYRI_PATH = '/auth/unifyri'
let manager: UserManager | null = null

export async function loadAuthConfig(): Promise<AuthConfig> {
  try {
    const res = await fetch('/api/auth/config')
    if (res.ok) return (await res.json()) as AuthConfig
  } catch {
    /* fall through */
  }
  return { devLogin: false, authority: null, clientId: null, scope: 'openid', unifyriLoginUrl: null }
}

/**
 * Sign-in through the shared identity provider (the same one Unifyri uses): the authorization code flow with PKCE.
 * The access token is what the API checks; it renews by itself in the background while the office is open.
 */
function userManager(config: AuthConfig): UserManager | null {
  if (!config.authority || !config.clientId) return null
  if (!manager) {
    const origin = window.location.origin
    manager = new UserManager({
      authority: config.authority,
      client_id: config.clientId,
      redirect_uri: origin + CALLBACK_PATH,
      post_logout_redirect_uri: origin + '/',
      response_type: 'code',
      scope: config.scope,
      automaticSilentRenew: true,
      userStore: new WebStorageStateStore({ store: window.localStorage }),
    })
    manager.events.addUserLoaded((user) => setToken(user.access_token))
    manager.events.addUserUnloaded(() => setToken(null))
  }
  return manager
}

/** Sends the browser to the identity provider's sign-in page. */
export async function startSignIn(config: AuthConfig) {
  await userManager(config)?.signinRedirect()
}

/**
 * On start: finishes a sign-in when coming back from the identity provider, or picks up a session kept from before.
 * Afterwards getToken() holds a token the API accepts, or nothing.
 */
let resuming: Promise<void> | null = null

export function resumeSignIn(config: AuthConfig): Promise<void> {
  // A sign-in code can be used once only; if start-up runs twice (React does in development), share one attempt.
  resuming ??= resume(config)
  return resuming
}

async function resume(config: AuthConfig): Promise<void> {
  if (window.location.pathname === UNIFYRI_PATH) {
    const pass = new URLSearchParams(window.location.hash.slice(1)).get('token')
    window.history.replaceState({}, '', '/')
    if (pass) await exchangeUnifyriPass(pass)
    return
  }
  const mgr = userManager(config)
  if (!mgr) return
  if (window.location.pathname === CALLBACK_PATH) {
    try {
      const user = await mgr.signinRedirectCallback()
      setToken(user.access_token)
    } finally {
      window.history.replaceState({}, '', '/')
    }
    return
  }
  const user = await mgr.getUser()
  if (user && !user.expired) setToken(user.access_token)
  else if (user?.refresh_token) {
    try {
      const renewed = await mgr.signinSilent()
      if (renewed) setToken(renewed.access_token)
    } catch {
      await mgr.removeUser()
    }
  }
}

/** Forgets the session here and, with the identity provider, signs out there too. */
export async function signOut(config: AuthConfig | null) {
  setToken(null)
  const mgr = config ? userManager(config) : null
  if (!mgr) return
  await mgr.removeUser()
  await mgr.signoutRedirect().catch(() => undefined)
}

/** Swaps a pass from Unifyri for an office session (the pass works once and only for a few minutes). */
async function exchangeUnifyriPass(pass: string) {
  const res = await fetch('/api/auth/unifyri', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ token: pass }),
  })
  if (res.ok) {
    const login = (await res.json()) as { token: string }
    setToken(login.token)
    return
  }
  throw new SignInProblem(
    res.status === 404
      ? "You're signed in to Unifyri, but you aren't a member of this office yet. Ask an admin to add you."
      : res.status === 403
        ? "Signing in from Unifyri isn't set up on this server."
        : 'That link from Unifyri has expired or was already used. Open the office from Unifyri again.',
  )
}

/** Sends the browser to Unifyri, which signs the person in if needed and sends them back with a pass. */
export function signInWithUnifyri(config: AuthConfig) {
  if (!config.unifyriLoginUrl) return
  const url = new URL(config.unifyriLoginUrl)
  url.searchParams.set('return', window.location.origin + UNIFYRI_PATH)
  window.location.assign(url.toString())
}
