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
        <pattern id={patternId} width="24" height="12" patternUnits="userSpaceOnUse">
          <rect width="24" height="12" fill={floor.base} />
          {theme.floorType === 'tiles' ? (
            <path d="M0 0h24v12H0z M12 0v12" stroke={floor.line} fill="none" />
          ) : theme.floorType === 'wood' ? (
            <path d="M0 11.5h24M8 0v6M20 6v6" stroke={floor.line} />
          ) : null}
        </pattern>
      </defs>
      <rect x="0" y="0" width="240" height="58" fill={theme.wallColor} />
      {theme.wallpaper === 'stripes' && (
        <path d="M0 0v58M12 0v58M24 0v58M36 0v58M48 0v58M60 0v58M72 0v58M84 0v58M96 0v58M108 0v58M120 0v58M132 0v58M144 0v58M156 0v58M168 0v58M180 0v58M192 0v58M204 0v58M216 0v58M228 0v58" stroke="#00000010" strokeWidth="5" />
      )}
      <rect x="0" y="58" width="240" height="92" fill={`url(#${patternId})`} />
      <rect x="0" y="56" width="240" height="3" fill="#00000018" />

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

function DecorSpriteContent({ item, night, logoUrl }: { item: DecorPlacement; night?: boolean; logoUrl?: string | null }) {
  return <SpriteShapes itemKey={item.itemKey} variant={item.variant} imageUrl={item.imageUrl} label={item.label} night={night} logoUrl={logoUrl} />
}
