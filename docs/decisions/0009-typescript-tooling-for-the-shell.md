# 0009: TypeScript compiler and Node types for the shell

- Status: Accepted
- Date: 2026-12-04
- Issue: #12

## Context

The shell is written in TypeScript and bundled with esbuild, which are already chosen. esbuild removes types without checking them, so it doesn't catch type errors. The shell's tests need a runner too. Any npm dependency beyond the approved list needs a record.

## Decision

- Add `typescript` as a development dependency. It is used only to check types (`tsc --noEmit`), as part of `npm test`. It doesn't emit code; esbuild still builds the shell.
- Add `@types/node` as a development dependency, on the same major version as the Node.js inside the pinned Electron (Node 24 for Electron 45).
- Run the tests with Node's built-in test runner (`node --test`), which runs TypeScript directly by removing the types. No test framework is added.
- Pin every version exactly in `package.json`, with `package-lock.json` committed and `npm ci` in CI.
- Don't run install scripts by default. esbuild's install script only checks its binary, so it is denied in `allowScripts`. The `electron` package downloads its binary on first run and checks it against the checksums it ships with.

## Consequences

- `npm test` in `shell/` checks types, then runs the tests. CI runs it on every platform after the .NET build, and the host process tests run against that build.
- TypeScript is only a development tool, so it never ships in the app.
- Code must use only syntax that can be removed without compiling (`erasableSyntaxOnly`), so no enums or namespaces.
- Updating Electron to a new Node major also means updating `@types/node`.
