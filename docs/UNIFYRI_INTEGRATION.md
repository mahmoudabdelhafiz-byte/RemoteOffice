# Unifyri ↔ Unifyri Office: integration contract

Everything Unifyri (the project, task, ticketing and meetings app at app.unifyri.com, in its own repository) must do to
work with Unifyri Office. The office side is already built and tested; this file is the specification for the
**Unifyri side**. Office settings and deployment are in [DEPLOYMENT.md](DEPLOYMENT.md), Part 7.

> **For Claude working in the Unifyri repository:** implement the items below in Unifyri, in order. Treat paths,
> field names, headers and the signature format as fixed: the office already relies on them. Write tests on the
> Unifyri side, including one that checks a signature produced by the reference code in §1. Where Unifyri's own
> paths differ, keep Unifyri's and tell the deployer which `Connectors__Unifyri__*Path` settings to set (§3).

## Overview

| Direction | What | Auth |
| --- | --- | --- |
| Unifyri → office | Webhooks: people and task assignments (§2) | HMAC signature (§1) |
| Office → Unifyri | REST: a person's open tasks, call logs, people list (§3) | `Authorization: Bearer <key>` |
| Unifyri → office | Public API: presence, rooms, knocks, calls (§4) | `X-Api-Key: <key>` |
| Office → Unifyri | Webhooks: `call.ended`, `knock.accepted` (§5) | HMAC signature (§1) |
| Both | Same identity provider and accounts (§6) | OpenID Connect |
| Unifyri → office | Sign-in from Unifyri: an "Open office" pass (§7) | HS256 pass, shared secret |

Ids: the office stores each person's **Unifyri user id** as their external id. Every `id`, `assigneeId` or
`participants` value Unifyri sends or receives is a Unifyri user id (string).

## §1. Webhook signatures (both directions)

Header: `X-Unifyri-Office-Signature: t=<unix seconds>,v1=<hex>` where `<hex>` is the lowercase hex HMAC-SHA256, keyed
with the shared secret, of the string `<t>.<raw request body>` (UTF-8). Receivers reject a missing or wrong signature
and a timestamp more than **5 minutes** from their clock, and compare in constant time. Sign the exact bytes sent.

Reference (Node/TypeScript):

```ts
import { createHmac, timingSafeEqual } from 'node:crypto'

export function sign(secret: string, body: string, now = Date.now()): string {
  const t = Math.floor(now / 1000)
  const v1 = createHmac('sha256', secret).update(`${t}.${body}`, 'utf8').digest('hex')
  return `t=${t},v1=${v1}`
}

export function verify(secret: string, body: string, header: string | undefined, now = Date.now()): boolean {
  if (!secret || !header) return false
  const parts = Object.fromEntries(header.split(',').map((p) => p.trim().split('=', 2)))
  const t = Number(parts.t)
  if (!Number.isFinite(t) || !parts.v1 || Math.abs(now / 1000 - t) > 300) return false
  const expected = createHmac('sha256', secret).update(`${t}.${body}`, 'utf8').digest('hex')
  return expected.length === parts.v1.length && timingSafeEqual(Buffer.from(expected), Buffer.from(parts.v1))
}
```

Test vector (the office's own unit tests check the same value): secret `test-secret`, body `{"a":1}`, t `1700000000` →

```
t=1700000000,v1=8cb2c3355fca388e9ac2caec004f4d5d7045d74937ab5faad61dc11682247a9f
```

## §2. Webhooks Unifyri sends to the office

`POST https://<office>/api/webhooks/unifyri?tenant=<office company id>`, `Content-Type: application/json`, signed with
the office's `Connectors:Unifyri:WebhookSecret` (§1). The office answers `204` when handled, `401` for a bad signature,
`400` for an unknown company or event. Send each event once, retrying on network errors and `5xx` (not on `4xx`).

Body: `{ "type": "<event>", "data": { … } }`

| `type` | `data` | Office does |
| --- | --- | --- |
| `user.created` | `{ "id", "email", "name", "avatarUrl"?, "timeZone"? }` | Adds the person with their own office (or updates them if the email or id exists) |
| `user.updated` | same | Updates name, email, picture, time zone |
| `user.deactivated` | `{ "id", "email", "name" }` | Marks them inactive: they can't sign in and leave the office |
| `task.assigned` | `{ "assigneeId", "title", "url"? }` | Shows "New task: …" on the assignee's door, linking to `url` |

`timeZone` is an IANA name such as `Africa/Cairo`. Send `user.created` for existing people once when connecting, so
everyone gets an office.

Unifyri needs per-company settings: office URL, office company id, webhook secret.

## §3. REST endpoints Unifyri exposes to the office

The office calls `Connectors:Unifyri:BaseUrl` (e.g. `https://app.unifyri.com/api/`) plus these paths, with
`Authorization: Bearer <Connectors:Unifyri:ApiKey>`. Unifyri issues that key and limits it to these calls. JSON uses
camelCase. The office keeps working if a call fails (it shows no tasks).

| Office setting (default path) | Method | Response / body |
| --- | --- | --- |
| `TasksPath` = `v1/users/{userId}/tasks?status=open` | GET | `[{ "id", "title", "status"?, "projectId"?, "projectName"?, "url"?, "dueDate"? }]`: the person's open tasks, newest first (the office shows up to 3 when someone knocks) |
| `CallLogPath` = `v1/meetings/external` | POST | Body `{ "source": "unifyri-office", "externalId": "<call id>", "projectId"?: "<Unifyri project id>", "startedAt", "endedAt", "participants": ["<Unifyri user id>"] }`; answer `2xx`. Store it as a meeting on the project. Treat `externalId` as unique. |
| `UsersPath` = `v1/users` | GET | `[{ "id", "email", "name", "avatarUrl"?, "active" }]`: the company's people |

`{userId}` is the Unifyri user id. Different paths are fine: the deployer sets `Connectors__Unifyri__TasksPath`,
`Connectors__Unifyri__CallLogPath` or `Connectors__Unifyri__UsersPath` on the office.

## §4. The office's public API, for Unifyri to call

Base `https://<office>`, header `X-Api-Key: <key>`. An office admin creates the key with
`POST /api/admin/api-clients` (`{"name":"Unifyri"}`; shown once). Each key belongs to one office company.

| Endpoint | Use in Unifyri |
| --- | --- |
| `GET /api/v1/presence?externalIds=<id>,<id>` (or `userIds=` with office ids) | Show a coloured dot beside task assignees: `[{ "userId", "externalId", "status": "Available" \| "Busy" \| "Focus" \| "Away" \| "Offline", "until"? }]` |
| `GET /api/v1/rooms` | `[{ "id", "name", "type", "ownerUserId", "occupants": [officeUserId] }]` |
| `POST /api/v1/knocks` | Body `{ "fromUserId", "toUserId", "reason"? }` (office user ids): a "Knock" button beside a person in Unifyri |
| `GET /api/v1/calls?projectId=<Unifyri project id>` | Calls linked to a project: `[{ "id", "roomId", "startedAt", "endedAt", "projectId", "participants" }]` |
| `POST /api/v1/calls/{id}/project` | Body `{ "projectId" }`: link a call to a project |

Map Unifyri ids to office ids with `presence?externalIds=…`, whose answer carries both.

## §5. Webhooks the office sends to Unifyri

An office admin registers Unifyri's endpoint with `POST /api/admin/webhooks`
(`{"url":"https://app.unifyri.com/api/webhooks/unifyri-office","events":"call.ended,knock.accepted"}`). The answer's
`secret` signs every delivery (§1). Unifyri should expose that endpoint, verify the signature, answer `2xx` quickly,
and treat `id` as an idempotency key: the office retries up to 3 times.

Body: `{ "id": "<event id>", "type": "<event>", "occurredAt": "<ISO time>", "data": { … } }`

| `type` | `data` (ids are office ids unless noted) |
| --- | --- |
| `call.ended` | `{ "callId", "roomId"?, "startedAt", "endedAt", "durationSeconds", "participants": [officeUserId], "projectId"?: "<Unifyri project id>" }` |
| `knock.accepted` | `{ "knockId", "fromUserId", "toUserId", "callId" }` |

The call log in §3 already carries Unifyri user ids; `call.ended` is for anything else Unifyri wants to do at that
moment.

## §6. Sign-in

Unifyri and the office use the same OpenID Connect provider (e.g. one Keycloak realm), so one account opens both. The
office has its own public client (`unifyri-office`) in that realm (DEPLOYMENT.md, Part 4). The office matches a
signed-in person by the token's `sub` (when it equals their Unifyri user id) or by `email`. Unifyri should make sure
each person's email at the identity provider matches the email it sends in §2.

## §7. Sign-in from Unifyri ("Open office")

People signed in to Unifyri open the office without signing in again, whatever sign-in Unifyri uses. Unifyri needs
one page, `GET /office/open?return=<url>` (any path; the deployer sets it as the office's `UNIFYRI_LOGIN_URL`):

1. If the person isn't signed in to Unifyri, sign them in first, then continue.
2. Check that `return` starts with the office's own address (per-company setting), so passes go nowhere else.
3. Make a **pass**: a JWT signed **HS256** with the office's `UNIFYRI_LAUNCH_SECRET` (per-company setting, 32+
   characters), with exactly these claims:

| Claim | Value |
| --- | --- |
| `iss` | `unifyri` |
| `aud` | `unifyri-office` |
| `sub` | the person's Unifyri user id (the same id as in §2) |
| `email` | their email |
| `iat`, `nbf` | now (seconds) |
| `exp` | now + 120 (the office refuses passes made to last more than 300 seconds) |
| `jti` | a new random id (the office accepts each pass once) |

4. Redirect to `<return>#token=<pass>`. The pass goes in the `#` part so it never reaches server logs.

Make the pass on the server, never in the browser, so the secret stays on the server. A button or menu item "Open
office" in Unifyri links to this page with `return=https://<office>/auth/unifyri`.

Reference (Node/TypeScript, no library needed):

```ts
import { createHmac, randomUUID } from 'node:crypto'

const b64 = (v: object | Buffer) => (Buffer.isBuffer(v) ? v : Buffer.from(JSON.stringify(v))).toString('base64url')

export function officePass(secret: string, user: { id: string; email: string }, now = Date.now()): string {
  const t = Math.floor(now / 1000)
  const head = b64({ alg: 'HS256', typ: 'JWT' })
  const body = b64({ iss: 'unifyri', aud: 'unifyri-office', sub: user.id, email: user.email, iat: t, nbf: t, exp: t + 120, jti: randomUUID() })
  return `${head}.${body}.${b64(createHmac('sha256', secret).update(`${head}.${body}`).digest())}`
}
```

The office's browser tests make passes exactly this way (`e2e/tests/unifyri-sign-in.spec.ts`).

The office finds the person by `sub` (their Unifyri id), then by `email`. Someone not in the office yet gets "you
aren't a member of this office yet": create them first with `user.created` (§2).

## Checklist for the Unifyri side

- [ ] Per-company settings: office URL, office company id, webhook secret (§2), office API key (§4), office event secret (§5)
- [ ] Signing and verifying (§1), with tests against the reference code
- [ ] Send `user.created` / `user.updated` / `user.deactivated` / `task.assigned` (§2), and a one-time `user.created` for existing people
- [ ] `GET v1/users/{userId}/tasks?status=open`, `POST v1/meetings/external`, `GET v1/users` with a scoped Bearer key (§3)
- [ ] Presence dots and a Knock button using the office's public API (§4)
- [ ] Receive `call.ended` and `knock.accepted` (§5)
- [ ] Same identity provider and emails (§6)
- [ ] "Open office" page and button making a pass (§7)
