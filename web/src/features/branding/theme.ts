import type { Branding } from '../../api/types'

const CACHE_KEY = 'unifyri-office.branding'

export const DEFAULT_BRANDING: Branding = {
  companyName: 'Unifyri Office',
  officeName: 'Office',
  logoAssetId: null,
  logoUrl: null,
  primaryColor: '#1f2a33',
  wallColor: '#26333d',
  backgroundColor: '#e5e9e1',
}

/** Paints the company's colours, title and icon onto the whole app. Status colours are never changed. */
export function applyBranding(b: Branding) {
  const root = document.documentElement.style
  root.setProperty('--brand', b.primaryColor)
  root.setProperty('--brand-ink', textOn(b.primaryColor))
  root.setProperty('--wall', b.wallColor)
  root.setProperty('--paper', b.backgroundColor)
  document.title = b.officeName && b.companyName ? `${b.officeName} · ${b.companyName}` : b.companyName

  let icon = document.querySelector<HTMLLinkElement>('link[rel="icon"]')
  if (!icon) {
    icon = document.createElement('link')
    icon.rel = 'icon'
    document.head.appendChild(icon)
  }
  icon.href = b.logoUrl ?? '/favicon.svg'
  if (b.logoUrl) icon.removeAttribute('type')

  try {
    localStorage.setItem(CACHE_KEY, JSON.stringify(b))
  } catch {
    /* storage unavailable: the sign-in page just shows the default look */
  }
}

/** The last company seen on this browser, so the sign-in page wears its colours. */
export function cachedBranding(): Branding | null {
  try {
    const raw = localStorage.getItem(CACHE_KEY)
    return raw ? (JSON.parse(raw) as Branding) : null
  } catch {
    return null
  }
}

/** Black or white, whichever reads better on the colour (same rule as the server). */
export function textOn(hex: string): string {
  return contrast(hex, '#ffffff') >= contrast(hex, '#111111') ? '#ffffff' : '#111111'
}

export function contrast(a: string, b: string): number {
  const la = luminance(a)
  const lb = luminance(b)
  return (Math.max(la, lb) + 0.05) / (Math.min(la, lb) + 0.05)
}

export function luminance(hex: string): number {
  const channel = (start: number) => {
    const c = parseInt(hex.slice(start, start + 2), 16) / 255
    return c <= 0.03928 ? c / 12.92 : Math.pow((c + 0.055) / 1.055, 2.4)
  }
  return 0.2126 * channel(1) + 0.7152 * channel(3) + 0.0722 * channel(5)
}

/** Same readability checks the server runs, so problems show while choosing colours. */
export function brandingProblems(b: Pick<Branding, 'primaryColor' | 'wallColor' | 'backgroundColor'>): string[] {
  const problems: string[] = []
  if (contrast(b.backgroundColor, '#1f2a33') < 7) problems.push('The background is too dark for text to read on it.')
  if (contrast(b.wallColor, b.backgroundColor) < 3) problems.push('The walls are too close to the background colour; rooms won\'t stand out.')
  return problems
}
