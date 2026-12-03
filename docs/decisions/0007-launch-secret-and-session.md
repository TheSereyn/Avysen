# 0007: How the launch secret reaches the host and becomes a session

- Status: Proposed
- Date: 2026-12-03
- Issue: #9

## Context

docs/architecture.md requires a one-time launch secret, exchanged for an HttpOnly, SameSite=Strict session cookie, and Host and Origin checks on every request. It does not say how the shell gives the secret to the host, where the exchange happens, or how a developer reaches the host from a normal browser. Command-line arguments are visible to other processes in the process list, and the control channel's message set is fixed.

## Decision

- The shell starts the host with the secret in the `Avysen__LaunchSecret` environment variable, read as the `Avysen:LaunchSecret` setting. The host clears the variable once it has read it, so processes it starts never inherit it. A secret shorter than 32 characters stops the host from starting.
- The window first loads `GET /launch?secret=<secret>`. The first matching request gets the `Avysen.Session` cookie (HttpOnly, SameSite=Strict, path `/`, no expiry) and a redirect to `/`. After that the secret is spent. A wrong secret doesn't use it up. Comparisons are constant-time.
- The session token is 32 random bytes, generated per host process. Every other request needs the cookie, including static files and the Blazor connection. Without it the host answers 403.
- The Host header must be `127.0.0.1:<port>`. An Origin header, when present, must be `http://127.0.0.1:<port>`. In the Development environment, `localhost:<port>` is also accepted, for the Dev Container's forwarded port.
- One middleware, `LocalRequestGuard`, runs first in the pipeline. It sends the Content Security Policy `default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self' data:; font-src 'self'; connect-src 'self'; manifest-src 'self'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'`, plus `X-Content-Type-Options: nosniff` and `Referrer-Policy: no-referrer`. Blazor's own `frame-ancestors` header is turned off, so there is a single policy.
- The development sign-in, `GET /dev/sign-in`, issues the cookie without a secret. Its code is compiled only into Debug builds and it answers only in the Development environment. Release builds don't contain it.
- Hosting diagnostics, which log request lines, are filtered to Warning by default, because a request line can carry the secret.

## Consequences

- The shell (#12) generates the secret, sets the environment variable, and loads `/launch?secret=…` once `ready` arrives.
- The page can't use inline scripts or styles. The `ImportMap` component is removed because it renders an inline script; asset URLs already carry fingerprints through `@Assets`.
- A second window in the same Electron session shares the cookie. A different browser profile, or any other local process, can't get in without the secret.
- Tests cover a missing or forged cookie, a reused, wrong or missing secret, foreign Host and Origin headers, cross-origin preflight requests, the CSP, inline content in the page, and the development sign-in in Debug and Release builds.
