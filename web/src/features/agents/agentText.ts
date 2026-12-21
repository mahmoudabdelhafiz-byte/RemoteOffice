import type { AgentStatus } from '../../api/types'

const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`

/** "2 drafts, 1 reply" — what an AI colleague has waiting for people, or '' when nothing is. */
export function waitingText(s: AgentStatus | undefined): string {
  if (!s) return ''
  return [
    s.drafts ? plural(s.drafts, 'draft', 'drafts') : '',
    s.replies ? plural(s.replies, 'reply', 'replies') : '',
    s.followUps ? plural(s.followUps, 'follow-up', 'follow-ups') : '',
  ].filter(Boolean).join(', ')
}

/** The activity line without the "waiting for you" tail (shown separately). */
export function activityText(s: AgentStatus | undefined): string {
  if (!s) return 'Connecting…'
  // What waits for people is shown on its own (door badge, chat hint), so don't repeat it here.
  if (s.state === 'waiting_for_you') return 'At work · waiting for people'
  return s.activity.split(' · waiting for you')[0] || s.state
}
