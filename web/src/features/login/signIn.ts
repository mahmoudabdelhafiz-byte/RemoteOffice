import { UserManager, WebStorageStateStore } from 'oidc-client-ts'
import { setToken } from '../../api/client'

/** Which sign-in this server uses (GET /api/auth/config). */
export interface AuthConfig {
  devLogin: boolean
  authority: string | null
  clientId: string | null
  scope: string
}

const CALLBACK_PATH = '/auth/callback'
let manager: UserManager | null = null

export async function loadAuthConfig(): Promise<AuthConfig> {
  try {
    const res = await fetch('/api/auth/config')
    if (res.ok) return (await res.json()) as AuthConfig
  } catch {
    /* fall through */
  }
  return { devLogin: false, authority: null, clientId: null, scope: 'openid' }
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
