import type { DecorPlacement, SlotType, Theme } from '../../api/types'
import { SpriteShapes } from './sprites'

/** Where each slot sits inside the 240x150 room scene. Wall on top, floor below. */
export const SLOT_BOXES: Record<SlotType, { x: number; y: number; size: number }[]> = {
  Window: [{ x: 80, y: 8, size: 40 }],
  Wall: [
    { x: 6, y: 12, size: 34 },
    { x: 42, y: 12, size: 34 },
    { x: 164, y: 12, size: 34 },
    { x: 200, y: 12, size: 34 },
  ],
  Floor: [
    { x: 4, y: 50, size: 48 },
    { x: 96, y: 50, size: 48 },
    { x: 188, y: 50, size: 48 },
    { x: 4, y: 98, size: 48 },
    { x: 96, y: 98, size: 48 },
    { x: 188, y: 98, size: 48 },
  ],
  Desk: [
    { x: 58, y: 86, size: 30 },
    { x: 152, y: 86, size: 30 },
  ],
}

const FLOORS: Record<string, { base: string; line: string }> = {
  wood: { base: '#d9bf98', line: '#c7a87d' },
  carpet: { base: '#9aa79a', line: '#8f9c8f' },
  tiles: { base: '#e4e2db', line: '#cfccc3' },
  concrete: { base: '#bfc2c0', line: '#b0b3b1' },
}

interface Props {
  theme: Theme
  decor: DecorPlacement[]
  /** Day or night window, from the owner's local time. */
  night?: boolean
  editable?: boolean
  selected?: { slotType: SlotType; slotIndex: number } | null
  onSelectSlot?: (slotType: SlotType, slotIndex: number) => void
  title: string
  /** The company logo, for the "Company logo" wall frame. */
  logoUrl?: string | null
}

export function RoomScene({ theme, decor, night, editable, selected, onSelectSlot, title, logoUrl }: Props) {
  const floor = FLOORS[theme.floorType] ?? FLOORS.wood
  const bySlot = new Map(decor.map((d) => [`${d.slotType}:${d.slotIndex}`, d]))
  const order: SlotType[] = ['Window', 'Wall', 'Floor', 'Desk']
  const patternId = `floor-${theme.floorType}`

  return (
    <svg viewBox="0 0 240 150" className="room-scene" role="img" aria-label={title}>
      <defs>
        <FloorPattern id={patternId} type={theme.floorType} base={floor.base} line={floor.line} />
        <linearGradient id="room-wall-light" x1="0" y1="0" x2="0" y2="1">
          <stop offset="0" stopColor="#ffffff" stopOpacity="0.3" />
          <stop offset="1" stopColor="#ffffff" stopOpacity="0" />
        </linearGradient>
        <linearGradient id="room-floor-shade" x1="0" y1="0" x2="0" y2="1">
          <stop offset="0" stopColor="#000000" stopOpacity="0.12" />
          <stop offset="0.25" stopColor="#000000" stopOpacity="0" />
        </linearGradient>
      </defs>

      {/* back wall, seen from the front */}
      <rect x="0" y="0" width="240" height="58" fill={theme.wallColor} />
      {theme.wallpaper === 'stripes' && (
        <path d="M0 0v58M12 0v58M24 0v58M36 0v58M48 0v58M60 0v58M72 0v58M84 0v58M96 0v58M108 0v58M120 0v58M132 0v58M144 0v58M156 0v58M168 0v58M180 0v58M192 0v58M204 0v58M216 0v58M228 0v58" stroke="#00000010" strokeWidth="5" />
      )}
      <rect x="0" y="0" width="240" height="58" fill="url(#room-wall-light)" />
      <rect x="0" y="0" width="240" height="2.5" fill="#00000014" />

      {/* floor, seen from above */}
      <rect x="0" y="58" width="240" height="92" fill={`url(#${patternId})`} />
      <rect x="0" y="58" width="240" height="92" fill="url(#room-floor-shade)" />
      {!night && bySlot.has('Window:0') && (
        <path d="M84 59h72l26 70H58z" fill="#fffbe8" opacity="0.18" />
      )}
      {night && <rect x="0" y="0" width="240" height="150" fill="#1b2a4a" opacity="0.08" />}

      {/* skirting board */}
      <rect x="0" y="54" width="240" height="4" fill="#ece6db" />
      <rect x="0" y="58" width="240" height="2" fill="#0000001f" />

      {/* soft shadows under furniture standing on the floor */}
      {SLOT_BOXES.Floor.map((box, i) =>
        bySlot.has(`Floor:${i}`) ? (
          <ellipse key={`sh${i}`} cx={box.x + box.size / 2 + 2} cy={box.y + box.size - 3} rx={box.size * 0.38} ry="4.5" fill="#00000024" />
        ) : null,
      )}

      {order.flatMap((slotType) =>
        SLOT_BOXES[slotType].map((box, slotIndex) => {
          const item = bySlot.get(`${slotType}:${slotIndex}`)
          const isSelected = selected?.slotType === slotType && selected.slotIndex === slotIndex
          const w = slotType === 'Window' ? box.size * 2 : box.size
          const sprite = item && (
            <svg x={box.x} y={box.y} width={w} height={box.size} viewBox={`0 0 ${slotType === 'Window' ? 80 : 40} 40`} overflow="visible">
              <g transform={item.rotation ? `rotate(${item.rotation} ${slotType === 'Window' ? 40 : 20} 20)` : undefined}>
                <DecorSpriteContent item={item} night={night} logoUrl={logoUrl} />
              </g>
              {(item.label || item.linkUrl) && <title>{item.label ?? item.linkUrl}</title>}
            </svg>
          )

          const content =
            item?.linkUrl && !editable ? (
              <a key={`${slotType}${slotIndex}`} href={item.linkUrl} target="_blank" rel="noopener noreferrer" className="scene-link">
                {sprite}
              </a>
            ) : (
              <g key={`${slotType}${slotIndex}`}>{sprite}</g>
            )

          if (!editable) return [content]
          return [
            content,
            <rect
              key={`hit-${slotType}${slotIndex}`}
              x={box.x}
              y={box.y}
              width={w}
              height={box.size}
              rx="4"
              className={`slot-hit${isSelected ? ' is-selected' : ''}${item ? ' has-item' : ''}`}
              tabIndex={0}
              role="button"
              aria-label={`${slotType} spot ${slotIndex + 1}${item ? '' : ', empty'}`}
              onClick={() => onSelectSlot?.(slotType, slotIndex)}
              onKeyDown={(e) => {
                if (e.key === 'Enter' || e.key === ' ') {
                  e.preventDefault()
                  onSelectSlot?.(slotType, slotIndex)
                }
              }}
            />,
          ]
        }),
      )}
    </svg>
  )
}

/** Floor textures: staggered wood planks, carpet weave, tiles with grout, speckled concrete. */
function FloorPattern({ id, type, base, line }: { id: string; type: string; base: string; line: string }) {
  if (type === 'tiles')
    return (
      <pattern id={id} width="20" height="20" patternUnits="userSpaceOnUse">
        <rect width="20" height="20" fill={base} />
        <rect x="1" y="1" width="18" height="18" fill="#ffffff" opacity="0.18" />
        <path d="M0 0.5h20M0.5 0v20" stroke={line} />
      </pattern>
    )
  if (type === 'carpet')
    return (
      <pattern id={id} width="8" height="8" patternUnits="userSpaceOnUse">
        <rect width="8" height="8" fill={base} />
        <circle cx="2" cy="2" r="0.8" fill={line} />
        <circle cx="6" cy="6" r="0.8" fill="#ffffff" opacity="0.12" />
      </pattern>
    )
  if (type === 'concrete')
    return (
      <pattern id={id} width="30" height="30" patternUnits="userSpaceOnUse">
        <rect width="30" height="30" fill={base} />
        <circle cx="5" cy="7" r="0.9" fill={line} />
        <circle cx="19" cy="4" r="0.6" fill="#ffffff" opacity="0.3" />
        <circle cx="24" cy="21" r="0.9" fill={line} />
        <circle cx="10" cy="24" r="0.6" fill="#ffffff" opacity="0.3" />
        <path d="M0 29.5h30" stroke={line} opacity="0.5" />
      </pattern>
    )
  return (
    <pattern id={id} width="64" height="16" patternUnits="userSpaceOnUse">
      <rect width="64" height="16" fill={base} />
      <rect y="8" width="64" height="8" fill="#000000" opacity="0.035" />
      <rect x="20" y="0" width="22" height="8" fill="#ffffff" opacity="0.07" />
      <path d="M0 7.5h64M0 15.5h64M20 0v8M52 0v8M8 8v8M40 8v8" stroke={line} />
    </pattern>
  )
}

function DecorSpriteContent({ item, night, logoUrl }: { item: DecorPlacement; night?: boolean; logoUrl?: string | null }) {
  return <SpriteShapes itemKey={item.itemKey} variant={item.variant} imageUrl={item.imageUrl} label={item.label} night={night} logoUrl={logoUrl} />
}
