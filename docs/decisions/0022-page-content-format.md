# 0022: Page content: its format, checks and saving

- Status: Accepted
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

  A refused document is never repaired. The island keeps every change within these limits as it is made (#174), so that pasted or typed content doesn't stop a page saving: what isn't allowed is dropped or goes back to its default, and nesting that is too deep is flattened. `editor/schema.json` states the limits for both sides. Stored content is read the same way when a page opens. Content that fails, or that a newer version wrote, isn't opened, so nothing can be saved over it.
- **Versions.** Each row's schema version says which form its document is in. These rules apply from the first release with pages:
  - **What was saved always opens.** A document any released version could save opens in every later version, with nothing lost.
  - **Any change to the schema raises the version**, once per release, even one that only adds. An older Avysen then knows that it can't read the content, and leaves it alone.
  - **Additions need nothing more.** These are a new node or mark, a new allowed value, a wider limit, or a new attribute whose default means what its absence meant. Older documents are already valid, and take the new version when they are next saved.
  - **Any other change comes with a conversion.** That is removing or renaming something, making a rule or limit stricter, or changing what something means. The conversion is a C# step in Core from one version to the next, with tests. `PageService.ReadContent` runs the steps a document needs, in order, before checking it, and everything that uses stored content, the editor included, uses what that returns.
  - **Conversion happens on reading, not in a database migration.** Migrations work in SQL and leave documents as they are. The stored document is replaced only when the page is next saved, and the steps are kept for good, so a backup from any version restores and opens the same way.
- **Links.** A web link is a `link` mark, and keeps only its address and title. The editor gives every link the same `target` and `rel` from its options, never from pasted markup, so the host can refuse anything else.
- **Link table.** Saving records what the content links to in `Links`, in the same transaction: Mention for a page or Area it links to, Embed for a task it embeds. These rows are derived from the content, so each save deletes the page's old Mention and Embed rows and adds the new ones. Links have no foreign keys, as either end can be one of several kinds of record. Each image and file is an Embed row targeting its attachment (#146, [0023](0023-attachments.md)).
- **Saving.** `DocumentEditor` saves a second after the last change, using the injected `TimeProvider`, at once when the editor loses focus, and before it goes. The island reports each change and blur. When .NET is ready to save, it asks for the document as a stream (`IJSStreamReference`), which isn't bound by the message size limit.
  - **Conflict.** The page says so, and stops saving until the user reloads, so the newer content is never overwritten. The typed text stays in the editor to copy.
  - **Refused content.** The page says that undoing the last change may fix it, and the editor tries again after the next change.
  - **Other failures.** The page offers Try again, and the editor also tries again after the next change.
  - **Status.** The page shows Saving…, Saved or Not saved.
- **Logs.** Messages about refused content name the rule it broke, never the content. A browser test types a known sentence, then checks that it appears in no log message at any level.

## Consequences

- Adding a node, mark or attribute means changing the extensions, `DocumentSchema` and `editor/schema.json` together.
- Version 1 is the form in the first release with pages. Until then it can change freely. No conversion exists yet, and none is built until a change needs one. Today a page checks its content with `ReadContent` but gives the editor the stored JSON, which is the same thing until then; the first conversion must change that.
- A rule that turns out too loose can't simply be tightened after release: the conversion must say what happens to documents that already break it.
- From the first release with pages, each upgrade fixture holds a page with every node and mark, and the upgrade tests check that `ReadContent` opens it.
- A link to a page or Area is a `recordLink` node holding only the target's kind and ID (#149), so its title is always the target's current one, which the host supplies when the page opens.
- Large pages cost one stream per save. Saving sends the whole document, not changes to it.
