import { useEffect, useState } from 'react'
import { api, setToken } from '../../api/client'
import type { Member } from '../../api/types'
import { applyBranding, cachedBranding } from '../branding/theme'
import { Door } from '../floor/Door'

/**
 * Development sign-in: email only, enabled by Auth:DevLoginEnabled on the server.
 * Production sign-in goes through the shared identity provider (see docs/ARCHITECTURE.md).
 */
export function LoginScreen({ onSignedIn }: { onSignedIn: (me: Member) => void }) {
  const [email, setEmail] = useState('')
  const [error, setError] = useState<string | null>(null)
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

  return (
    <main className="login">
      <form className="login-card" onSubmit={submit}>
        <div className="login-door"><Door status="Available" /></div>
        {brand?.logoUrl && <img className="login-logo" src={brand.logoUrl} alt={brand.companyName} />}
        <p className="login-product">Unifyri Office</p>
        <h1>Come in.</h1>
        <p>{brand ? `${brand.companyName} · ${brand.officeName}` : "Your team's office, with a door for everyone."}</p>
        <label className="field">
          <span>Work email</span>
          <input type="email" required autoFocus value={email} onChange={(e) => setEmail(e.target.value)} placeholder="sara@demo.local" />
        </label>
        {error && <p className="form-error" role="alert">{error}</p>}
        <button className="btn btn-primary" disabled={busy}>{busy ? 'Opening the door…' : 'Enter the office'}</button>
      </form>
    </main>
  )
}
