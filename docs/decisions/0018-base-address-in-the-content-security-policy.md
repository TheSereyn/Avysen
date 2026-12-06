# 0018: The Content Security Policy allows the app's own base address

- Status: Accepted
- Date: 2026-12-06
- Issue: #118

## Context

Blazor resolves links, styles and scripts against the page's `<base href="/">`. The policy in [0007](0007-launch-secret-and-session.md) has `base-uri 'none'`, so the browser ignores that element. Loading a page more than one level deep, such as an area's, then finds none of its files.

## Decision

The policy has `base-uri 'self'` instead. The rest of it is unchanged.

## Consequences

- Every page can be loaded or reloaded directly.
- A `<base>` inserted by an attacker still can't point to another origin. One pointing within the app could only misdirect links to other pages of the app.
