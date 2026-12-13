# Architecture

The browser talks to three things. It uses REST for data, SignalR for live events (presence, knocks, chat, room changes), and WebRTC to LiveKit for audio, video and screen share. Unifyri talks to the office only through the public API and signed webhooks. Both products use one identity provider.

```
 Browser (React)
   │  REST /api/*         │  SignalR /hubs/office      │  WebRTC
   ▼                      ▼                            ▼
 ┌─────────────────────────────────────┐        ┌──────────────┐
 │ RemoteOffice.Api (ASP.NET Core 8)   │        │ LiveKit      │
 │  endpoints · auth · OfficeHub       │──token─▶│ + coturn     │
 └──────┬───────────────┬──────────────┘        └──────────────┘
        │               │ Redis backplane (when scaled out)
   PostgreSQL         Redis
        ▲
        │ REST /api/v1 (X-Api-Key) + signed webhooks both ways
     Unifyri
```

## Projects and what depends on what

| Project | Holds | Depends on |
| --- | --- | --- |
| Domain | Entities, knock state machine, `KnockPolicy`, `WorkHours`, `DecorRules`, `IOfficeStore` | nothing |
| Connectors | `IWorkConnector`, Unifyri connector, webhook signing and outgoing delivery | Domain |
| Realtime | `OfficeHub`, presence tracker, room occupancy, knock/call/chat services, LiveKit tokens | Domain, Connectors |
| Infrastructure | `AppDbContext`, `EfOfficeStore`, seed data, decor catalog, image storage | Domain |
| Api | Host, REST endpoints, auth (OIDC, dev tokens, API keys), public API, incoming webhooks | all |

Realtime and Connectors use only the ASP.NET Core shared framework, with no database library. So the hub and its rules can move into a separate service later without changes.

## Key flows

**Knock**
1. The browser calls `Knock(toUserId, reason)` on the hub.
2. `KnockPolicy` uses the target's presence and work hours to decide what happens. Available or Away: ring now. Focus, in a call, or outside work hours: wait in a queue. Offline: leave a direct message instead.
3. A ringing knock reaches the target as `KnockReceived`, with the knocker's current Unifyri tasks attached.
4. The answer is `AnswerKnock(knockId, Accept | InFiveMinutes | Decline)`. *Accept* creates a `CallSession` and sends each person `CallReady` with their own LiveKit token. *In 5 min* rings again after five minutes.
5. Every change to a knock is also broadcast to the whole office as `DoorKnock` (who, whose door, status, no reason). Browsers use it to draw the knocker walking to the door and waiting there. When the knock is accepted, the guest is added to the host office's occupancy and is drawn inside it. The walking routes along hallways and side corridors are worked out in the browser (`web/src/features/walk`).
6. `OfficeTimersService` runs every five seconds. It expires knocks that rang for 60 seconds, rings queued knocks once the person is free, rings snoozed knocks again, ends Focus when its time is up, and marks idle members Away.

**Presence**
- Status comes from live connections (several tabs count as one person) plus the status the person sets.
- While someone is in a call they show *In a call*. Afterwards their previous status returns.
- Managers see current status only. Presence history (`PresenceLog`) is kept for the person's own view and team-level statistics, never as a timeline of one member.

**Decorate**
- `PUT /api/rooms/{id}/decor` replaces the whole room layout in one go: theme plus placed items. `DecorRules` checks slots, colour options, https-only links and image permissions.
- Other people's floors refresh through the `RoomDecorChanged` event.
- Uploads are checked by their actual file contents (JPG/PNG/WebP, 5 MB) and stored per company. Admins can turn uploads off.

## Coffee time and meetings

`GatheringService` handles *Coffee time* (everyone online, to the lounge) and *Start meeting* (chosen people, to a meeting room). The organizer enters the room first. Each invitee gets `GatheringInvite`, with `AutoJoinSeconds` = 10 if they're free (door open or away) or null if they're in Focus or a call. `GatheringRules` decides this, and busy people are never moved. Joining goes through `JoinGathering`, which checks the invitation and ignores a closed meeting-room door. "Not now" sends `GatheringDeclined` to the organizer. Open invitations live in memory (`GatheringRegistry`) for 15 minutes.

## Company branding

Each company (tenant) has a name, logo and three colours: brand (buttons, highlights, top bar), walls and floor. `PUT /api/admin/branding` checks them with `BrandingRules`: the floor must keep dark text readable (contrast 7:1) and walls must stand out from the floor (3:1). It then sends `BrandingChanged` to everyone in the company. The browser applies the colours as CSS variables (`--brand`, `--brand-ink`, `--wall`, `--paper`), and hallway and grid shades are mixed from them. Status colours are not brandable.

## Database

PostgreSQL is the default and uses EF Core migrations (`src/RemoteOffice.Infrastructure/Persistence/Migrations`), applied at start-up. SQLite (local development) and SQL Server create the schema directly.

## Sign-in

| Mode | When | How |
| --- | --- | --- |
| Shared OIDC | Production | Set `Auth:Authority`. On first request the token's `sub` or `email` is matched to an office member, and the office's own claims (`ro_uid`, `ro_tid`, `ro_admin`) are added. |
| Development tokens | Local | `Auth:DevLoginEnabled` + `Auth:DevSigningKey`; `POST /api/auth/dev-login` with an email. |
| API keys | Connected products | `X-Api-Key`; only a SHA-256 hash is stored. |

SignalR sends the token as `access_token` in the query string because browsers can't set headers on WebSockets.

## Scaling notes

- Presence and room occupancy live in memory in v1, so run one API instance. To run more, add a Redis-backed `IPresenceTracker` and `IRoomOccupancy`. The SignalR Redis backplane is already wired: set `ConnectionStrings:Redis`.
- LiveKit should run on its own server or VPS once calls are regular. LiveKit Cloud is a drop-in fallback because only `LiveKit:Url` and the keys change.
- The schema is created with `EnsureCreated`. Switch to EF Core migrations before the first production release.
