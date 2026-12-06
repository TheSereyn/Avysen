# 0019: A script for one component sits beside it

- Status: Accepted
- Date: 2026-12-06
- Issue: #117

## Context

`Virtualize` holds the place of rows it hasn't drawn with spacers sized by style attributes, which the Content Security Policy blocks. Long lists therefore need a small script, or a weaker policy. Interop helpers were to be TypeScript in `editor/`, bundled with esbuild, but that folder doesn't exist yet, and one short script doesn't justify making Node part of the .NET build.

## Decision

- The policy stays as it is. A script sets the spacers' heights, which the policy allows.
- A helper that a single component needs can be plain JavaScript in `<Component>.razor.js`, as Blazor supports without a build step. It keeps to the rules for islands: small, no application logic, no packages.
- Anything larger, shared or needing a package is TypeScript in `editor/`, as before.

## Consequences

- Building the .NET projects still doesn't need Node.
- These scripts aren't type-checked, so they stay short, and Playwright tests cover what they do.
- The browser console still reports each style attribute it blocks.
