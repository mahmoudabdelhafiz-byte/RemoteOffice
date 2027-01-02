# Deploying Unifyri Office

This guide takes a fresh Linux server to a working Unifyri Office: the office itself (web app, API, live chat and
presence), calls, sign-in with the identity provider Unifyri uses, the first company, the link with Unifyri, and the
optional AI colleagues (Paperclip agents and the ReachFits marketing employee).

Follow the parts in order. Parts 1 to 6 are needed; 7 to 9 are optional. Each part ends with a check.

> Working with Claude? Point it at this file and [UNIFYRI_INTEGRATION.md](UNIFYRI_INTEGRATION.md).
> The repository's `CLAUDE.md` tells it the same.

---

## What you are deploying

```
                      HTTPS front door (Caddy, on the server)
   office.example.com ─────────┐        calls.example.com ──────┐      paperclip.example.com ──┐
                               ▼                                ▼                               ▼
                    web (nginx, :8080)                 LiveKit (:7880, UDP 50000-50100)   Paperclip (:3100, optional)
                     │  /api /hubs /uploads                      ▲
                     ▼                                           │ call tokens
                    API (.NET 8) ──────────────────────────────────┘
                     │   │   └──── Redis (live connection backplane)
                     │   └──────── PostgreSQL (all data)
                     ├──────────── Identity provider (Keycloak or similar, shared with Unifyri): checks sign-ins
                     ├──────────── Unifyri (app.unifyri.com): tasks, call logs, people and task webhooks
                     ├──────────── Paperclip: AI agents get offices (optional)
                     └──────────── ReachFits: AI marketing employee (optional)
```

| Piece | What it does | Where it runs |
| --- | --- | --- |
| Web app | The office in the browser (floor plan, 3D view, chat, calls) | `web` container (nginx) |
| API | Everything behind it, plus the **live connection** (SignalR) that carries chat messages, presence, knocks and door changes | `api` container |
| PostgreSQL | People, rooms, chat history, settings, AI colleague links | `postgres` container (or your own) |
| Redis | Lets several API copies share the live connection; harmless with one | `redis` container |
| LiveKit | Audio and video calls (open source, self-hosted) | `livekit` container |
| coturn | Relay for calls behind strict firewalls (optional) | `coturn` container, `--profile turn` |
| Paperclip | Runs AI agents; each gets an office (optional) | `paperclip` container, `--profile paperclip` |

**The chat is part of the API.** There is no separate chat server: chat, presence and knocks travel over the API's
live connection at `/hubs/office` (WebSockets). The web container already forwards it; the front door must allow
WebSockets (Caddy does by default). With more than one API copy, all of them must use the same Redis.

---

## Part 1. The server

- **Size:** 2 vCPU and 4 GB RAM for the office and calls of a small team; 4 vCPU and 8 GB with Paperclip agents
  (each agent run uses a CPU while it works). 40 GB disk.
- **System:** Ubuntu 24.04 LTS (any Linux with Docker works).
- **Install Docker** (engine and the compose plugin): https://docs.docker.com/engine/install/ubuntu/
- **Install Caddy** (the HTTPS front door): https://caddyserver.com/docs/install#debian-ubuntu-raspbian
- **DNS:** point these names at the server's public IP (use your own domain):
  - `office.example.com`: the office
  - `calls.example.com`: calls
  - `paperclip.example.com`: only if you run Paperclip
- **Firewall:** open these ports and nothing else:

| Port | For |
| --- | --- |
| 80, 443 TCP | Caddy (HTTPS and certificates) |
| 7881 TCP | LiveKit media over TCP (fallback) |
| 50000-50100 UDP | LiveKit media |
| 3478 TCP and UDP | coturn, only with `--profile turn` |

```bash
sudo ufw allow 80,443/tcp && sudo ufw allow 7881/tcp && sudo ufw allow 50000:50100/udp && sudo ufw enable
```

**Check:** `docker compose version` and `caddy version` both print a version; `dig +short office.example.com` prints the server's IP.

---

## Part 2. Get the code and fill in the settings

```bash
git clone https://github.com/mahmoudabdelhafiz-byte/RemoteOffice.git
cd RemoteOffice/deploy
cp .env.example .env
```

Make the secrets (run once per value and paste the output):

```bash
openssl rand -hex 32
```

Edit `deploy/.env`. Everything in it is explained below; for production set at least:

```ini
PUBLIC_URL=https://office.example.com
WEB_BIND=127.0.0.1                  # only Caddy reaches the web app

POSTGRES_PASSWORD=<openssl rand -hex 32>

AUTH_AUTHORITY=https://id.example.com/realms/<realm>    # Part 4
AUTH_AUDIENCE=unifyri-office
AUTH_CLIENT_ID=unifyri-office
DEV_LOGIN=false                     # never true in production
AUTH_DEV_SIGNING_KEY=<openssl rand -hex 32>   # still required to start; unused while DEV_LOGIN=false
SEED_DEMO=false                     # no demo people

BOOTSTRAP_COMPANY=Barmageyat        # Part 5: created on the first start only
BOOTSTRAP_ADMIN_EMAIL=<the admin's sign-in email>
BOOTSTRAP_ADMIN_NAME=<the admin's name>
BOOTSTRAP_TIME_ZONE=Africa/Cairo

LIVEKIT_API_KEY=office
LIVEKIT_API_SECRET=<openssl rand -hex 32>
LIVEKIT_PUBLIC_URL=wss://calls.example.com
```

All settings, for reference (the environment variable name is the setting with `__` for `:`):

| `.env` | API setting | Meaning |
| --- | --- | --- |
| `PUBLIC_URL` | `Cors:Origins:0` | The address people open. The API only accepts browser calls from here. |
| `POSTGRES_PASSWORD` | in `ConnectionStrings:Default` | Database password. To use your own PostgreSQL instead, set `ConnectionStrings__Default` on the `api` service and remove `postgres`. |
| `AUTH_AUTHORITY` | `Auth:Authority` | The identity provider's issuer URL. Empty = development sign-in only. |
| `AUTH_AUDIENCE` | `Auth:Audience` | The audience the API expects in access tokens. |
| `AUTH_CLIENT_ID` | `Auth:ClientId` | The web app's client at the identity provider. |
| (none) | `Auth:Scope` | Scopes the web app asks for; default `openid profile email offline_access`. |
| `DEV_LOGIN` | `Auth:DevLoginEnabled` | Email-only sign-in. Anyone can enter as anyone: development only. |
| `AUTH_DEV_SIGNING_KEY` | `Auth:DevSigningKey` | Signs development tokens; 32+ characters. |
| `SEED_DEMO` | `Seed:Demo` | Fills an empty database with a demo company. |
| `BOOTSTRAP_*` | `Bootstrap:*` | The real company and first admin, created on the first start (Part 5). |
| (fixed) | `DataProtection:KeysPath` | Folder for the keys that encrypt saved AI colleague keys. Compose keeps it in the `keys` volume. **Never delete that volume**: saved keys would become unreadable. |
| `LIVEKIT_API_KEY`, `LIVEKIT_API_SECRET` | `LiveKit:ApiKey`, `LiveKit:ApiSecret` | Shared between the API and LiveKit. |
| `LIVEKIT_PUBLIC_URL` | `LiveKit:Url` | How browsers reach LiveKit. |
| `UNIFYRI_*` | `Connectors:Unifyri:*` | Part 7. |
| `PAPERCLIP_*`, provider keys | Paperclip container | Part 8. |
| `PAPERCLIP_POLL_SECONDS` | `Paperclip:PollSeconds` | How often Paperclip agents' doors are refreshed (default 10). |
| `AGENTS_POLL_SECONDS` | `Agents:PollSeconds` | How often ReachFits colleagues are checked (default 60). |
| (none) | `Presence:IdleMinutes` | Minutes without activity before someone shows as away (default 10). |
| (none) | `Assets:MaxBytes` | Largest upload (default 5 MB). |

**Calls on a public server:** edit `deploy/livekit.yaml` and set `use_external_ip: true`, so browsers get the server's
public address.

**Check:** `grep -c change-me deploy/.env` prints `0`.

---

## Part 3. Start it and put HTTPS in front

```bash
cd RemoteOffice/deploy
docker compose up -d --build
docker compose ps            # web, api, postgres, redis, livekit: running
docker compose logs api | tail -20
```

The API creates the database tables on its first start (and applies new migrations on every update, keeping data).

HTTPS front door:

```bash
sudo cp RemoteOffice/deploy/Caddyfile.example /etc/caddy/Caddyfile
sudo nano /etc/caddy/Caddyfile       # replace the example names with yours; remove paperclip.* if unused
sudo systemctl reload caddy
```

Caddy gets and renews certificates by itself, and forwards WebSockets (the live connection and LiveKit signalling).

**Check:** `curl -s https://office.example.com/health` prints `{"status":"ok"}`; opening `https://office.example.com`
shows the sign-in page (the **Sign in** button appears after Part 4).

---

## Part 4. Sign-in with the identity provider

The office uses the same accounts as Unifyri: the same identity provider (OpenID Connect, e.g. Keycloak), same email.
The browser signs in there with the authorization code flow and PKCE; the API checks every access token.

**In Keycloak** (other providers have the same settings under other names), in the realm Unifyri uses:

1. **Clients → Create client**
   - Client ID: `unifyri-office` (= `AUTH_CLIENT_ID`)
   - Client authentication: **Off** (a browser app keeps no secret)
   - Standard flow: **On**; Direct access grants: Off
   - Valid redirect URIs: `https://office.example.com/auth/callback`
   - Valid post logout redirect URIs: `https://office.example.com/`
   - Web origins: `https://office.example.com`
   - Advanced → Proof Key for Code Exchange: **S256**
2. **Audience** (the API only accepts tokens meant for it): Client scopes → `unifyri-office-dedicated` → Add mapper →
   By configuration → **Audience** → Included Client Audience: `unifyri-office`, Add to access token: **On**.
3. **Email in the access token:** the default `email` scope must be assigned to the client (it is by default). The API
   finds people by the token's `email`, or by `sub` when it equals the person's Unifyri id.
4. **Staying signed in:** keep `offline_access` (or plain refresh tokens) allowed for the client; the web app renews
   tokens in the background.

Then in `deploy/.env`: `AUTH_AUTHORITY=https://id.example.com/realms/<realm>` (the realm's issuer URL, as shown in
`https://id.example.com/realms/<realm>/.well-known/openid-configuration` → `issuer`), and restart:

```bash
docker compose up -d api
```

**Check:** `curl -s https://office.example.com/api/auth/config` shows your authority and `"devLogin":false`; the sign-in
page shows **Sign in**, which goes to the identity provider and back. Someone without an office account sees
"this account isn't a member of the office yet".

### Part 4b. Sign-in from Unifyri (people signed in to Unifyri work directly)

With this on, someone signed in to Unifyri clicks **Open office** there and is in the office, without signing in
again, whatever sign-in Unifyri itself uses. Unifyri's server gives their browser a pass valid for up to 5 minutes and
usable once; the office checks it and starts a normal 12-hour office session. When that session ends, the login
screen's **Sign in with Unifyri** button goes through Unifyri and straight back.

```ini
UNIFYRI_LAUNCH_SECRET=<openssl rand -hex 32; the same value goes into Unifyri>
UNIFYRI_LOGIN_URL=https://app.unifyri.com/office/open     # Unifyri's "Open office" page
AUTH_DEV_SIGNING_KEY=<openssl rand -hex 32>                # signs office sessions; required with this on
```

Then `docker compose up -d api`. What Unifyri must build for this is in
[UNIFYRI_INTEGRATION.md](UNIFYRI_INTEGRATION.md) §7. It works alongside Part 4 or on its own.

**Check:** the login page shows **Sign in with Unifyri**; from Unifyri, **Open office** lands in the office signed in.
Someone not yet in the office sees "you aren't a member of this office yet".

---

## Part 5. The first company and its people

On its first start, with `SEED_DEMO=false` and `BOOTSTRAP_COMPANY` and `BOOTSTRAP_ADMIN_EMAIL` set, the API creates:

- the company and its office (a meeting room and a lounge to start with),
- the first admin, with their own office.

It runs once: nothing is added when a company already exists, so the settings can stay. The log line
`Created company … (id …)` shows the **company id**, needed for Unifyri webhooks (Part 7). Find it later with:

```bash
docker compose exec postgres psql -U office -d unifyri_office -c 'SELECT "Id", "Name" FROM "Tenants";'
```

The admin signs in with that email. **More people** come in either way; each gets their own office:

- **From Unifyri** (Part 7): people created there arrive by webhook.
- **Added by an admin:** **People** in the top bar → email, name, job title, time zone → **Add person**. The same
  screen lists everyone and removes people (they can't sign in any more and their office goes). For scripts, the
  same is `POST /api/admin/members` and `DELETE /api/admin/members/{id}` with an admin's token.

An email belongs to one person only. The person must have an account with that email at the identity provider (or
in Unifyri, with sign-in from Unifyri).

In the office the admin can then set the company name, logo and colours (**Branding**), rooms, and work hours.

**Check:** the admin signs in and sees their office, the meeting room and the lounge.

---

## Part 6. Calls

Calls need LiveKit reachable at `LIVEKIT_PUBLIC_URL` (`wss://calls.example.com` through Caddy) plus the UDP ports from
Part 1, and `use_external_ip: true` in `deploy/livekit.yaml`.

For people behind strict company firewalls, add the TURN relay: `docker compose --profile turn up -d` (opens 3478).

**Check:** two people in different networks knock, accept, and see and hear each other. If the call panel says the
call server can't be reached, check the Caddy entry for `calls.*` and the UDP ports.

---

### Part 6b. Notifications (knocks reach people in other apps)

Nothing to set up. The office sends knocks and meeting or coffee invites as system notifications (Web Push), so
people hear them while they work in another app or tab. It needs HTTPS (Part 3).

- The server makes its push key on first use and keeps it in the database, encrypted with the `keys` volume. Don't
  delete that volume: a new key means everyone has to turn notifications on again.
- Each person turns them on once per browser: the office offers it at the bottom left, or status menu → *Turn on
  notifications*. The browser then asks for permission.
- The notification has buttons: *Come in* / *Not now* for a knock, *Join* / *Not now* for an invite. Clicking opens
  the office (or brings it to the front) and answers.
- The browser must be running (it can be minimised, with the office tab closed). On a phone, Android Chrome works
  as is. On iPhone and iPad (iOS 16.4 or later) people first add the office to the Home Screen (Share → *Add to
  Home Screen*), open it from there and turn notifications on.
- Optional: `Push__Subject` (a `mailto:` or the site address push services can contact; defaults to `PUBLIC_URL`),
  or fixed keys in `Push__PublicKey` and `Push__PrivateKey`.
- Outgoing HTTPS from the API container to the browsers' push services (Google, Mozilla, Apple, Microsoft) must be
  allowed.

**Check:** turn notifications on, minimise the browser, have someone knock: a notification with *Come in* appears.

---

## Part 7. Unifyri (optional, recommended)

What the link gives:

- People created, changed or deactivated in Unifyri appear, change or leave in the office (webhooks).
- A task assigned in Unifyri shows as a badge on the person's door (webhook).
- When you knock, the office shows the person's current Unifyri tasks.
- When a call ends, Unifyri gets the call log for the project.
- Unifyri can show who is available beside task assignees, list rooms, start knocks and read call history (the
  office's public API), and receive `call.ended` and `knock.accepted` events.

What Unifyri itself must have is specified exactly in [UNIFYRI_INTEGRATION.md](UNIFYRI_INTEGRATION.md). That work is
done in the Unifyri repository.

Office side, in `deploy/.env`, then `docker compose up -d api`:

```ini
UNIFYRI_ENABLED=true
UNIFYRI_BASE_URL=https://app.unifyri.com/api/      # ends with a slash
UNIFYRI_API_KEY=<a key Unifyri issues for the office>
UNIFYRI_WEBHOOK_SECRET=<openssl rand -hex 32; the same value goes into Unifyri>
```

Then, as the office admin (token as in Part 5):

```bash
# 1. A key Unifyri uses to call the office's public API (shown once; store it in Unifyri's settings)
curl -X POST https://office.example.com/api/admin/api-clients -H "Authorization: Bearer <admin token>" \
  -H "Content-Type: application/json" -d '{"name":"Unifyri"}'

# 2. Where the office sends its events (the reply's "secret" signs them; store it in Unifyri's settings)
curl -X POST https://office.example.com/api/admin/webhooks -H "Authorization: Bearer <admin token>" \
  -H "Content-Type: application/json" \
  -d '{"url":"https://app.unifyri.com/api/webhooks/unifyri-office","events":"call.ended,knock.accepted"}'
```

In Unifyri, set the office's webhook address to
`https://office.example.com/api/webhooks/unifyri?tenant=<company id from Part 5>` with `UNIFYRI_WEBHOOK_SECRET`.

**Check:** create a person in Unifyri: they appear in the office with an office of their own. Assign them a task: a
badge shows on their door. `docker compose logs api | grep -i unifyri` shows no errors.

---

## Part 8. Paperclip AI agents (optional)

[Paperclip](https://github.com/paperclipai/paperclip) (MIT licence) runs a company of AI agents. Connected to the
office, each agent gets an office, its door shows what it's working on, people chat with it and give it tasks, and
admins hire new agents with a job description, pause or resume them. Paperclip runs the agents; the office never does.

**Run Paperclip** on the same server (or anywhere reachable over HTTPS):

```ini
# deploy/.env
PAPERCLIP_REF=master                       # better: a release tag, for repeatable builds
PAPERCLIP_PUBLIC_URL=https://paperclip.example.com
ANTHROPIC_API_KEY=...                      # for Claude Code agents
OPENAI_API_KEY=...                         # for Codex agents
GEMINI_API_KEY=...                         # for Gemini agents (restricted to the Gemini API)
```

```bash
docker compose --profile paperclip up -d --build      # builds from Paperclip's GitHub repository
docker compose exec -it paperclip pnpm paperclipai onboard   # first start: choose "authenticated" → "public"
docker compose logs paperclip | tail -30              # look for errors and any one-time claim URL
```

Open `https://paperclip.example.com`, create your Paperclip account and a company (Paperclip's own guides:
`docs/deploy/` in its repository), then make a **user API key** for the office:

```bash
docker compose exec paperclip pnpm paperclipai token board create --name unifyri-office --never-expires
```

If the container has no `pnpm`, use `npx paperclipai …` instead.

The office reaches Paperclip at its HTTPS address (`https://paperclip.example.com`). It refuses plain `http://` except
on the same machine.

**Connect** in the office: **AI colleagues → Paperclip agents** → address and key → **Find my companies** → pick the
company → **Connect company**. Every agent gets an office within seconds.

**Hire** from the office: **Hire an AI agent**. *Start from* offers 26 ready-made jobs (container terminal, finance, sales and
customers, technology, people, marketing). Pick the engine (only engines whose
keys are set work) and a monthly budget. If the Paperclip company requires approval for hires, the new agent's door
says so until a board member approves it in Paperclip.

Things to know:

- **Budgets:** Paperclip stops an agent at its budget limit, and by default also blocks usage it can't price. The door
  then says "Stopped: budget limit in Paperclip"; fix it in Paperclip's Costs page.
- **Data for agents:** an agent only works with what it can reach: files attached to its tasks, its engine's tools,
  and connections you give it in Paperclip. The terminal planners need read-only access to terminal data before they
  can plan.
- **Saved keys** are encrypted with the keys in the `keys` volume (Part 2).

**Check:** the agents' offices show "Free for new work"; a chat message gets a reply in the chat window once the agent
has worked on it.

---

## Part 9. ReachFits marketing employee (optional)

ReachFits (the MarketingIQ repository) can run an AI marketing employee. Deploy ReachFits by its own guide
(`docs/marketing-employee.md` and `docs/cpanel-passenger.md` in that repository). Then in the office: **AI colleagues
→ Add a ReachFits marketing employee** with the ReachFits address and its employee API key. It gets an office and
answers chat at once.

---

## Updating

```bash
cd RemoteOffice && git pull
cd deploy && docker compose up -d --build
docker compose --profile paperclip up -d --build      # if you run Paperclip
```

Database migrations run on start and keep data. The `pgdata`, `uploads`, `keys` and `paperclip` volumes hold
everything that must survive.

## Backups

```bash
# Database (daily, keep several)
docker compose exec -T postgres pg_dump -U office unifyri_office | gzip > office-$(date +%F).sql.gz
# Uploads and encryption keys
docker run --rm -v unifyri-office_uploads:/u -v unifyri-office_keys:/k -v "$PWD":/b alpine \
  tar czf /b/office-files-$(date +%F).tgz /u /k
# Paperclip (stop it first for a consistent copy)
docker run --rm -v unifyri-office_paperclip:/p -v "$PWD":/b alpine tar czf /b/paperclip-$(date +%F).tgz /p
```

Restore the database with `gunzip -c office-<date>.sql.gz | docker compose exec -T postgres psql -U office unifyri_office`.

## Test accounts

There are no passwords in the office itself: people sign in through the identity provider or Unifyri. To try it on
your own machine or a private test server, turn on the demo and the email test sign-in:

```ini
DEV_LOGIN=true
SEED_DEMO=true
```

Then type one of these emails on the sign-in page (no password):

| Email | Who |
| --- | --- |
| `admin@demo.local` | Admin User, the company admin (AI colleagues, branding, rooms) |
| `sara@demo.local`, `omar@demo.local`, `lina@demo.local`, `youssef@demo.local`, `nour@demo.local` | Team members |

With the demo off and `BOOTSTRAP_ADMIN_EMAIL` set, the admin is that email instead. The demo is only added to an
**empty** database: if the database was created without it, turning `SEED_DEMO` on later adds nothing (ask before
deleting the `pgdata` volume to start over). Never leave `DEV_LOGIN=true` on a public server: anyone could sign in as
anyone.

## When something doesn't work

| Symptom | Look at |
| --- | --- |
| Want to try it before sign-in is set up | Test accounts, below |
| "link from Unifyri has expired or was already used" | Open the office from Unifyri again; same `UNIFYRI_LAUNCH_SECRET` both sides; server clocks right |
| Sign-in page has no **Sign in** button | `AUTH_AUTHORITY` empty; `curl https://office.example.com/api/auth/config` |
| Sign-in loops or says "didn't finish" | Keycloak redirect URI must be exactly `https://office.example.com/auth/callback`; Web origins set |
| "isn't a member of the office yet" | No office account with that email: add them (Part 5) or create them in Unifyri |
| Signed in, then everything says 401 | The access token lacks the `unifyri-office` audience (Part 4, step 2) |
| Chat or presence doesn't update live | WebSockets blocked between browser and `/hubs/office`; check the front door |
| No notification when someone knocks | Notifications turned on in *that* browser (status menu); browser still running; site allowed in the browser's and system's notification settings (Windows Focus assist, macOS Focus, phone Do Not Disturb); on iPhone, opened from the Home Screen; API can reach the internet. No notification shows while the office tab is in front: it rings there instead |
| A knock doesn't ring | The person turned on work hours and it's outside them: knocks wait and they see a quiet card instead. Work hours are off by default; each person sets them in the status menu → Work hours |
| Calls fail | Part 6: `LIVEKIT_PUBLIC_URL`, UDP 50000-50100, `use_external_ip: true`, TURN |
| AI colleagues all "can't be reached" after an update | The `keys` volume was lost; re-enter the keys in **AI colleagues** |
| Paperclip agents "Paused" or "Stopped: budget limit" | Paperclip's Costs and agent pages |
| Unifyri webhooks rejected (401) | Same `UNIFYRI_WEBHOOK_SECRET` both sides; server clocks within 5 minutes |

Logs: `docker compose logs -f api` (office), `docker compose logs -f livekit`, `docker compose logs -f paperclip`.
