# 0023: Attachments: how files are stored, sent and served

- Status: Proposed
- Date: 2026-12-10
- Issue: #146

## Context

Pages hold images and other files, pasted, dropped or chosen. Decision 0002 put attachments in a content-addressed folder beside the database. The file comes from the editor island, which isn't trusted, and can be up to 100 MB. That is far more than one message on the Blazor connection allows, and islands never call the host over HTTP. A file's bytes and its claimed type can't be trusted either. Served from the app's own origin, an HTML or SVG file could run script there.

## Decision

- **Storage.** The bytes go in `attachments/` in the data directory, named by their SHA-256 in lowercase hexadecimal, with no extension. A file is written to `attachments/incoming/` first, while it is hashed, and flushed to disk. It is then moved into place, unless a file with the same bytes is already there, and read back to check its hash. A file already there that no longer matches its name is replaced. So a duplicate is stored once.
- **Records.** Each addition is an `Attachment` record in `Attachments`: a UUID v7 ID, the hash, the name it came with (the last part of any path, without control characters, at most 255 characters), its type, its size, and the usual record fields. Adding the same bytes twice makes two records, each with its own name, and one file.
- **Type.** An image type is recorded only when the bytes start as a PNG, JPEG, GIF or WebP does. Any other file keeps the type it claimed, if that is well formed and isn't an image type; otherwise it is `application/octet-stream`.
- **Sending.** The island passes each file to .NET as a stream (`DotNet.createJSStreamReference`), through the editor's `DotNetObjectReference` (`AttachFileFor`). The island refuses a file over 100 MB before sending any of it, and .NET checks both the stated size and the bytes as they arrive. The attachment's ID comes back only after the bytes are written and checked, and only then does the island insert the node. So a saved page never refers to a file that isn't there.
- **In the document.** An `image` node holds the attachment's ID and its text for screen readers. An `attachment` node holds the ID and the name to show. Neither holds an address: the editor makes `attachments/{id}` from the ID. Saving records each as an Embed row in `Links`, targeting the attachment, so cleaning up (#147) can tell which files pages still use, including pages in the trash.
- **Serving.** `GET /attachments/{id}` serves the bytes. Like every request it needs the session cookie, and it carries `X-Content-Type-Options: nosniff` and the app's Content Security Policy. PNG, JPEG, GIF and WebP are sent as their own type, to show in the page. Everything else, SVG and HTML included, is sent as `application/octet-stream` with `Content-Disposition: attachment` and its name, so it downloads and never runs. An ID always names the same bytes, so responses may be cached privately.
- **Choosing files.** The slash menu's Image or file opens an `<input type="file">`, which Electron shows with the same system chooser as its own dialogs: through the file chooser portal in the Flatpak. Downloads are saved through Electron's save dialog in the same way.

## Consequences

- No new dependency. Hashing, streaming and the route are .NET built-ins, and Tiptap's own image and file handler extensions aren't used.
- Uploads go over the Blazor connection in chunks, so a 100 MB file takes some seconds. The editor shows nothing until it is stored.
- Files no page uses stay until housekeeping removes them, once they are a day old (#147). So do leftovers in `attachments/incoming/` from an interrupted write. Storing bytes that are already there renews the file's last write time, so housekeeping gives it another day.
- Backups include every attachment the database records, and restore brings them back with it (#148, [0016](0016-backups-and-restore.md)).
- An image has no way to change its text for screen readers yet: it is the file's name.
