import { api } from '../../api/client'

/** Where notifications stand on this browser. */
export type PushState = 'unsupported' | 'needs-install' | 'off' | 'on' | 'blocked'

const isIos = () => /iPhone|iPad|iPod/.test(navigator.userAgent) || (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1)
const isInstalled = () =>
  window.matchMedia?.('(display-mode: standalone)').matches || (navigator as Navigator & { standalone?: boolean }).standalone === true

export function pushSupported() {
  return 'serviceWorker' in navigator && 'PushManager' in window && 'Notification' in window && window.isSecureContext
}

/** Starts the notification worker. Safe to call on every start. */
export async function registerWorker(): Promise<ServiceWorkerRegistration | null> {
  if (!('serviceWorker' in navigator)) return null
  try {
    return await navigator.serviceWorker.register('/sw.js')
  } catch {
    return null
  }
}

export async function pushState(): Promise<PushState> {
  if (!pushSupported()) return isIos() && !isInstalled() ? 'needs-install' : 'unsupported'
  if (Notification.permission === 'denied') return 'blocked'
  if (Notification.permission !== 'granted') return 'off'
  const reg = await navigator.serviceWorker.getRegistration()
  return (await reg?.pushManager.getSubscription()) ? 'on' : 'off'
}

function keyBytes(base64url: string): Uint8Array<ArrayBuffer> {
  const b64 = (base64url + '='.repeat((4 - (base64url.length % 4)) % 4)).replace(/-/g, '+').replace(/_/g, '/')
  const raw = atob(b64)
  const out = new Uint8Array(new ArrayBuffer(raw.length))
  for (let i = 0; i < raw.length; i++) out[i] = raw.charCodeAt(i)
  return out
}

/** Asks for permission (must run from a click) and tells the office where to send this person's notifications. */
export async function turnOnPush(): Promise<PushState> {
  if (!pushSupported()) return pushState()
  const permission = await Notification.requestPermission()
  if (permission !== 'granted') return permission === 'denied' ? 'blocked' : 'off'
  await syncPush()
  return 'on'
}

/**
 * Makes sure the office has this browser's current subscription for whoever is signed in. Runs at start when
 * permission was already given, since the subscription can change and a browser can change hands.
 */
export async function syncPush(): Promise<void> {
  if (!pushSupported() || Notification.permission !== 'granted') return
  const reg = (await registerWorker()) ?? (await navigator.serviceWorker.ready)
  await navigator.serviceWorker.ready
  const { enabled, publicKey } = await api.pushKey()
  if (!enabled) return
  let sub = await reg.pushManager.getSubscription()
  const key = keyBytes(publicKey)
  const sameKey = (s: PushSubscription) => {
    const k = s.options.applicationServerKey
    return !k || new Uint8Array(k).every((b, i) => b === key[i])
  }
  if (sub && !sameKey(sub)) {
    await sub.unsubscribe()
    sub = null
  }
  sub ??= await reg.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: key })
  await api.pushSubscribe(sub.toJSON())
}

/** Stops notifications on this browser (on sign-out, or when turned off). */
export async function turnOffPush(): Promise<void> {
  if (!pushSupported()) return
  const sub = await (await navigator.serviceWorker.getRegistration())?.pushManager.getSubscription()
  if (!sub) return
  try {
    await api.pushUnsubscribe(sub.endpoint)
  } catch {
    /* signed out already; the office forgets it when the push service says it's gone */
  }
  await sub.unsubscribe()
}
