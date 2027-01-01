# Unifyri Office: notes for Claude

Unifyri Office is a virtual office for remote teams: a floor plan (and 3D view) with an office and door for each
person, knocks, calls, chat, and AI colleagues. Code projects keep the internal name `RemoteOffice.*`.

## If you are asked to deploy it

Follow [docs/DEPLOYMENT.md](docs/DEPLOYMENT.md) part by part, and run each part's check before moving on. In short:

1. Server with Docker and Caddy, DNS for `office.*`, `calls.*` (and `paperclip.*`), firewall ports.
2. `deploy/.env` from `deploy/.env.example`; every `change-me` replaced; `DEV_LOGIN=false`, `SEED_DEMO=false` in production.
3. `cd deploy && docker compose up -d --build`, then `deploy/Caddyfile.example` → `/etc/caddy/Caddyfile`.
4. Sign-in: identity provider client (Keycloak steps in Part 4) and/or sign-in from Unifyri (Part 4b).
5. First company and admin come from `BOOTSTRAP_*` on the first start; note the company id in the log.
6. Calls: `use_external_ip: true` in `deploy/livekit.yaml`, UDP 50000-50100 open.
7. Unifyri link (Part 7), Paperclip (Part 8, `docker compose --profile paperclip`), ReachFits (Part 9) as needed.

Ask the person before anything that can't be undone: deleting volumes (`pgdata`, `uploads`, `keys`, `paperclip`),
dropping the database, or changing DNS. Losing the `keys` volume makes every saved AI colleague key unreadable.
Never turn on `DEV_LOGIN` on a public server: it lets anyone sign in as anyone. For local testing, the demo
accounts are in DEPLOYMENT.md under "Test accounts" (email only, no passwords).

## If you are working in the Unifyri repository

The Unifyri side of the integration is specified in [docs/UNIFYRI_INTEGRATION.md](docs/UNIFYRI_INTEGRATION.md): the
signature format with a test vector, the webhooks Unifyri sends, the REST endpoints it exposes, the office API it can
call and the events it receives. The office side already exists and is tested; don't change the contract from the
Unifyri side. If a path must differ, use the office's `Connectors__Unifyri__*Path` settings.

## If you are changing this code

- Read `README.md` (what it does, how to run it) and `docs/TESTING.md` (four test layers).
- Tests first. Run before pushing:
  - `dotnet test` (unit and integration)
  - `cd web && npm test && npm run lint && npx tsc --noEmit -p .`
  - `cd e2e && npm test` (browser tests)
- Database changes need a migration: `dotnet ef migrations add <Name> -p src/RemoteOffice.Infrastructure -o Persistence/Migrations`.
- Don't put real people's names in sample data, placeholders or defaults.
