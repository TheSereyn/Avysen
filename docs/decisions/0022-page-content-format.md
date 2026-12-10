# 0022: Page content: its format, checks and saving

- Status: Proposed
- Date: 2026-12-10
- Issue: #141

## Context

A page's content is written in the editor island, which isn't trusted: the host must decide what it stores. The format needs a version so it can change, and the C# and TypeScript sides must agree on it. Blazor Server limits a message from the browser to 32 KB, which a page can outgrow. Saves must never overwrite newer content, and page content must never reach the logs.

## Decision

- **Format.** One JSON document per page, in the editor's own tree form (`type`, `attrs`, `content`, `marks`, `text`), with schema version 1. It is stored in `PageContents`, one row per page, with the page's ID as its key and a revision of its own, so renaming a page never conflicts with typing in it. A page that has never been saved has no row and opens empty.
- **One schema, two copies.** `DocumentSchema` in Avysen.Core defines the node and mark types, their attributes and defaults, and their content expressions. The island's schema comes from its Tiptap extensions. Both are described as data and must equal `editor/schema.json`: a TUnit test checks the C# side and `npm test` the island's. `editor/fixtures/every-node.json` holds a document with every node and mark. The island's test proves ProseMirror reads and writes it unchanged, and the host's tests that it is accepted.
- **Checks.** Every save checks the whole document. It is read with `JsonSerializerOptions.Strict` (no duplicate or unknown properties, no comments or trailing commas), and refused when it:
  - is over 2 MiB, or nests more than 40 nodes deep
  - holds a node or mark type or an attribute the schema doesn't have, or an attribute value outside the schema's rules
  - puts a child where its parent's content expression doesn't allow it, or a mark where its block allows none
  - has a web link that goes anywhere but an absolute http or https address, or a link to a page or Area that isn't a `recordLink` node with kind `page` or `area` and a lowercase UUID

  A refused document is never repaired. Stored content is read the same way when a page opens. Content that fails, or that a newer version wrote, isn't opened, so nothing can be saved over it.
- **Links.** A web link is a `link` mark, and keeps only its address and title. The editor gives every link the same `target` and `rel` from its options, never from pasted markup, so the host can refuse anything else.
- **Link table.** Saving records what the content links to in `Links`, in the same transaction: Mention for a page or Area it links to, Embed for a task it embeds. These rows are derived from the content, so each save deletes the page's old Mention and Embed rows and adds the new ones. Links have no foreign keys, as either end can be one of several kinds of record. Each image and file is an Embed row targeting its attachment (#146, [0023](0023-attachments.md)).
- **Saving.** `DocumentEditor` saves a second after the last change, using the injected `TimeProvider`, at once when the editor loses focus, and before it goes. The island reports each change and blur. When .NET is ready to save, it asks for the document as a stream (`IJSStreamReference`), which isn't bound by the message size limit.
  - **Conflict.** The page says so, and stops saving until the user reloads, so the newer content is never overwritten. The typed text stays in the editor to copy.
  - **Other failures.** The page offers Try again, and the editor also tries again after the next change.
  - **Status.** The page shows Saving…, Saved or Not saved.
- **Logs.** Messages about refused content name the rule it broke, never the content. A browser test types a known sentence, then checks that it appears in no log message at any level.

## Consequences

- Adding a node, mark or attribute means changing the extensions, `DocumentSchema` and `editor/schema.json` together.
- Changing the format means a new schema version and a migration of stored content.
- A link to a page or Area is a `recordLink` node holding only the target's kind and ID (#149), so its title is always the target's current one, which the host supplies when the page opens.
- Large pages cost one stream per save. Saving sends the whole document, not changes to it.
