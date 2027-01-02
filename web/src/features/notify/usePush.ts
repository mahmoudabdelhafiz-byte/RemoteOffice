import { useCallback, useEffect, useState } from 'react'
import { pushState, turnOffPush, turnOnPush, type PushState } from './push'

/** Where notifications stand on this browser, and how to change it. */
export function usePush() {
  const [state, setState] = useState<PushState | null>(null)
  useEffect(() => {
    let live = true
    void pushState().then((s) => live && setState(s))
    return () => { live = false }
  }, [])
  const turnOn = useCallback(async () => setState(await turnOnPush()), [])
  const turnOff = useCallback(async () => {
    await turnOffPush()
    setState(await pushState())
  }, [])
  return { state, turnOn, turnOff }
}

export const pushStateText: Record<PushState, string> = {
  on: 'On: knocks reach you in other apps',
  off: 'Off: knocks only show in this tab',
  blocked: 'Blocked in browser settings',
  unsupported: 'This browser can’t show them',
  'needs-install': 'Add the office to your Home Screen first',
}
