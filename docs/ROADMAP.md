# Roadmap

Status against the plan. Done means built and covered by tests or the browser test.

## Phase 0: Foundation
- [x] Solution structure (Domain, Realtime, Infrastructure, Connectors, Api, tests) and React app
- [x] docker-compose with PostgreSQL, Redis, LiveKit, optional coturn
- [x] PostgreSQL as the default database (SQL Server and SQLite still supported)
- [x] Sign-in: shared OIDC (config) and development email sign-in
- [x] CI: build, tests, Docker images
- [ ] Staging deployment on the VPS
- [x] EF Core migrations for PostgreSQL (applied at start-up)

## Phase 1: Office and presence
- [x] Floor plan from room grid positions; doors show status
- [x] Presence from connections, idle → Away, Focus with end time, work hours and time zones
- [ ] Admin layout editor (add and move rooms in the browser; today rooms come from data)

## Phase 2: Knock and 1:1 calls
- [x] Knock with reason; Come in / In 5 min / Not now; 60-second ring; queue during Focus, calls and outside work hours
- [x] LiveKit tokens and call records; call panel
- [x] Offline knock leaves a direct message
- [x] Knocker walks to the door on everyone's screen (hallways and side corridors), knocks, steps inside on accept, walks back otherwise; late joiners see people waiting at doors

## Phase 3: Meeting rooms and chat
- [x] Walk into meeting rooms and lounge; live occupancy; closed-door meeting rooms; capacity
- [x] Lounge chat, room chat, direct messages, unread counts
- [x] Browser notifications when the tab is in the background (Web Push, with answer buttons)
- [ ] Knock to join a closed meeting room (today: message the people inside)

## Gatherings
- [x] Coffee time: invite everyone online to the lounge (10-second countdown, mic on, "Not now", 5-minute cooldown)
- [x] Start meeting: pick people, a meeting room and a topic; capacity checked; closed doors don't block invitees
- [x] Busy people (Focus, in a call) are never moved; offline meeting invitees get a direct message
- [ ] Scheduled gatherings (e.g. daily standup at 09:30 from the Unifyri calendar)
- [ ] Admin setting: who may call coffee time

## Phase 4: Office decoration
- [x] 35-item catalog, wall/floor/desk/window spots, colour options, wall colour, wallpaper, floor type
- [x] Image upload for frames (type and size checked), library links (https only), labels, name plate
- [x] Day/night window by the owner's local time; live updates to everyone
- [ ] Image resizing and thumbnails (ImageSharp)
- [ ] Admin screens: enable/disable items per company, company-branded items

## Company branding
- [x] Company name, office name, logo and brand/wall/floor colours, set by admins with a live preview and palettes
- [x] Applied everywhere: top bar, floor sign, meeting rooms, sign-in page, tab title and icon, "Company logo" wall frame
- [x] Readability checks on colours (server and browser); status colours stay fixed
- [ ] Per-company sign-in address (e.g. company.office.example.com) so the sign-in page shows the right brand on a new device

## 3D view
- [x] Floor plan / 3D switch, remembered per browser; three.js loaded only when used
- [x] Rooms, low cut-away walls, doors that swing with status, status lamps, flat room names on the hallway floor
- [x] Furniture for offices, meeting rooms (table sized to capacity) and lounge; decoration items and window views carried over
- [x] Live people: seated at desks and meeting tables, walking along hallways and corridors, knocking and waiting at doors
- [x] Click to knock, walk in or decorate; hover hint; reset view; day and night by your local time
- [ ] Avatars that use people's profile photos
- [ ] Follow a person with the camera; fly to a room from the chat list
- [ ] Use the 3D view in the admin layout editor (drag rooms on the 3D floor)

## AI colleagues
- [x] Admin adds a ReachFits marketing employee (address + office key, checked on add; key stored with Data Protection)
- [x] Own office in the first free cell; removed with the colleague
- [x] Door and tile follow its live status (polled every minute); badge for what waits for people
- [x] Chat instead of knocking (floor plan and 3D); asker's name passed to ReachFits
- [x] Never moved by coffee time or meetings; can't sign in; not in direct messages
- [ ] Your avatar walks in and sits with the AI colleague while you chat
- [ ] Other AI colleague types (any service with the same status/chat API)

## Paperclip agents
- [x] Admin connects a Paperclip company (address + user API key, companies listed to pick from; key stored with Data Protection)
- [x] Every agent gets an office; new hires get one and terminated agents lose theirs on the next sync
- [x] Door follows live work: shut with the task while working, open when free, half-open when paused/setting up/in error, closed when unreachable
- [x] Chat as comments on a per-person chat ticket (wakes the agent); replies shown as they arrive
- [x] Give an agent a task from its chat; admins pause and resume agents
- [x] Hire an agent from the office: name, title, manager, job in plain words (its instructions file), engine or a teammate's setup, monthly budget
- [x] Paperclip's hire approval respected (door: waiting for approval); budget stops shown on the door
- [x] Read and change an agent's job (instructions file, versioned in Paperclip)
- [x] Ready-made jobs in the hire form (accountant, AI developer, yard planner, vessel planner, CEO, QA, designer, content lead) and a role picker
- [x] 18 more specialist jobs: terminal (berth, gate, equipment, operations control, EDI, billing, HSE), sales, support, recruiting, project management, DevOps, security, application support, data, finance, social media
- [ ] Work schedules from the office (repeating tasks in Paperclip)
- [ ] Draft a job description from one line (e.g. by the CEO agent) before hiring
- [ ] Use Paperclip's live events stream instead of polling
- [ ] Unifyri tickets and Paperclip tasks kept in step (Unifyri as Paperclip's ticket system)
- [ ] Agents join meetings in a meeting room and report on their work

## Phase 5: Unifyri integration
- [x] Public API v1 with API keys; presence by external id; knocks from Unifyri; call history by project
- [x] Signed webhooks out (call.ended, knock.accepted) and in (task.assigned, user.created/updated/deactivated)
- [x] Unifyri connector: current tasks on knock, call logging (endpoint paths configurable)
- [ ] Confirm Unifyri's real API paths and auth, then set `Connectors:Unifyri`
- [ ] Embeddable "who's available + knock" widget for Unifyri
- [ ] Unifyri side: presence dots next to assignees, call log on projects

## Phase 6: Hardening and launch prep
- [ ] Redis-backed presence and occupancy for more than one API instance
- [ ] TURN tested from corporate networks and mobile hotspots
- [ ] Load test: 50 people on one floor, 3 meeting rooms at once
- [ ] Company sign-up and invites
- [ ] Pricing: standalone per seat vs. Unifyri add-on

## Deployment
- [x] Sign-in through the shared identity provider in the web app (code flow with PKCE, background renewal)
- [x] First company, office and admin created from settings on the first start
- [x] Admins add people; people from Unifyri get an office
- [x] Encryption keys for saved secrets kept in a folder that survives redeploys
- [x] Deployment guide and Unifyri integration contract
- [x] Sign-in from Unifyri: people signed in to Unifyri open the office directly (one-time, short-lived pass)
- [x] People screen for admins: add a person (own office at once), see everyone, remove someone

## Work hours
- [x] Work hours are off by default (online = in the office); anyone can turn them on and set hours and days (status menu → Work hours)
- [x] Outside them a knock doesn't ring: the person sees a quiet "waiting at your door" card and can still let them in
- [x] The knocker is told the real reason (work hours over, door shut to focus, or in a meeting)
