# Testing

Every change is tested before it goes in. There are four layers, and CI runs all of them on every push and pull request (`.github/workflows/ci.yml`). A change is ready when all four are green.

| Layer | What it covers | Where | Run it |
| --- | --- | --- | --- |
| Unit tests (134) | Rules on their own: knock states and policy, presence, work hours and time zones, decoration rules, branding colour checks, gathering rules, webhook signatures, LiveKit tokens, AI colleague and Paperclip rules (door states, which offices to add or remove, chat lines, hire checks, engines, job files, copying a setup without secrets) | `tests/RemoteOffice.UnitTests` | `dotnet test tests/RemoteOffice.UnitTests` |
| Integration tests (53) | The real API in memory with its own database and several signed-in people on the live connection: knocks, calls, focus queue, chat privacy, coffee time and meetings, branding (admin only), decorating, uploads, public API keys, signed webhooks, companies kept apart, AI colleagues, and Paperclip agents (connect, live doors, new hires and leavers, chat tickets, tasks, pause/resume, hiring with and without approval, copying a setup, editing a job, disconnect) against a stand-in Paperclip, and what a deployment needs (first company and admin, admins adding people, people from Unifyri getting offices, encryption keys kept in a folder, which sign-in the browser uses, both sign-ins together, sign-in from Unifyri and the passes it refuses), and notifications (the push key, saving and removing a browser, who gets a push for a knock or invite, held knocks pushing only when they ring, forgetting browsers that are gone) | `tests/RemoteOffice.IntegrationTests` | `dotnet test tests/RemoteOffice.IntegrationTests` |
| Web unit tests (27) | Browser-side rules on their own: the 3D floor layout (rooms, doors, seats), walking routes that only pass through doors and hallways, who stands where from live presence, and reading notification links | `web/src/**/*.test.ts` | `cd web && npm test` |
| Browser tests (18) | The whole app in Chromium with several people in separate windows: walking to a door and knocking, Not now, waiting during Focus, chat and unread counts, status on doors, decorating, sitting in a meeting room, coffee time countdown, start meeting, company look, app name, the 3D view (doors, walking, click to knock, remembered choice), adding and chatting with an AI colleague (against a stand-in ReachFits started by the test), and connecting a Paperclip company, chatting with an agent until its reply arrives, giving it a task and pausing it, and hiring an agent with its job and editing that job (against a stand-in Paperclip), opening the office from a stand-in Unifyri without signing in again, an admin adding and removing a person, a knock outside someone's work hours waiting quietly and being answered, and the notifications offer plus answering a knock from a notification link | `e2e/tests` | see below |

Run everything .NET with `dotnet test` from the repository root.

## Browser tests

They start the API (with a fresh demo database) and the web app themselves.

```bash
cd web && npm install && cd ..
cd e2e
npm install
npx playwright install chromium   # first time only
npm test                          # or: npx playwright test --headed  to watch
```

When a test fails, `npx playwright show-report` opens screenshots and a step-by-step trace.

## Working test-first

For a new feature or a bug fix:

1. **Write the test first.** Describe the behaviour as a failing test: a rule goes in a unit test (a browser-side rule in a web unit test), anything that crosses the API or the live connection goes in an integration test, and anything a person does in the browser goes in an e2e test.
2. **Run it and watch it fail.** This shows the test really checks the new behaviour.
3. **Implement** until it passes.
4. **Run all three layers**, then push. CI runs them again and blocks the merge if anything is red.

Tips:
- Integration tests use `OfficeFactory` (one fresh office per test) and `Person` (a signed-in member whose live events you can wait for: `await omar.WaitForAsync("KnockReceived")`).
- Browser tests share one office for the whole run, like a real team, so a test that changes someone's status should set it back at the end.
- The 3D view draws on a canvas, so its browser test reads what is shown through `window.__office3d` (development builds only): `info()` lists rooms with door angles and people with positions, `screenOf(roomId)` gives a point to click, and `look(...)` moves the camera.
- No call server runs in tests. Calls are checked up to the point where both people receive valid join details; the call panel's "couldn't connect" message is checked too.
