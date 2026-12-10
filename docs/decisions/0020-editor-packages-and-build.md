# 0020: The editor's packages, and how the editor is built

- Status: Proposed
- Date: 2026-12-10
- Issue: #139

## Context

Documents use Tiptap on ProseMirror ([0003](0003-javascript-islands.md)). The editor island is TypeScript in `editor/`, bundled with esbuild into Avysen.UI's static web assets. Each npm package it uses needs a record, and nothing yet builds TypeScript into the .NET app: [0019](0019-scripts-beside-components.md) noted that building the .NET projects didn't need Node.

## Decision

- **Runtime packages**, all MIT, all from the open-source Tiptap project at one version (3.35.2), pinned exactly. No paid, hosted or "Pro" Tiptap extensions, and not `@tiptap/starter-kit`, so the schema holds only what Avysen chose.

  | Package | Why |
  | --- | --- |
  | `@tiptap/core`, `@tiptap/pm` | The editor, and the ProseMirror packages it is built on |
  | `@tiptap/extension-document`, `-paragraph`, `-text` | The document, paragraphs and text |
  | `@tiptap/extension-heading`, `-bold`, `-italic`, `-strike`, `-code`, `-link`, `-hard-break` | Headings, marks, web links and line breaks |
  | `@tiptap/extension-blockquote`, `-code-block`, `-horizontal-rule` | Quotes, code blocks and dividers |
  | `@tiptap/extension-list` | Bulleted, numbered and checklist lists, and their keys |
  | `@tiptap/extension-table` | Simple tables |
  | `@tiptap/extensions` | Undo and redo, the drop and gap cursors, the trailing paragraph and placeholders |
  | `@tiptap/suggestion` | The slash menu and the `[[` and `@` link picker |

  They bring in, also under MIT: the `prosemirror-*` packages with `orderedmap`, `rope-sequence` and `w3c-keyname`; `linkifyjs`, which finds web addresses for links; and `@floating-ui/core`, `@floating-ui/dom` and `@floating-ui/utils`, which place suggestion menus.
- **Development packages**: esbuild (already chosen), and `typescript` and `@types/node` on the same terms and versions as the shell ([0009](0009-typescript-tooling-for-the-shell.md)). Tests use Node's built-in test runner. Install scripts are off, as in the shell.
- **Project.** `editor/` has its own `package.json` and lock file, the shell's `.node-version`, strict TypeScript, and `npm test`, which checks types and runs the unit tests.
- **Build.** Avysen.UI's build runs `npm ci` in `editor/` when its lock file changes, and `editor/build.mjs` when its sources change. The bundle goes to `wwwroot/editor/editor.js`, served as `_content/Avysen.UI/editor/editor.js`, and isn't committed. Beside it, `licences.txt` holds the licence of every package that can be in the bundle; the build fails if one has none.
- **Flatpak.** `generate-sources.mjs` adds every package in the editor's lock file that isn't for development only, and esbuild with its native binary, to the offline sources, placed where npm would put them. The host's module runs with the Node SDK extension and skips `npm ci` (`-p:EditorInstallPackages=false`). CI regenerates the sources on every pull request and fails if they differ.

## Consequences

- **Building the .NET projects now needs Node**, which replaces 0019's note that it didn't. The Dev Container, CI and the Packages workflow already have it; CI sets it up before the .NET build.
- A change to the editor's packages means running `generate-sources.mjs` and committing what it writes.
- Updating Tiptap updates every `@tiptap/*` package together, to one version.
- The installed app carries the editor's licences in `wwwroot/_content/Avysen.UI/editor/licences.txt`, listed in THIRD-PARTY-NOTICES.md.
- Tiptap injects a style element by default, which the Content Security Policy blocks, so the editor is created with `injectCSS: false`, and its styles are in Avysen.UI's CSS.
