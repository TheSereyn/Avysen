# 0003: C# by default; JavaScript only in named islands

- Status: Accepted
- Date: 2026-12-02

## Context

The UI is Blazor. Some things need the browser: rich-text editing, drag and drop, focus and clipboard. JavaScript dependencies must stay few and controlled.

## Decision

- JavaScript or TypeScript is allowed only in the Electron shell, the document editor island (Tiptap) and small UI interop helpers that Blazor cannot do.
- Islands hold no application logic. They call into .NET through JS interop, and .NET owns every state change.
- Live embeds inside the editor are Blazor components mounted into placeholders as JavaScript root components.
- All TypeScript is bundled with esbuild into files served by the app. No CDN, runtime downloads or inline scripts.
- No JavaScript UI framework, component, grid, calendar or chart library.

## Consequences

- Every npm dependency is pinned in a lockfile and needs its own decision record.
- The editor's document schema is defined in C# and mirrored in TypeScript; both must stay in step, with tests.