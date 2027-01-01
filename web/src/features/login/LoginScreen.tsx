import { useEffect, useState } from 'react'
import { api, setToken } from '../../api/client'
import type { Member } from '../../api/types'
import { applyBranding, cachedBranding } from '../branding/theme'
import { Door } from '../floor/Door'
import { signInWithUnifyri, startSignIn, type AuthConfig } from './signIn'

/**
 * Production: "Sign in" goes to the shared identity provider (the same account as Unifyri).
 * Development: email only, when Auth:DevLoginEnabled is on. Both show when both are configured.
 */
export function LoginScreen({ auth, error: startError, onSignedIn }: { auth: AuthConfig; error?: string | null; onSignedIn: (me: Member) => void }) {
  const [email, setEmail] = useState('')
  const [error, setError] = useState<string | null>(startError ?? null)
  const [busy, setBusy] = useState(false)
  const [brand] = useState(cachedBranding)

  useEffect(() => {
    if (brand) applyBranding(brand)
  }, [brand])

  const submit = async (e: React.FormEvent) => {
    e.preventDefault()
    setBusy(true)
    setError(null)
    try {
      const res = await api.devLogin(email)
      setToken(res.token)
      onSignedIn(res.user)
    } catch (err) {
      const status = (err as { status?: number }).status
      setError(status === 404 ? 'No member with that email. Demo emails look like sara@demo.local.' : status === 403 ? 'Email sign-in is turned off on this server.' : (err as Error).message)
    } finally {
      setBusy(false)
    }
  }

  const sso = async () => {
    setBusy(true)
    setError(null)
    try {
      await startSignIn(auth)
    } catch {
      setError("The sign-in page couldn't be reached. Try again in a minute.")
      setBusy(false)
    }
  }

  return (
    <main className="login">
      <form className="login-card" onSubmit={submit}>
        <div className="login-door"><Door status="Available" /></div>
        {brand?.logoUrl && <img className="login-logo" src={brand.logoUrl} alt={brand.companyName} />}
        <p className="login-product">Unifyri Office</p>
        <h1>Come in.</h1>
        <p>{brand ? `${brand.companyName} · ${brand.officeName}` : "Your team's office, with a door for everyone."}</p>
        {auth.unifyriLoginUrl && (
          <button type="button" className="btn btn-primary" disabled={busy} onClick={() => signInWithUnifyri(auth)}>
            Sign in with Unifyri
          </button>
        )}
        {auth.authority && (
          <button type="button" className={auth.unifyriLoginUrl ? 'btn btn-quiet' : 'btn btn-primary'} disabled={busy} onClick={() => void sso()}>
            {busy ? 'Opening the door…' : 'Sign in'}
          </button>
        )}
        {auth.devLogin && (
          <>
            {(auth.authority || auth.unifyriLoginUrl) && <p className="login-or">or, for testing</p>}
            <label className="field">
              <span>Work email</span>
              <input type="email" required autoFocus={!auth.authority && !auth.unifyriLoginUrl} value={email} onChange={(e) => setEmail(e.target.value)} placeholder="sara@demo.local" />
            </label>
            <button className={auth.authority || auth.unifyriLoginUrl ? 'btn btn-quiet' : 'btn btn-primary'} disabled={busy}>{busy ? 'Opening the door…' : 'Enter the office'}</button>
          </>
        )}
        {!auth.authority && !auth.devLogin && !auth.unifyriLoginUrl && (
          <p className="form-error" role="alert">Sign-in isn't set up on this server yet. The administrator needs to set Auth:Authority.</p>
        )}
        {error && <p className="form-error" role="alert">{error}</p>}
      </form>
    </main>
  )
}
