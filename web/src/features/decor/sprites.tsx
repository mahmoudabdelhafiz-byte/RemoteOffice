import type { ReactElement } from 'react'

/**
 * Flat, top-front sprites for the decoration catalog. Keys match DecorCatalog.cs on the server.
 * Every sprite draws in a 40x40 box (windows: 80x40). Variant names map to colours below.
 */

const COLORS: Record<string, string> = {
  terracotta: '#b8643f', white: '#f3f2ee', charcoal: '#3b3f44', sage: '#9fb39a',
  oak: '#c49a63', walnut: '#7a5232', black: '#26292d', gold: '#c9a23f', brass: '#b8913d',
  grey: '#8d939a', navy: '#2e3f63', olive: '#6f7442', rust: '#a4542f', sand: '#d8c49f', green: '#4f7a55',
  red: '#c0473b', yellow: '#e2b93b', purple: '#7a5aa6', silver: '#b9bec4', bronze: '#9a6a3a',
  wood: '#a87b4f', brown: '#7b5a3e', blue: '#4f74a8',
}

const c = (variant: string | null | undefined, fallback: string) => (variant && COLORS[variant]) || fallback

const leaf = '#4f8a5b'
const leafDark = '#3a6b45'
const ink = '#23303a'

export interface SpriteProps {
  variant?: string | null
  imageUrl?: string | null
  label?: string | null
  night?: boolean
  /** The company logo, used by the "Company logo" frame. */
  logoUrl?: string | null
}

type Sprite = (p: SpriteProps) => ReactElement

const Pot = ({ variant }: SpriteProps) => <path d="M13 28h14l-2 10H15z" fill={c(variant, COLORS.terracotta)} />

const SPRITES: Record<string, Sprite> = {
  'plant-monstera': (p) => (
    <>
      <path d="M20 28C8 24 6 12 12 8c4 6 6 12 8 20zM20 28c12-4 14-16 8-20-4 6-6 12-8 20z" fill={leaf} />
      <path d="M20 28c-2-8 0-16 0-22 3 6 3 14 0 22z" fill={leafDark} />
      <Pot {...p} />
    </>
  ),
  'plant-snake': (p) => (
    <>
      <path d="M15 28l-2-20 4 6zM20 28V4l3 10zM25 28l3-18-5 8z" fill="#5d8c4e" stroke="#c9c46a" strokeWidth="0.8" />
      <Pot {...p} />
    </>
  ),
  'plant-fiddle': (p) => (
    <>
      <path d="M20 30V10" stroke={leafDark} strokeWidth="1.5" />
      <ellipse cx="14" cy="14" rx="5" ry="4" fill={leaf} />
      <ellipse cx="26" cy="11" rx="5" ry="4" fill={leaf} />
      <ellipse cx="20" cy="7" rx="4.5" ry="3.5" fill={leafDark} />
      <ellipse cx="25" cy="21" rx="4.5" ry="3.5" fill={leafDark} />
      <ellipse cx="15" cy="23" rx="4.5" ry="3.5" fill={leaf} />
      <Pot {...p} />
    </>
  ),
  'plant-cactus': (p) => (
    <>
      <path d="M18 30V14a2 2 0 014 0v16zM18 22h-4v-5a1.5 1.5 0 013 0v3h1zM22 20h4v-4a1.5 1.5 0 00-3 0v2h-1z" fill="#5f9a62" />
      <Pot {...p} />
    </>
  ),
  'plant-bonsai': (p) => (
    <>
      <path d="M20 30c0-6-4-8-2-13" stroke="#6b4a2f" strokeWidth="2.5" fill="none" />
      <ellipse cx="16" cy="15" rx="7" ry="4" fill={leaf} />
      <ellipse cx="25" cy="19" rx="6" ry="3.5" fill={leafDark} />
      <path d="M10 30h20l-2 6H12z" fill={c(p.variant, COLORS.charcoal)} />
    </>
  ),
  'plant-flowers': ({ variant }) => (
    <>
      <path d="M17 20l-3-8M20 20V9M23 20l3-8" stroke={leafDark} strokeWidth="1.2" />
      <circle cx="14" cy="11" r="3" fill={c(variant, COLORS.red)} />
      <circle cx="20" cy="8" r="3" fill={c(variant, COLORS.red)} />
      <circle cx="26" cy="11" r="3" fill={c(variant, COLORS.red)} />
      <path d="M15 20h10l-1 16h-8z" fill="#bcd3dc" opacity="0.9" />
    </>
  ),
  'plant-hanging': (p) => (
    <>
      <path d="M20 0v10" stroke={ink} strokeWidth="0.8" />
      <path d="M13 10h14l-2 7H15z" fill={c(p.variant, COLORS.terracotta)} />
      <path d="M14 16c-2 6-1 12-3 18M18 17c0 6 1 10 0 16M23 17c1 5 3 9 2 15M27 15c2 5 2 9 4 13" stroke={leaf} strokeWidth="2" fill="none" strokeLinecap="round" />
    </>
  ),

  'library-shelf-tall': ({ variant }) => <Shelf rows={4} wood={c(variant, COLORS.oak)} />,
  'library-shelf-small': ({ variant }) => <Shelf rows={2} wood={c(variant, COLORS.oak)} top={18} />,
  'library-wall-shelf': ({ variant }) => (
    <>
      <Books x={6} y={12} h={14} />
      <rect x="4" y="26" width="32" height="3" fill={c(variant, COLORS.walnut)} />
    </>
  ),
  'library-book-stack': () => (
    <>
      <rect x="9" y="28" width="22" height="5" fill="#3f5d7a" />
      <rect x="11" y="23" width="19" height="5" fill="#a3543b" />
      <rect x="10" y="18" width="20" height="5" fill="#d1b05a" />
    </>
  ),
  'library-reading-lamp': ({ variant }) => (
    <>
      <path d="M12 6h14l4 9H8z" fill={c(variant, COLORS.brass)} />
      <path d="M19 15v20M13 36h12" stroke={ink} strokeWidth="2" />
    </>
  ),

  'art-frame': ({ variant, imageUrl }) => <Frame border={c(variant, COLORS.black)} imageUrl={imageUrl} x={7} y={6} w={26} h={22} />,
  'art-poster': ({ variant, imageUrl }) => <Frame border={c(variant, COLORS.black)} imageUrl={imageUrl} x={9} y={2} w={22} h={32} />,
  'art-certificate': ({ variant, imageUrl }) => (
    <Frame border={c(variant, COLORS.gold)} imageUrl={imageUrl} x={6} y={8} w={28} h={20} placeholder="#f7f1dc" />
  ),
  'art-company-logo': ({ variant, logoUrl }) => (
    <>
      <rect x="4" y="6" width="32" height="24" fill={c(variant, COLORS.black)} />
      <rect x="6" y="8" width="28" height="20" fill="#fbfbf8" />
      {logoUrl ? (
        <image href={logoUrl} x="8" y="10" width="24" height="16" preserveAspectRatio="xMidYMid meet" />
      ) : (
        <path d="M12 23V13h16v10h-5M17 23l5-5" fill="none" stroke={ink} strokeWidth="2" />
      )}
    </>
  ),
  'art-world-map': () => (
    <>
      <rect x="3" y="8" width="34" height="22" fill="#cfe0e6" stroke={ink} strokeWidth="1" />
      <path d="M8 13c3-2 6 0 7 3s-2 5-4 6-3-4-3-9zM18 12c4-1 8 0 11 2-1 3-4 3-6 5l-2 6c-2-2-2-5-3-7zM30 21c2 0 3 2 3 4l-3 2z" fill="#7d9b6a" />
    </>
  ),
  'art-whiteboard': ({ label }) => (
    <>
      <rect x="3" y="6" width="34" height="24" fill="#fbfbf8" stroke="#9aa3aa" strokeWidth="1.5" />
      {label ? (
        <text x="20" y="21" textAnchor="middle" fontSize="5" fill="#2f5d8a">{label.slice(0, 14)}</text>
      ) : (
        <path d="M8 14h14M8 19h20M8 24h10" stroke="#2f5d8a" strokeWidth="1.2" />
      )}
    </>
  ),
  'art-clock': ({ variant }) => (
    <>
      <circle cx="20" cy="18" r="11" fill="#fbfbf8" stroke={c(variant, COLORS.black)} strokeWidth="2.5" />
      <path d="M20 18V11M20 18l5 3" stroke={ink} strokeWidth="1.5" strokeLinecap="round" />
    </>
  ),

  'furniture-desk': ({ variant }) => (
    <>
      <rect x="3" y="18" width="34" height="5" fill={c(variant, COLORS.oak)} />
      <path d="M6 23v14M34 23v14" stroke={c(variant, COLORS.oak)} strokeWidth="2.5" />
      <rect x="14" y="8" width="13" height="9" rx="1" fill={ink} />
      <rect x="19" y="17" width="3" height="1" fill={ink} />
    </>
  ),
  'furniture-chair': ({ variant }) => (
    <>
      <rect x="13" y="8" width="14" height="14" rx="3" fill={c(variant, COLORS.grey)} />
      <rect x="11" y="21" width="18" height="5" rx="2" fill={c(variant, COLORS.grey)} />
      <path d="M20 26v7M13 36l7-3 7 3" stroke={ink} strokeWidth="1.8" fill="none" />
    </>
  ),
  'furniture-sofa': ({ variant }) => (
    <>
      <rect x="4" y="14" width="32" height="12" rx="3" fill={c(variant, COLORS.olive)} />
      <rect x="2" y="20" width="36" height="12" rx="3" fill={c(variant, COLORS.olive)} opacity="0.85" />
      <path d="M6 32v4M34 32v4" stroke={ink} strokeWidth="2" />
    </>
  ),
  'furniture-rug': ({ variant }) => (
    <>
      <ellipse cx="20" cy="30" rx="18" ry="7" fill={c(variant, COLORS.sand)} />
      <ellipse cx="20" cy="30" rx="12" ry="4" fill="none" stroke="#fff" strokeOpacity="0.5" strokeWidth="1" />
    </>
  ),
  'furniture-side-table': ({ variant }) => (
    <>
      <ellipse cx="20" cy="20" rx="10" ry="3" fill={c(variant, COLORS.oak)} />
      <path d="M20 22v13M14 36h12" stroke={c(variant, COLORS.oak)} strokeWidth="2.5" />
      <rect x="17" y="14" width="5" height="6" rx="1" fill="#f3f2ee" />
    </>
  ),
  'furniture-coffee': ({ variant }) => (
    <>
      <rect x="11" y="8" width="18" height="26" rx="2" fill={c(variant, COLORS.silver)} />
      <rect x="15" y="20" width="10" height="8" fill={ink} />
      <rect x="17" y="24" width="6" height="4" fill="#f3f2ee" />
      <circle cx="20" cy="13" r="2" fill={ink} />
    </>
  ),
  'furniture-lamp': ({ variant }) => (
    <>
      <path d="M12 12l10-6 4 6-10 5z" fill={c(variant, COLORS.black)} />
      <path d="M18 15l-2 10 6 6M14 36h14" stroke={c(variant, COLORS.black)} strokeWidth="2" fill="none" />
    </>
  ),

  'window-city': ({ night }) => (
    <Window night={night} day="#b9d8ea">
      <path d="M4 40V24h8v-6h7v10h6V16h9v10h7v-4h8v18h7V20h10v20z" fill={night ? '#1d2735' : '#7f93a6'} />
      {night && <path d="M30 20h2v2h-2zM34 24h2v2h-2zM58 24h2v2h-2zM16 30h2v2h-2z" fill="#f2d16b" />}
    </Window>
  ),
  'window-sea': ({ night }) => (
    <Window night={night} day="#cfe6ef">
      <rect x="0" y="24" width="80" height="16" fill={night ? '#1b3550' : '#4f93b5'} />
      <path d="M6 30c4-2 8 2 12 0M40 34c4-2 8 2 12 0M60 28c3-2 6 2 9 0" stroke="#fff" strokeOpacity="0.6" strokeWidth="1" fill="none" />
      <circle cx="64" cy="10" r="4" fill={night ? '#e7e5d8' : '#f4d36b'} />
    </Window>
  ),
  'window-port': ({ night = true }) => (
    <Window night={night} day="#c7dbe6">
      <rect x="0" y="30" width="80" height="10" fill={night ? '#132235' : '#4d7f9d'} />
      <path d="M10 30V8h3v4h12v3H13v15z" fill={night ? '#c9772f' : '#d0833a'} />
      <path d="M44 30V12h2v4h14v2H46v12z" fill={night ? '#c9772f' : '#d0833a'} />
      <rect x="26" y="22" width="40" height="8" fill={night ? '#2b3a4c' : '#5d6c7a'} />
      <path d="M28 18h8v4h-8zM37 16h8v6h-8zM46 18h8v4h-8zM55 17h8v5h-8z" fill="#a6463b" />
      <path d="M37 19h8M55 19h8" stroke="#2f5d8a" />
      {night && <path d="M11 7h1v1h-1zM45 11h1v1h-1z" fill="#f2d16b" />}
    </Window>
  ),
  'window-desert': ({ night }) => (
    <Window night={night} day="#f0d9b0">
      <path d="M0 40V30c14-8 26-8 40-2s26 4 40-4v16z" fill={night ? '#5a4632' : '#d9a560'} />
      <path d="M0 40v-4c18-6 34-4 50 0 12 3 22 2 30 0v4z" fill={night ? '#46372a' : '#c4884a'} />
      <circle cx="20" cy="11" r="5" fill={night ? '#e7e5d8' : '#f6c453'} />
    </Window>
  ),
  'window-mountains': ({ night }) => (
    <Window night={night} day="#cfe3ef">
      <path d="M0 40L18 16l10 12 14-20 18 22 8-8 12 18z" fill={night ? '#2e3b4d' : '#6f8796'} />
      <path d="M38 12l4-4 4 6-4-1z" fill="#fff" />
    </Window>
  ),

  'personal-nameplate': ({ variant, label }) => (
    <>
      <path d="M6 30l4-10h20l4 10z" fill={c(variant, COLORS.brass)} />
      <text x="20" y="27.5" textAnchor="middle" fontSize="5" fontWeight="600" fill={ink}>{(label ?? '').slice(0, 12)}</text>
    </>
  ),
  'personal-flag': ({ label }) => (
    <>
      <path d="M14 36V8" stroke={ink} strokeWidth="1.5" />
      <path d="M14 8h16l-3 6 3 6H14z" fill="#2f8f6f" />
      {label && <text x="20" y="16" fontSize="5" fill="#fff">{label.slice(0, 3)}</text>}
      <rect x="10" y="34" width="8" height="3" fill={ink} />
    </>
  ),
  'personal-trophy': ({ variant }) => (
    <>
      <path d="M13 8h14v6a7 7 0 01-14 0zM13 10H9a4 4 0 004 6M27 10h4a4 4 0 01-4 6" fill={c(variant, COLORS.gold)} stroke={c(variant, COLORS.gold)} />
      <path d="M20 21v7M14 34h12v-6H14z" fill={c(variant, COLORS.gold)} stroke={c(variant, COLORS.gold)} strokeWidth="1.5" />
    </>
  ),
  'personal-headphones': ({ variant }) => (
    <>
      <path d="M10 26a10 10 0 0120 0" stroke={c(variant, COLORS.black)} strokeWidth="2.5" fill="none" />
      <rect x="7" y="24" width="6" height="10" rx="2" fill={c(variant, COLORS.black)} />
      <rect x="27" y="24" width="6" height="10" rx="2" fill={c(variant, COLORS.black)} />
    </>
  ),
  'personal-pet-bed': ({ variant }) => (
    <>
      <ellipse cx="20" cy="30" rx="16" ry="7" fill={c(variant, COLORS.grey)} />
      <ellipse cx="20" cy="29" rx="11" ry="4" fill="#efe9de" />
    </>
  ),
}

function Shelf({ rows, wood, top = 2 }: { rows: number; wood: string; top?: number }) {
  const height = 38 - top
  const rowH = height / rows
  return (
    <>
      <rect x="5" y={top} width="30" height={height} fill={wood} />
      {Array.from({ length: rows }, (_, i) => (
        <g key={i}>
          <rect x="7" y={top + i * rowH + 2} width="26" height={rowH - 3} fill="#00000022" />
          <Books x={8} y={top + i * rowH + 3} h={rowH - 4} />
        </g>
      ))}
    </>
  )
}

const BOOK_COLORS = ['#a3543b', '#3f5d7a', '#d1b05a', '#4f7a55', '#7a5aa6', '#c0473b', '#2e3f63']

function Books({ x, y, h }: { x: number; y: number; h: number }) {
  const widths = [3, 2.5, 3.5, 2, 3, 2.5, 3]
  let cursor = x
  return (
    <>
      {widths.map((w, i) => {
        const bookH = h - (i % 3)
        const el = <rect key={i} x={cursor} y={y + (h - bookH)} width={w} height={bookH} fill={BOOK_COLORS[i]} />
        cursor += w + 0.6
        return el
      })}
    </>
  )
}

function Frame({ border, imageUrl, x, y, w, h, placeholder = '#d9dfd6' }: {
  border: string; imageUrl?: string | null; x: number; y: number; w: number; h: number; placeholder?: string
}) {
  return (
    <>
      <rect x={x} y={y} width={w} height={h} fill={border} />
      {imageUrl ? (
        <image href={imageUrl} x={x + 2} y={y + 2} width={w - 4} height={h - 4} preserveAspectRatio="xMidYMid slice" />
      ) : (
        <>
          <rect x={x + 2} y={y + 2} width={w - 4} height={h - 4} fill={placeholder} />
          <path d={`M${x + 3} ${y + h - 3}l${w / 3} -${h / 2.5} ${w / 4} ${h / 5} ${w / 5} -${h / 6} ${w / 6} ${h / 4}z`} fill="#9fb39a" />
        </>
      )}
    </>
  )
}

function Window({ night, day, children }: { night?: boolean; day: string; children: ReactElement | ReactElement[] | (ReactElement | false | undefined)[] }) {
  return (
    <>
      <rect x="0" y="0" width="80" height="40" fill={night ? '#16202d' : day} />
      {children}
      <rect x="0" y="0" width="80" height="40" fill="none" stroke="#e9ecef" strokeWidth="3" />
      <path d="M40 0v40" stroke="#e9ecef" strokeWidth="2" />
    </>
  )
}

/** The sprite's shapes without an outer <svg>, for drawing inside another SVG (0 0 40 40, windows 0 0 80 40). */
export function SpriteShapes({ itemKey, ...props }: SpriteProps & { itemKey: string }) {
  const sprite = SPRITES[itemKey]
  return sprite ? sprite(props) : <rect x="8" y="8" width="24" height="24" fill="#ccc" />
}

export function hasSprite(key: string) {
  return key in SPRITES
}

export function DecorSprite({ itemKey, size = 40, ...props }: SpriteProps & { itemKey: string; size?: number }) {
  const sprite = SPRITES[itemKey]
  const isWindow = itemKey.startsWith('window-')
  const w = isWindow ? 80 : 40
  return (
    <svg viewBox={`0 0 ${w} 40`} width={isWindow ? size * 2 : size} height={size} aria-hidden="true">
      {sprite ? sprite(props) : <rect x="8" y="8" width="24" height="24" fill="#ccc" />}
    </svg>
  )
}

export function variantColor(variant: string) {
  return COLORS[variant] ?? '#999'
}
