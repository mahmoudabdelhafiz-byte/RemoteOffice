import { useCallback, useEffect, useRef, useState } from 'react'
import { useOffice } from '../../realtime/OfficeContext'
import { clearOfficeLink, parseOfficeLink, type OfficeLink } from './links'
import { registerWorker, syncPush } from './push'
import { usePush } from './usePush'

const DISMISSED = 'office.notify.dismissed'

function remembered(key: string) {
  try {
    return localStorage.getItem(key) === '1'
  } catch {
    return false
  }
}
function remember(key: string) {
  try {
    localStorage.setItem(key, '1')
  } catch {
    /* private mode: ask again next time */
  }
}

/**
 * Keeps this browser's notifications pointed at the person signed in, acts on notification clicks (answer a knock,
 * join a meeting), and offers once to turn notifications on.
 */
export function Notifications() {
  const office = useOffice()
  const { state, turnOn } = usePush()
  const [dismissed, setDismissed] = useState(() => remembered(DISMISSED))
  const handled = useRef(new Set<string>())
  const officeRef = useRef(office)
  useEffect(() => { officeRef.current = office })

  useEffect(() => {
    void registerWorker().then(() => syncPush().catch(() => undefined))
  }, [])

  const act = useCallback(async (link: OfficeLink) => {
    const key = `${link.kind}:${link.id}:${link.answer}`
    if (handled.current.has(key)) return
    handled.current.add(key)
    const o = officeRef.current
    try {
      if (link.kind === 'knock' && link.answer) await o.answer(link.id, link.answer)
      if (link.kind === 'gathering') await (link.answer === 'join' ? o.joinGathering(link.id) : o.declineGathering(link.id))
    } catch (e) {
      o.notify((e as Error).message || 'That has already ended.', 'bad')
    }
  }, [])

  // A notification clicked while the office was closed opens it with the answer in the address.
  useEffect(() => {
    if (!office.connected) return
    const link = parseOfficeLink(window.location.search)
    if (!link) return
    clearOfficeLink()
    void act(link)
  }, [office.connected, act])

  // A notification clicked while the office is open in another tab or window.
  useEffect(() => {
    if (!('serviceWorker' in navigator)) return
    const onMessage = (e: MessageEvent) => {
      if (e.data?.type !== 'office-link' || typeof e.data.link !== 'string') return
      const link = parseOfficeLink(new URL(e.data.link, window.location.origin).search)
      if (link) void act(link)
    }
    navigator.serviceWorker.addEventListener('message', onMessage)
    return () => navigator.serviceWorker.removeEventListener('message', onMessage)
  }, [act])

  if (state !== 'off' || dismissed || Notification.permission !== 'default') return null
  const close = () => { remember(DISMISSED); setDismissed(true) }
  return (
    <div className="notify-prompt" role="region" aria-label="Notifications">
      <p><strong>Hear knocks while you work in other apps.</strong> Turn on notifications and a knock or meeting invite pops up even when this tab is in the background.</p>
      <div className="notify-actions">
        <button className="btn btn-enter" onClick={() => void turnOn().then(close)}>Turn on notifications</button>
        <button className="btn btn-quiet" onClick={close}>Not now</button>
      </div>
    </div>
  )
}
