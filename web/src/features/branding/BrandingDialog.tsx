import { useEffect, useRef, useState } from 'react'
import { api } from '../../api/client'
import type { Branding } from '../../api/types'
import { useOffice } from '../../realtime/OfficeContext'
import { brandingProblems, textOn } from './theme'

type Colors = Pick<Branding, 'primaryColor' | 'wallColor' | 'backgroundColor'>

const PRESETS: { name: string; colors: Colors }[] = [
  { name: 'Slate', colors: { primaryColor: '#1f2a33', wallColor: '#26333d', backgroundColor: '#e5e9e1' } },
  { name: 'Harbour', colors: { primaryColor: '#1d4e89', wallColor: '#1b2b40', backgroundColor: '#e6ecf2' } },
  { name: 'Forest', colors: { primaryColor: '#2f6b4f', wallColor: '#233328', backgroundColor: '#e4ebe3' } },
  { name: 'Sand', colors: { primaryColor: '#9a5b2e', wallColor: '#3a2e26', backgroundColor: '#efe9df' } },
  { name: 'Plum', colors: { primaryColor: '#6a3d7c', wallColor: '#2e2436', backgroundColor: '#ece7ef' } },
]

const COLOR_FIELDS: { key: keyof Colors; label: string; help: string }[] = [
  { key: 'primaryColor', label: 'Brand colour', help: 'Buttons, highlights and the top bar' },
  { key: 'wallColor', label: 'Walls', help: 'Room walls on the floor plan' },
  { key: 'backgroundColor', label: 'Floor', help: 'Hallways and the floor around rooms' },
]

/** Company settings for admins: name, logo and colours for the whole office. */
export function BrandingDialog({ onClose }: { onClose: () => void }) {
  const office = useOffice()
  const current = office.office!.branding
  const dialog = useRef<HTMLDialogElement>(null)
  const [companyName, setCompanyName] = useState(current.companyName)
  const [officeName, setOfficeName] = useState(current.officeName)
  const [logo, setLogo] = useState<{ id: string | null; url: string | null }>({ id: current.logoAssetId, url: current.logoUrl })
  const [colors, setColors] = useState<Colors>({
    primaryColor: current.primaryColor, wallColor: current.wallColor, backgroundColor: current.backgroundColor,
  })
  const [uploading, setUploading] = useState(false)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => dialog.current?.showModal(), [])

  const problems = brandingProblems(colors)

  const upload = async (file: File) => {
    setError(null)
    setUploading(true)
    try {
      const asset = await api.uploadImage(file)
      setLogo({ id: asset.id, url: asset.url })
    } catch (e) {
      setError((e as Error).message)
    } finally {
      setUploading(false)
    }
  }

  const save = async (e: React.FormEvent) => {
    e.preventDefault()
    setSaving(true)
    setError(null)
    try {
      const saved = await api.saveBranding({
        companyName: companyName.trim(),
        officeName: officeName.trim(),
        logoAssetId: logo.id,
        ...colors,
      })
      office.brandingUpdated(saved)
      office.notify('Company settings saved. Everyone sees the new look now.', 'good')
      dialog.current?.close()
    } catch (err) {
      setError((err as Error).message)
    } finally {
      setSaving(false)
    }
  }

  return (
    <dialog ref={dialog} className="dialog branding-dialog" onClose={onClose} aria-labelledby="branding-title">
      <form onSubmit={save}>
        <header className="decor-head">
          <h2 id="branding-title">Company look</h2>
          <p>Your name, logo and colours, across the whole office for everyone.</p>
        </header>

        <div className="branding-body">
          <div className="branding-fields">
            <label className="field">
              <span>Company name</span>
              <input value={companyName} maxLength={80} required onChange={(e) => setCompanyName(e.target.value)} />
            </label>
            <label className="field">
              <span>Office name</span>
              <input value={officeName} maxLength={80} required onChange={(e) => setOfficeName(e.target.value)} />
              <small>Shown on the floor sign, e.g. "Head office" or "Engineering floor".</small>
            </label>

            <div className="field">
              <span>Logo</span>
              <div className="logo-row">
                <div className="logo-preview">{logo.url ? <img src={logo.url} alt="Current logo" /> : <span>No logo</span>}</div>
                <label className="btn btn-quiet file-btn">
                  {uploading ? 'Uploading…' : logo.url ? 'Replace' : 'Upload'}
                  <input type="file" accept="image/png,image/jpeg,image/webp" disabled={uploading}
                    onChange={(e) => e.target.files?.[0] && upload(e.target.files[0])} />
                </label>
                {logo.url && (
                  <button type="button" className="btn btn-quiet" onClick={() => setLogo({ id: null, url: null })}>
                    Remove
                  </button>
                )}
              </div>
              <small>PNG with a transparent background works best. JPG or WebP also work, up to 5 MB.</small>
            </div>

            <fieldset className="theme-row presets">
              <legend>Start from a palette</legend>
              {PRESETS.map((p) => (
                <button key={p.name} type="button" className="chip preset" onClick={() => setColors(p.colors)}>
                  <span className="preset-dots" aria-hidden="true">
                    <i style={{ background: p.colors.primaryColor }} />
                    <i style={{ background: p.colors.wallColor }} />
                    <i style={{ background: p.colors.backgroundColor }} />
                  </span>
                  {p.name}
                </button>
              ))}
            </fieldset>

            <div className="color-fields">
              {COLOR_FIELDS.map((f) => (
                <label key={f.key} className="color-field">
                  <input type="color" value={colors[f.key]} onChange={(e) => setColors({ ...colors, [f.key]: e.target.value })} />
                  <span>
                    <strong>{f.label}</strong>
                    <small>{f.help}</small>
                  </span>
                  <code>{colors[f.key]}</code>
                </label>
              ))}
            </div>
            {problems.map((p) => (
              <p key={p} className="form-error">{p}</p>
            ))}
            <p className="hint-quiet">Door colours (open, focus, away, in a call) stay the same in every company so they always mean the same thing.</p>
          </div>

          <BrandPreview companyName={companyName} officeName={officeName} logoUrl={logo.url} colors={colors} />
        </div>

        {error && <p className="form-error" role="alert">{error}</p>}
        <footer className="dialog-actions">
          <button type="button" className="btn btn-quiet" onClick={() => dialog.current?.close()}>Cancel</button>
          <button type="submit" className="btn btn-primary" disabled={saving || uploading || problems.length > 0}>
            {saving ? 'Saving…' : 'Save company look'}
          </button>
        </footer>
      </form>
    </dialog>
  )
}

/** A small mock of the office in the chosen look, so admins see the result before saving. */
function BrandPreview({ companyName, officeName, logoUrl, colors }: { companyName: string; officeName: string; logoUrl: string | null; colors: Colors }) {
  const ink = textOn(colors.primaryColor)
  return (
    <div className="brand-preview" aria-label="Preview" style={{ background: colors.backgroundColor }}>
      <div className="bp-top" style={{ borderTopColor: colors.primaryColor }}>
        {logoUrl ? <img src={logoUrl} alt="" /> : <span className="bp-mark" style={{ borderColor: colors.wallColor }} />}
        <strong>{companyName || 'Company'}</strong>
        <span>{officeName}</span>
      </div>
      <div className="bp-floor">
        {[0, 1].map((i) => (
          <div key={i} className="bp-room" style={{ borderColor: colors.wallColor }}>
            <span className="bp-room-name">{i === 0 ? 'Sara’s office' : 'Meeting room'}</span>
            <span className="bp-btn" style={{ background: colors.primaryColor, color: ink }}>{i === 0 ? 'Knock' : 'Walk in'}</span>
          </div>
        ))}
      </div>
      <div className="bp-hall" style={{ background: `color-mix(in srgb, ${colors.backgroundColor}, ${colors.wallColor} 9%)` }} />
    </div>
  )
}
