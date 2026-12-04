# Splitbox web panel

The coach and manager panel: what the app's «Gestión» does, on a computer. Athletes keep training from the app.

## How it is built

- **ErgApp.Web**: Blazor WebAssembly, static files only. It talks to the same API as the app, with the same
  permissions, by the API's public address (`config.json`, written by the container from `SPLITBOX_API_URL`).
  - `Services/`: the API client (`Api`, short token in memory, renewed from an HttpOnly cookie), the session,
    error texts (`Problems`), languages and formats.
  - `Features/`: the logic of each screen, testable without a browser (`LiveDesk`, `WeekPlanner`…). Pages only
    show it.
  - `Resources/WebTexts*.resx`: every text, in English (neutral), Spanish, Catalan and French. The language is
    chosen in the header and kept in the browser; the first time, the browser's language decides.
- **ErgApp.Web.Tests**: xUnit and bUnit, against a fake API (`Support/FakeServer`).
- **e2e**: Playwright, the panel in a real browser against a real server.
- **deploy** and **Dockerfile**: unprivileged nginx with a strict content security policy, rate limits, no
  secrets, on a network shared only with the Cloudflare tunnel.

## Security, in short

- Only coaches and managers of a box in use (and platform admins) can sign in: `/v1/web/*` checks it at sign-in,
  at every renewal and at a password change.
- The access token never leaves memory; the renewal cookie is `__Host-`, HttpOnly, Secure and SameSite=Strict.
  Every request carries `X-Splitbox-Web: 1`, and the API only accepts browsers from `Web:Origin`.
- The page runs only its own scripts (no inline script), and only reaches itself and the API.
- One hour without touching the panel signs out (except on Live).

## Running it

```bash
# Tests
dotnet test web/ErgApp.Web.Tests

# Browser tests: a server with an empty database and a bootstrap box, the panel on :5100 (see .github/workflows/web.yml)
cd web/e2e && npm ci && npx playwright install chromium
SERVER_LOG=/path/to/server.log API_URL=http://localhost:5000 WEB_URL=http://localhost:5100 npx playwright test
```

Every change to the panel goes into the usage guide and the test page («Pruebas de Splitbox»).
