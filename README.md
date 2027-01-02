# Unifyri Office

The virtual office from the Unifyri family. It connects to [Unifyri](https://app.unifyri.com) through its public API and webhooks, and is also sold on its own.

A virtual office for remote teams. Everyone has their own room on a shared floor plan. To talk, you knock on someone's door and they choose whether to let you in. Meeting rooms are for group calls, the lounge is for open chat, and each person can decorate their own office.

![The office floor plan](docs/screenshots/floor.png)

## What it does

- **Doors show status.** An open door means come in, a half-open door means away, and a closed door means focus, in a call, or offline.
- **Walk over and knock.** When you knock, everyone on the floor sees your avatar leave your office, walk along the hallway and knock at the door. If you're let in you step inside; otherwise you walk back. The reason for the knock stays private between the two of you.
- **Knock to talk.** Add a short reason ("Quick question about the gate API, 2 min"). The other person answers *Come in*, *In 5 min* or *Not now*. Knocks on someone in Focus, in a call or outside work hours wait and ring once they're free.
- **Notifications.** Knocks and meeting or coffee invites pop up as system notifications while you work in other apps, with *Come in* / *Not now* (or *Join*) right on them. Works in desktop browsers and Android; on iPhone add the office to the Home Screen first.
- **Meeting rooms and lounge.** Furnished rooms drawn like the rest of the plan: a conference table with chairs and a screen showing the company logo, and a lounge with sofas, armchairs, bean bags and a coffee corner. People who walk in are shown sitting in the chairs. Walk in to join the room's call. Meeting rooms can be closed so people must knock.
- **Coffee time and meetings in one click.** *Coffee time* invites everyone online to the lounge. *Start meeting* lets you pick people, a meeting room and a topic. You walk in first. People who are free get a 10-second countdown and then walk over with their mic on, unless they choose *Not now* (you're told who can't make it). People in Focus or already in a call are never moved: they just see the invitation. Offline people invited to a meeting get a direct message. Coffee time can't be called again by the same person within 5 minutes.
- **Chat.** One lounge channel for everyone, a chat for each room's call, and direct messages.
- **Your company's look.** Admins set the company name, office name, logo and three colours (brand, walls, floor) under *Company look*, with a live preview and five starting palettes. The logo shows in the top bar, on a sign at the top of the floor, in meeting rooms, on the sign-in page, as the browser tab icon, and as a "Company logo" frame people can hang in their office. Colours are checked so text always stays readable. Door status colours stay the same everywhere so they always mean the same thing.
- **Decorate your office.** Choose from 35 items: plants, bookshelves whose books open links, frames that show your own photos, furniture, window views that change between day and night with your local time, a name plate, and wall and floor styles.
- **3D view.** One click switches the floor plan to a 3D model of the same office. Turn, move and zoom around it with the mouse or your fingers. Doors swing open or shut with each person's status, people sit at their desks, knockers walk along the hallways and knock with a speech bubble, and people sit at the meeting table or on the lounge sofas. Decoration, window views (day and night by the owner's local time) and the company look carry over. Click someone's office to knock, a shared room to walk in, or your own office to decorate it. The choice is remembered per browser. The 3D code only loads when someone switches to it, so the floor plan stays as light as before, and the 3D view only redraws when something moves (a person walking, a door swinging, the camera turning), so an idle office uses almost no CPU or battery. Phones get fewer pixels and smaller shadows to stay smooth.
- **AI colleagues.** An admin adds a ReachFits marketing employee under *AI colleagues* with its ReachFits address and office key. It gets its own office: the door follows its status (open at work, half-open off work, closed if ReachFits can't be reached), the tile shows what it's doing and a badge shows what waits for people (drafts, replies, follow-ups). People click *Chat* (or its office in 3D) instead of knocking; ReachFits answers from its own data, can start research ("Contact 5 companies for CardIQ") and learns rules ("Remember: …"). Every email still waits for approval in ReachFits. AI colleagues are never pulled into coffee time or meetings and can't sign in.
- **Paperclip agents.** [Paperclip](https://github.com/paperclipai/paperclip) runs a company of AI agents (org chart, tasks, budgets). Under *AI colleagues → Paperclip agents* an admin enters the Paperclip address and a user API key (`paperclipai token board create`), picks the company, and every agent there gets an office; new hires get one by themselves and agents that are terminated lose theirs (checked every 10 seconds, `Paperclip:PollSeconds`). The door follows what each agent is doing: shut with the task on it while it works ("Working on BAR-3 · Design the login screen"), open when it's free, half-open when it's paused, being set up or needs attention, closed if Paperclip can't be reached. *Chat* sends your message as a comment on your own chat ticket with that agent in Paperclip, which wakes it; its reply shows in the chat when it has worked on it. *Give as a task* turns what you wrote into a Paperclip task assigned to the agent. Admins can pause and resume each agent. **Hire an AI agent** adds a new agent to the Paperclip company from the office. *Start from* offers 26 ready-made jobs that fill in the title, role and job description to edit: container terminal (yard, vessel and berth planners, gate coordinator, equipment planner, operations control, EDI specialist, billing analyst, HSE officer), finance (accountant, financial controller), sales and customers (sales development, proposal writer, customer support), technology (AI developer, QA, DevOps, security reviewer, application support, data analyst), people (recruiter, project manager), marketing (content lead, social media), product designer and CEO. Each job ends with the limits the agent keeps; the list is in `web/src/features/agents/hireTemplates.ts` and `specialistJobs.ts`. The form takes a name, a job title, its role in Paperclip's org chart, who it reports to, what it has to do in plain words (saved as its instructions file, `AGENTS.md`, which it reads every time it starts work), the engine it runs on (Claude Code, Codex, Gemini CLI and others set up on the Paperclip server, or *Same setup as* a teammate, without the teammate's hidden secrets) and a monthly budget. It gets an office at once; if the company needs approval for hires, its door says *Waiting for approval in Paperclip* until a board member approves. *Job* reads and changes what an agent has to do (Paperclip keeps every version). A door also says when Paperclip stopped an agent at its budget limit. Unifyri Office never runs the agents itself: Paperclip does, with its own budgets and approvals.
- **Unifyri connection.** Share one login with Unifyri, see a person's current tasks when you knock, log calls to projects, show "new task" badges on doors, and keep members in sync. It runs as a separate product connected through APIs and signed webhooks.

![The office in a company's own look](docs/screenshots/branded-floor.png)

| 3D view | Knocking in 3D |
| --- | --- |
| ![The same office in 3D](docs/screenshots/office-3d.png) | ![Knocking at a door in 3D](docs/screenshots/office-3d-knock.png) |

| Meeting room | Lounge |
| --- | --- |
| ![Meeting room with people at the table](docs/screenshots/meeting-room.png) | ![Lounge with sofas and a coffee corner](docs/screenshots/lounge.png) |

| Walking over to knock | Incoming knock | Decorate |
| --- | --- | --- |
| ![Sara knocking at Omar's door](docs/screenshots/knock-walk.png) | ![Incoming knock](docs/screenshots/knock.png) | ![Decorate your office](docs/screenshots/decorate.png) |

## Stack

| Part | Technology |
| --- | --- |
| API and live connection | ASP.NET Core 8, SignalR (Redis backplane when scaled out) |
| Database | PostgreSQL (default), SQL Server also supported, SQLite for local development; EF Core 8 |
| Calls | LiveKit (self-hosted, open source) with optional coturn relay |
| Web | React 19, TypeScript, Vite, LiveKit Components; three.js for the 3D view |
| Sign-in | Shared OpenID Connect provider (e.g. Keycloak); email-only sign-in for development |

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for how the parts fit together and [docs/OPEN_SOURCE.md](docs/OPEN_SOURCE.md) for open-source projects that can speed this up.

## Run it locally

You need the .NET 8 SDK and Node 22.

```bash
# 1. API (SQLite + demo office; email-only sign-in is on in Development)
cd src/RemoteOffice.Api
dotnet run            # http://localhost:5080

# 2. Web app (in another terminal)
cd web
npm install
npm run dev           # http://localhost:5173
```

Sign in with a demo email such as `sara@demo.local` or `omar@demo.local`. Open a second browser profile as another person to try knocking.

Calls need a LiveKit server. With Docker installed, the quickest way is to run only the LiveKit service from the compose file:

```bash
cd deploy
cp .env.example .env   # set LIVEKIT_API_SECRET=dev-only-livekit-secret-change-me-0123456789 to match appsettings.Development.json
docker compose up livekit
```

Everything else (presence, knocks, chat, decorating) works without it. If the call server can't be reached, the call panel says so.

### Database

PostgreSQL is the default. Set these two settings (or the matching environment variables):

| Setting | Environment variable | Example |
| --- | --- | --- |
| `Database:Provider` | `Database__Provider` | `Postgres` (or `SqlServer`, `Sqlite`) |
| `ConnectionStrings:Default` | `ConnectionStrings__Default` | `Host=localhost;Database=unifyri_office;Username=office;Password=…` |

To use a PostgreSQL already installed on your server:

```bash
sudo -u postgres psql -c "CREATE USER office WITH PASSWORD 'choose-a-password';"
sudo -u postgres psql -c "CREATE DATABASE unifyri_office OWNER office;"
```

The tables are created automatically the first time the API starts. On PostgreSQL the API applies database migrations at start-up, so updating to a new version keeps all your data. When you change the data model, add a migration:

```bash
dotnet tool restore
dotnet ef migrations add DescribeTheChange -p src/RemoteOffice.Infrastructure -o Persistence/Migrations
```

### Everything in Docker

```bash
cd deploy
cp .env.example .env      # change the passwords and secrets
docker compose up --build # http://localhost:8080
```

This starts the web app, API, PostgreSQL, Redis and LiveKit. Add `--profile turn` to also run a TURN relay.

## Deploy

[docs/DEPLOYMENT.md](docs/DEPLOYMENT.md) takes a fresh server to a working office: HTTPS, sign-in with the identity
provider Unifyri uses, the first company and its people, calls, the Unifyri link, Paperclip and ReachFits. The
Unifyri side of the link is specified in [docs/UNIFYRI_INTEGRATION.md](docs/UNIFYRI_INTEGRATION.md).

## Tests

Four layers, all run by CI on every push. See [docs/TESTING.md](docs/TESTING.md).

```bash
dotnet test                                   # 137 unit + 53 integration tests
cd web && npm test                            # 27 web unit tests (3D layout, walking routes, who stands where, hire templates, notification links)
cd e2e && npm install && npx playwright install chromium && npm test   # 18 browser tests
```

## Public API for connected products

Server-to-server calls use an API key in the `X-Api-Key` header. The full contract with Unifyri (both directions,
signatures, payloads) is in [docs/UNIFYRI_INTEGRATION.md](docs/UNIFYRI_INTEGRATION.md). An admin creates keys with `POST /api/admin/api-clients`.

| Endpoint | Use |
| --- | --- |
| `GET /api/v1/presence?userIds=…&externalIds=…` | Show who is available beside task assignees |
| `GET /api/v1/rooms` | Rooms and who is inside |
| `POST /api/v1/knocks` | Knock from inside another product |
| `GET /api/v1/calls?projectId=…` | Call history for a project |
| `POST /api/v1/calls/{id}/project` | Link a call to a project |

Events sent out (signed with `X-Unifyri-Office-Signature`): `call.ended`, `knock.accepted`. Events received at `POST /api/webhooks/unifyri?tenant={id}`: `task.assigned`, `user.created`, `user.updated`, `user.deactivated`.

## Project layout

The code projects keep the internal name `RemoteOffice.*`; the product name only changes what people see.

```
src/
  RemoteOffice.Domain/          entities and rules (knocks, work hours, decor)
  RemoteOffice.Realtime/        SignalR hub, presence, knocks, calls, chat, LiveKit tokens
  RemoteOffice.Infrastructure/  EF Core, demo data, decor catalog, image storage
  RemoteOffice.Connectors/      work-tool connectors (Unifyri), webhooks in and out
  RemoteOffice.Api/             host: REST endpoints, auth, public API
tests/RemoteOffice.UnitTests/         rules on their own
tests/RemoteOffice.IntegrationTests/  real API + live connection with several people
e2e/                            browser tests (Playwright)
web/                            React app (floor, 3D view, knock, call, chat, decor)
deploy/                         Dockerfiles, docker-compose, LiveKit and nginx config
docs/                           architecture, open-source references, roadmap
```
