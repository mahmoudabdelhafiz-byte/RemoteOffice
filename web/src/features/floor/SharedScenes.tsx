import type { ReactNode } from 'react'

/**
 * Illustrated meeting rooms and lounge. Same convention as private offices: the back wall is seen from the
 * front, the floor from above. Seats are returned so people in the room can be drawn sitting in them.
 * Everything uses a 480 x 150 box.
 */

export const SCENE_W = 480
/** Same height-to-width ratio as private offices (240 x 150), so rooms in a row line up. */
export const SCENE_H = 150
const WALL = 40

export interface Seat {
  x: number
  y: number
}

const WOOD = { light: '#c99a6a', mid: '#b5844f', dark: '#8a5f39', edge: '#6e4a2c' }
const FABRIC = '#4a5560'
const FABRIC_DARK = '#38414a'

/* ---------- shared pieces ---------- */

function Defs({ id }: { id: string }) {
  return (
    <defs>
      <linearGradient id={`${id}-wall`} x1="0" y1="0" x2="0" y2="1">
        <stop offset="0" stopColor="#ffffff" stopOpacity="0.35" />
        <stop offset="1" stopColor="#ffffff" stopOpacity="0" />
      </linearGradient>
      <linearGradient id={`${id}-wood`} x1="0" y1="0" x2="1" y2="1">
        <stop offset="0" stopColor={WOOD.light} />
        <stop offset="1" stopColor={WOOD.mid} />
      </linearGradient>
      <pattern id={`${id}-planks`} width="96" height="24" patternUnits="userSpaceOnUse">
        <rect width="96" height="24" fill="#d8bd96" />
        <rect y="12" width="96" height="12" fill="#d2b58c" />
        <path d="M0 11.5h96M0 23.5h96M30 0v12M78 0v12M10 12v12M58 12v12" stroke="#c4a57b" strokeWidth="1" />
      </pattern>
      <pattern id={`${id}-carpet`} width="10" height="10" patternUnits="userSpaceOnUse">
        <rect width="10" height="10" fill="#aeb6bd" />
        <circle cx="2" cy="3" r="0.7" fill="#a3abb2" />
        <circle cx="7" cy="8" r="0.7" fill="#b8bfc5" />
      </pattern>
    </defs>
  )
}

/** Back wall seen from the front: colour, soft light, skirting board. */
function BackWall({ id, color, children }: { id: string; color: string; children?: ReactNode }) {
  return (
    <g>
      <rect width={SCENE_W} height={WALL} fill={color} />
      <rect width={SCENE_W} height={WALL} fill={`url(#${id}-wall)`} />
      <rect width={SCENE_W} height="3" fill="#00000014" />
      {children}
      <rect y={WALL - 4} width={SCENE_W} height="4" fill="#e9e3d8" />
      <rect y={WALL} width={SCENE_W} height="3" fill="#0000001c" />
    </g>
  )
}

/** A potted plant seen from above. */
function PlantTop({ x, y, r = 15 }: { x: number; y: number; r?: number }) {
  const leaves = [0, 60, 120, 180, 240, 300]
  return (
    <g transform={`translate(${x} ${y})`}>
      <ellipse cx="2" cy="4" rx={r * 0.9} ry={r * 0.75} fill="#00000022" />
      <circle r={r * 0.62} fill="#b8643f" />
      {leaves.map((a, i) => (
        <ellipse key={a} cx={Math.cos((a * Math.PI) / 180) * r * 0.5} cy={Math.sin((a * Math.PI) / 180) * r * 0.5}
          rx={r * 0.55} ry={r * 0.3} transform={`rotate(${a} ${Math.cos((a * Math.PI) / 180) * r * 0.5} ${Math.sin((a * Math.PI) / 180) * r * 0.5})`}
          fill={i % 2 ? '#4f8a5b' : '#3f7a4c'} />
      ))}
      <circle r={r * 0.22} fill="#5d9a68" />
    </g>
  )
}

/** Office chair seen from above, facing down (+y) before rotation. */
function Chair({ x, y, rot }: { x: number; y: number; rot: number }) {
  return (
    <g transform={`translate(${x} ${y}) rotate(${rot})`}>
      <ellipse cx="1.5" cy="2" rx="14" ry="13" fill="#00000020" />
      <rect x="-13" y="-17" width="26" height="8" rx="4" fill={FABRIC_DARK} />
      <rect x="-12" y="-11" width="24" height="22" rx="7" fill={FABRIC} />
      <rect x="-15" y="-7" width="4" height="14" rx="2" fill={FABRIC_DARK} />
      <rect x="11" y="-7" width="4" height="14" rx="2" fill={FABRIC_DARK} />
    </g>
  )
}

/* ---------- meeting room ---------- */

export function meetingSeats(capacity: number): { seats: Seat[]; chairs: (Seat & { rot: number })[]; table: { x: number; y: number; w: number; h: number } } {
  const n = Math.max(2, Math.min(capacity, 12))
  const ends = n >= 6 ? 2 : 0
  const perSide = Math.ceil((n - ends) / 2)
  const spacing = 46
  const w = Math.max(130, perSide * spacing + 24)
  const h = 40
  const cx = SCENE_W / 2
  const cy = 98
  const table = { x: cx - w / 2, y: cy - h / 2, w, h }
  const start = cx - ((perSide - 1) * spacing) / 2

  const chairs: (Seat & { rot: number })[] = []
  for (let i = 0; i < perSide; i++) chairs.push({ x: start + i * spacing, y: table.y - 12, rot: 0 })
  for (let i = 0; i < n - ends - perSide; i++) chairs.push({ x: start + i * spacing, y: table.y + h + 12, rot: 180 })
  if (ends) {
    chairs.push({ x: table.x - 16, y: cy, rot: -90 })
    chairs.push({ x: table.x + w + 16, y: cy, rot: 90 })
  }
  return { seats: chairs.map(({ x, y }) => ({ x, y })), chairs, table }
}

export function MeetingScene({ id, capacity, wallColor, logoUrl, companyName }: {
  id: string; capacity: number; wallColor: string; logoUrl: string | null; companyName: string
}) {
  const { chairs, table } = meetingSeats(capacity)
  return (
    <svg viewBox={`0 0 ${SCENE_W} ${SCENE_H}`} className="shared-scene" aria-hidden="true">
      <Defs id={id} />
      <rect y={WALL} width={SCENE_W} height={SCENE_H - WALL} fill={`url(#${id}-carpet)`} />
      <BackWall id={id} color={wallColor}>
        {/* whiteboard */}
        <rect x="34" y="6" width="92" height="25" rx="2" fill="#fbfbf8" stroke="#a9b0b6" strokeWidth="2" />
        <path d="M44 13h34M44 19h52M44 25h24" stroke="#2f5d8a" strokeWidth="1.6" strokeLinecap="round" />
        <path d="M96 25l10-9 8 5" stroke="var(--brand)" strokeWidth="1.6" fill="none" strokeLinecap="round" />
        {/* screen with the company logo */}
        <rect x="185" y="3" width="110" height="31" rx="3" fill="#1b2026" />
        <rect x="189" y="6" width="102" height="25" rx="1" fill="#f4f6f8" />
        {logoUrl ? (
          <image href={logoUrl} x="196" y="8" width="88" height="21" preserveAspectRatio="xMidYMid meet" />
        ) : (
          <text x="240" y="22" textAnchor="middle" fontSize="8.5" fontWeight="700" fill="var(--brand)">{companyName.slice(0, 22)}</text>
        )}
        {/* clock */}
        <circle cx="420" cy="18" r="10" fill="#fbfbf8" stroke="#2b3138" strokeWidth="2.5" />
        <path d="M420 18v-6M420 18l4 3" stroke="#2b3138" strokeWidth="1.5" strokeLinecap="round" />
      </BackWall>

      {/* rug under the table */}
      <rect x={table.x - 34} y={table.y - 32} width={table.w + 68} height={table.h + 64} rx="10" fill="#9aa3ab" opacity="0.55" />

      {chairs.filter((c) => c.rot === 0 || Math.abs(c.rot) === 90).map((c, i) => <Chair key={`a${i}`} {...c} />)}
      {/* table */}
      <rect x={table.x + 3} y={table.y + 4} width={table.w} height={table.h} rx="18" fill="#00000026" />
      <rect x={table.x} y={table.y} width={table.w} height={table.h} rx="18" fill={`url(#${id}-wood)`} stroke={WOOD.edge} strokeWidth="1.5" />
      <rect x={table.x + 12} y={table.y + 6} width={table.w - 24} height="5" rx="2.5" fill="#ffffff" opacity="0.12" />
      {/* conference phone, laptop, notes */}
      <circle cx={SCENE_W / 2} cy={table.y + table.h / 2} r="7" fill="#2b3138" />
      <circle cx={SCENE_W / 2} cy={table.y + table.h / 2} r="2" fill="#5d6873" />
      <rect x={table.x + 22} y={table.y + 11} width="24" height="16" rx="2" fill="#c6ccd2" stroke="#8d969e" />
      <rect x={table.x + table.w - 46} y={table.y + 20} width="17" height="12" fill="#fbfbf8" transform={`rotate(-8 ${table.x + table.w - 37} ${table.y + 26})`} />
      {chairs.filter((c) => c.rot === 180).map((c, i) => <Chair key={`b${i}`} {...c} />)}

      <PlantTop x={22} y={132} r={13} />
      <PlantTop x={458} y={132} r={13} />
      <PlantTop x={458} y={58} r={11} />
    </svg>
  )
}

/* ---------- lounge ---------- */

const LOUNGE_SEATS: Seat[] = [
  { x: 190, y: 64 }, { x: 240, y: 64 }, { x: 290, y: 64 }, // main sofa
  { x: 118, y: 96 }, { x: 118, y: 128 },                  // side sofa
  { x: 370, y: 94 }, { x: 370, y: 130 },                  // armchairs
  { x: 214, y: 136 }, { x: 266, y: 136 },                 // bean bags
  { x: 60, y: 58 },                                       // bar stool
]

export function loungeSeats(): Seat[] {
  return LOUNGE_SEATS
}

export function LoungeScene({ id, wallColor, night }: { id: string; wallColor: string; night?: boolean }) {
  return (
    <svg viewBox={`0 0 ${SCENE_W} ${SCENE_H}`} className="shared-scene" aria-hidden="true">
      <Defs id={id} />
      <rect y={WALL} width={SCENE_W} height={SCENE_H - WALL} fill={`url(#${id}-planks)`} />
      <BackWall id={id} color={wallColor}>
        {/* coffee corner: cabinets, counter, machine, cups */}
        <rect x="14" y="3" width="132" height="11" rx="1" fill="#e9e3d8" stroke="#cfc6b6" />
        <path d="M58 3v11M102 3v11" stroke="#cfc6b6" />
        <rect x="14" y="23" width="132" height="13" fill="#e9e3d8" stroke="#cfc6b6" />
        <rect x="12" y="20" width="136" height="4" fill="#7a5232" />
        <rect x="30" y="9" width="18" height="11" rx="2" fill="#2b3138" />
        <rect x="35" y="14" width="8" height="4" fill="#f3f2ee" />
        <rect x="60" y="15" width="5" height="5" rx="1" fill="#f3f2ee" />
        <rect x="69" y="15" width="5" height="5" rx="1" fill="var(--brand)" />
        <circle cx="120" cy="15" r="5" fill="#d9a14a" />
        <circle cx="127" cy="17" r="3.5" fill="#c0473b" />
        {/* window */}
        <rect x="190" y="4" width="100" height="30" fill={night ? '#16202d' : '#bcd9ea'} />
        {night ? (
          <g fill="#f2d16b"><circle cx="270" cy="12" r="3.5" fill="#e7e5d8" /><rect x="205" y="24" width="2" height="2" /><rect x="230" y="21" width="2" height="2" /></g>
        ) : (
          <path d="M190 34V24h14v-6h12v9h10v-8h16v8h12v-5h14v12z" fill="#8ea3b5" />
        )}
        <rect x="190" y="4" width="100" height="30" fill="none" stroke="#f1eee8" strokeWidth="4" />
        <path d="M240 4v30" stroke="#f1eee8" strokeWidth="3" />
        {/* bookshelf and art */}
        <rect x="330" y="3" width="64" height="34" fill="#7a5232" />
        {[0, 1, 2].map((row) => (
          <g key={row}>
            <rect x="334" y={6 + row * 10} width="56" height="8" fill="#00000026" />
            {['#a3543b', '#3f5d7a', '#d1b05a', '#4f7a55', '#7a5aa6', '#c0473b', '#2e3f63', '#d1b05a'].map((c, i) => (
              <rect key={i} x={336 + i * 6.6} y={7 + row * 10 + (i % 3) * 0.7} width="5" height={7 - (i % 3) * 0.7} fill={c} />
            ))}
          </g>
        ))}
        <rect x="412" y="7" width="44" height="26" fill="#26292d" />
        <rect x="415" y="10" width="38" height="20" fill="#e7d8c4" />
        <circle cx="427" cy="19" r="6" fill="var(--brand)" opacity="0.8" />
        <path d="M432 30l9-12 8 12z" fill="#4f7a55" />
      </BackWall>

      {/* rug */}
      <rect x="140" y="74" width="200" height="66" rx="10" fill="#e8dcc6" />
      <rect x="147" y="81" width="186" height="52" rx="7" fill="none" stroke="var(--brand)" strokeWidth="2.5" opacity="0.55" />

      {/* main sofa (back against the wall) */}
      <g>
        <rect x="155" y="47" width="174" height="30" rx="9" fill="#00000020" transform="translate(2 3)" />
        <rect x="155" y="45" width="170" height="10" rx="5" fill={FABRIC_DARK} />
        <rect x="155" y="50" width="170" height="27" rx="8" fill="#6b7782" />
        <rect x="150" y="50" width="11" height="27" rx="5" fill={FABRIC_DARK} />
        <rect x="319" y="50" width="11" height="27" rx="5" fill={FABRIC_DARK} />
        <path d="M215 53v22M265 53v22" stroke="#5c6772" />
        <rect x="167" y="53" width="13" height="11" rx="3" fill="var(--brand)" transform="rotate(-10 173 58)" />
        <rect x="300" y="53" width="13" height="11" rx="3" fill="#d9a14a" transform="rotate(8 306 58)" />
      </g>
      {/* side sofa (back against the left) */}
      <g>
        <rect x="98" y="82" width="34" height="60" rx="8" fill="#00000020" transform="translate(3 2)" />
        <rect x="98" y="82" width="11" height="60" rx="5" fill={FABRIC_DARK} />
        <rect x="103" y="82" width="30" height="60" rx="8" fill="#6b7782" />
        <rect x="103" y="78" width="30" height="10" rx="5" fill={FABRIC_DARK} />
        <rect x="103" y="136" width="30" height="10" rx="5" fill={FABRIC_DARK} />
        <path d="M105 112h26" stroke="#5c6772" />
      </g>
      {/* armchairs (backs against the right) */}
      {[94, 130].map((y) => (
        <g key={y}>
          <rect x="355" y={y - 15} width="34" height="30" rx="8" fill="#00000020" transform="translate(2 3)" />
          <rect x="378" y={y - 15} width="11" height="30" rx="5" fill="#8a5f39" />
          <rect x="355" y={y - 13} width="28" height="26" rx="7" fill="#b07a4e" />
          <rect x="357" y={y - 18} width="28" height="8" rx="4" fill="#8a5f39" />
          <rect x="357" y={y + 10} width="28" height="8" rx="4" fill="#8a5f39" />
        </g>
      ))}
      {/* coffee table */}
      <ellipse cx="243" cy="106" rx="46" ry="15" fill="#00000022" />
      <ellipse cx="240" cy="103" rx="46" ry="15" fill={`url(#${id}-wood)`} stroke={WOOD.edge} strokeWidth="1.5" />
      <rect x="216" y="96" width="20" height="13" rx="1" fill="#fbfbf8" transform="rotate(-12 226 102)" />
      <rect x="219" y="98" width="13" height="3" fill="var(--brand)" transform="rotate(-12 226 102)" />
      <circle cx="256" cy="101" r="4.5" fill="#f3f2ee" stroke="#c9c2b6" />
      <circle cx="256" cy="101" r="2.6" fill="#6b4a2f" />
      <circle cx="269" cy="107" r="4.5" fill="#f3f2ee" stroke="#c9c2b6" />
      <circle cx="269" cy="107" r="2.6" fill="#6b4a2f" />
      {/* bean bags */}
      <circle cx="216" cy="138" r="12" fill="#00000020" />
      <circle cx="214" cy="136" r="11.5" fill="#d9a14a" />
      <circle cx="268" cy="138" r="12" fill="#00000020" />
      <circle cx="266" cy="136" r="11.5" fill="var(--brand)" opacity="0.85" />
      {/* bar stool by the counter */}
      <circle cx="62" cy="60" r="9" fill="#00000020" />
      <circle cx="60" cy="58" r="8.5" fill="#2b3138" />
      <circle cx="60" cy="58" r="6" fill="#4a5560" />

      <PlantTop x={22} y={132} r={13} />
      <PlantTop x={458} y={132} r={13} />
      <PlantTop x={458} y={56} r={11} />
    </svg>
  )
}
