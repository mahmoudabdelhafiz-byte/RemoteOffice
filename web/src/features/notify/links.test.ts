import { describe, expect, it } from 'vitest'
import { parseOfficeLink } from './links'

const id = '3f2b8c1e-7a4d-4e2f-9b1a-0c5d6e7f8a9b'

describe('notification links', () => {
  it('reads a knock answered from the notification', () => {
    expect(parseOfficeLink(`?knock=${id}&answer=accept`)).toEqual({ kind: 'knock', id, answer: 'Accept' })
    expect(parseOfficeLink(`?knock=${id}&answer=decline`)).toEqual({ kind: 'knock', id, answer: 'Decline' })
  })

  it('reads a knock clicked without a button as just opening the office', () => {
    expect(parseOfficeLink(`?knock=${id}`)).toEqual({ kind: 'knock', id, answer: null })
  })

  it('reads an invitation', () => {
    expect(parseOfficeLink(`?gathering=${id}&answer=join`)).toEqual({ kind: 'gathering', id, answer: 'join' })
    expect(parseOfficeLink(`?gathering=${id}&answer=decline`)).toEqual({ kind: 'gathering', id, answer: 'decline' })
    expect(parseOfficeLink(`?gathering=${id}`)).toEqual({ kind: 'gathering', id, answer: 'join' })
  })

  it('ignores anything else', () => {
    expect(parseOfficeLink('')).toBeNull()
    expect(parseOfficeLink('?knock=not-an-id&answer=accept')).toBeNull()
    expect(parseOfficeLink(`?knock=${id}&answer=delete-everything`)).toEqual({ kind: 'knock', id, answer: null })
  })
})
