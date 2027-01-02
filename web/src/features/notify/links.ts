import type { KnockAnswer } from '../../api/types'

/** What a click on a notification asks the office to do. */
export type OfficeLink =
  | { kind: 'knock'; id: string; answer: KnockAnswer | null }
  | { kind: 'gathering'; id: string; answer: 'join' | 'decline' }

const ID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i

/** Reads `?knock=<id>&answer=accept|decline` or `?gathering=<id>&answer=join|decline` from a notification link. */
export function parseOfficeLink(search: string): OfficeLink | null {
  const q = new URLSearchParams(search)
  const answer = q.get('answer')
  const knock = q.get('knock')
  if (knock && ID.test(knock))
    return { kind: 'knock', id: knock, answer: answer === 'accept' ? 'Accept' : answer === 'decline' ? 'Decline' : null }
  const gathering = q.get('gathering')
  if (gathering && ID.test(gathering)) return { kind: 'gathering', id: gathering, answer: answer === 'decline' ? 'decline' : 'join' }
  return null
}

/** Removes the notification's part of the address, so a reload doesn't answer again. */
export function clearOfficeLink() {
  const url = new URL(window.location.href)
  for (const k of ['knock', 'gathering', 'answer']) url.searchParams.delete(k)
  window.history.replaceState(null, '', url.pathname + url.search + url.hash)
}
