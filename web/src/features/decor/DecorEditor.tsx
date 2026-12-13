import { useEffect, useMemo, useRef, useState } from 'react'
import { api } from '../../api/client'
import type { CatalogItem, DecorCategory, DecorPlacement, Room, SlotType, Theme } from '../../api/types'
import { useOffice } from '../../realtime/OfficeContext'
import { isNight } from '../presence/status'
import { RoomScene } from './RoomScene'
import { DecorSprite, variantColor } from './sprites'

const CATEGORY_LABEL: Record<DecorCategory, string> = {
  Plants: 'Plants',
  Library: 'Library',
  WallArt: 'Wall art',
  Furniture: 'Furniture',
  WindowView: 'Window view',
  Personal: 'Personal',
}

const SLOT_LABEL: Record<SlotType, string> = { Wall: 'wall', Floor: 'floor', Desk: 'desk', Window: 'window' }

const WALL_COLORS = ['#f4efe6', '#e6ece8', '#dfe6ef', '#efe2d6', '#e9e4ef', '#d9ddd4']
const FLOORS = [
  { key: 'wood', label: 'Wood' },
  { key: 'carpet', label: 'Carpet' },
  { key: 'tiles', label: 'Tiles' },
  { key: 'concrete', label: 'Concrete' },
]

/** Decorate your own office: pick a spot in the room, then pick what goes there. Saved as one layout. */
export function DecorEditor({ room, onClose }: { room: Room; onClose: () => void }) {
  const office = useOffice()
  const [catalog, setCatalog] = useState<CatalogItem[]>([])
  const [theme, setTheme] = useState<Theme>(room.theme)
  const [items, setItems] = useState<DecorPlacement[]>(room.decor)
  const [slot, setSlot] = useState<{ slotType: SlotType; slotIndex: number } | null>({ slotType: 'Floor', slotIndex: 1 })
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const dialog = useRef<HTMLDialogElement>(null)
  const owner = room.ownerUserId ? office.member(room.ownerUserId) : undefined

  useEffect(() => {
    dialog.current?.showModal()
    api.catalog().then(setCatalog).catch((e) => setError(e.message))
  }, [])

  const placed = slot ? items.find((i) => i.slotType === slot.slotType && i.slotIndex === slot.slotIndex) : undefined
  const placedItem = placed ? catalog.find((c) => c.key === placed.itemKey) : undefined
  const choices = useMemo(() => {
    const fits = catalog.filter((c) => c.slotType === slot?.slotType)
    const groups = new Map<DecorCategory, CatalogItem[]>()
    fits.forEach((c) => groups.set(c.category, [...(groups.get(c.category) ?? []), c]))
    return [...groups.entries()]
  }, [catalog, slot])

  const update = (patch: Partial<DecorPlacement>) =>
    setItems((list) => list.map((i) => (i === placed ? { ...i, ...patch } : i)))

  const place = (item: CatalogItem) => {
    if (!slot) return
    setItems((list) => [
      ...list.filter((i) => !(i.slotType === slot.slotType && i.slotIndex === slot.slotIndex)),
      {
        itemKey: item.key, slotType: slot.slotType, slotIndex: slot.slotIndex, rotation: 0,
        variant: item.variants[0] ?? null, assetId: null, imageUrl: null, linkUrl: null,
        label: item.key === 'personal-nameplate' ? office.me.displayName.split(' ')[0] ?? null : null,
      },
    ])
  }

  const remove = () => setItems((list) => list.filter((i) => i !== placed))

  const upload = async (file: File) => {
    setError(null)
    try {
      const asset = await api.uploadImage(file)
      update({ assetId: asset.id, imageUrl: asset.url })
    } catch (e) {
      setError((e as Error).message)
    }
  }

  const save = async () => {
    setSaving(true)
    setError(null)
    try {
      const saved = await api.saveDecor(room.id, theme, items)
      office.roomUpdated(saved)
      office.notify('Your office is saved.', 'good')
      dialog.current?.close()
    } catch (e) {
      setError((e as Error).message)
    } finally {
      setSaving(false)
    }
  }

  return (
    <dialog ref={dialog} className="dialog decor-editor" onClose={onClose} aria-labelledby="decor-title">
      <header className="decor-head">
        <h2 id="decor-title">Decorate {room.name}</h2>
        <p>Pick a spot in the room, then choose what goes there.</p>
      </header>

      <div className="decor-body">
        <div className="decor-stage">
          <RoomScene
            theme={theme}
            decor={items}
            night={isNight(owner)}
            editable
            selected={slot}
            onSelectSlot={(slotType, slotIndex) => setSlot({ slotType, slotIndex })}
            logoUrl={office.office?.branding.logoUrl}
            title="Room preview"
          />
          <fieldset className="theme-row">
            <legend>Walls</legend>
            {WALL_COLORS.map((c) => (
              <button key={c} type="button" className={`swatch${theme.wallColor === c ? ' is-on' : ''}`} style={{ background: c }}
                aria-label={`Wall colour ${c}`} aria-pressed={theme.wallColor === c} onClick={() => setTheme({ ...theme, wallColor: c })} />
            ))}
            <label className="check">
              <input type="checkbox" checked={theme.wallpaper === 'stripes'} onChange={(e) => setTheme({ ...theme, wallpaper: e.target.checked ? 'stripes' : null })} />
              Striped wallpaper
            </label>
          </fieldset>
          <fieldset className="theme-row">
            <legend>Floor</legend>
            {FLOORS.map((f) => (
              <button key={f.key} type="button" className={`chip${theme.floorType === f.key ? ' is-on' : ''}`} aria-pressed={theme.floorType === f.key}
                onClick={() => setTheme({ ...theme, floorType: f.key })}>{f.label}</button>
            ))}
          </fieldset>
        </div>

        <div className="decor-side">
          {slot ? (
            <>
              <h3>{placedItem ? placedItem.name : `Empty ${SLOT_LABEL[slot.slotType]} spot`}</h3>

              {placed && placedItem && (
                <div className="placed-options">
                  {placedItem.variants.length > 0 && (
                    <div className="variants" role="group" aria-label="Colour">
                      {placedItem.variants.map((v) => (
                        <button key={v} type="button" className={`swatch${placed.variant === v ? ' is-on' : ''}`} style={{ background: variantColor(v) }}
                          aria-label={v} aria-pressed={placed.variant === v} title={v} onClick={() => update({ variant: v })} />
                      ))}
                    </div>
                  )}
                  {placedItem.acceptsImage && office.office?.allowImageUploads && (
                    <label className="field">
                      <span>Your picture</span>
                      <input type="file" accept="image/jpeg,image/png,image/webp" onChange={(e) => e.target.files?.[0] && upload(e.target.files[0])} />
                      <small>JPG, PNG or WebP, up to 5 MB. Only people in your company can see it.</small>
                    </label>
                  )}
                  {placedItem.acceptsLabel && (
                    <label className="field">
                      <span>Label</span>
                      <input value={placed.label ?? ''} maxLength={40} onChange={(e) => update({ label: e.target.value || null })} />
                    </label>
                  )}
                  {placedItem.acceptsLink && (
                    <label className="field">
                      <span>Opens this link when clicked</span>
                      <input type="url" value={placed.linkUrl ?? ''} placeholder="https://" onChange={(e) => update({ linkUrl: e.target.value || null })} />
                      <small>A favourite book, a wiki page or a project doc.</small>
                    </label>
                  )}
                  <button type="button" className="btn btn-quiet" onClick={remove}>Remove from room</button>
                </div>
              )}

              <div className="catalog">
                {choices.length === 0 && <p className="empty">Loading the catalog…</p>}
                {choices.map(([category, list]) => (
                  <section key={category}>
                    <h4>{CATEGORY_LABEL[category]}</h4>
                    <div className="catalog-grid">
                      {list.map((item) => (
                        <button key={item.key} type="button" className={`catalog-item${placed?.itemKey === item.key ? ' is-on' : ''}`} onClick={() => place(item)}>
                          <DecorSprite itemKey={item.key} variant={item.variants[0]} logoUrl={office.office?.branding.logoUrl} size={item.slotType === 'Window' ? 28 : 40} />
                          <span>{item.name}</span>
                        </button>
                      ))}
                    </div>
                  </section>
                ))}
              </div>
            </>
          ) : (
            <p className="empty">Pick a spot in the room.</p>
          )}
        </div>
      </div>

      {error && <p className="form-error" role="alert">{error}</p>}
      <footer className="dialog-actions">
        <button type="button" className="btn btn-quiet" onClick={() => dialog.current?.close()}>Cancel</button>
        <button type="button" className="btn btn-enter" onClick={save} disabled={saving}>{saving ? 'Saving…' : 'Save office'}</button>
      </footer>
    </dialog>
  )
}
