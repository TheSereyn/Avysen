# Upgrade fixtures

One SQLite database for each released version, named `avysen-X.Y.Z.db`. `UpgradeTests` copies each one, migrates it to the current schema and checks that every row and value is still there and that the current model reads every record. A test fails if a version listed in the Flatpak metainfo has no fixture.

Fixtures hold synthetic data only. Never commit a database that has been used for real.

## Making a fixture for a release

In the release's preparation pull request (see [docs/releasing.md](../../../docs/releasing.md)):

1. Create a database with the release's own migrations, in an empty folder: `TMPDIR=<folder> dotnet ef database update --project src/Avysen.Data`. The design-time factory puts `avysen.db` in the temporary folder.
2. Switch it to write-ahead logging like the app does: `sqlite3 <folder>/avysen.db "PRAGMA journal_mode=WAL;"`.
3. Add a few synthetic rows to every table the release has, including archived and deleted rows. From the first release with pages, include a page whose content is `editor/fixtures/every-node.json` as that release has it, and check in `UpgradeTests` that it opens ([0022](../../../docs/decisions/0022-page-content-format.md)).
4. Fold the write-ahead log into the file: `sqlite3 <folder>/avysen.db "PRAGMA wal_checkpoint(TRUNCATE);"`.
5. Copy it here as `avysen-X.Y.Z.db`. A fixture is never changed once its version is released.

## Fixtures

| Fixture | Contents |
| --- | --- |
| `avysen-0.1.0.db` | The 0.1.0 schema, made with the `v0.1.0` tag's migrations, and four synthetic settings: one plain, one changed, one archived and one deleted. 0.1.0 itself stored no rows. |
| `avysen-0.2.0.db` | The 0.2.0 schema, made with the `v0.2.0` tag's migrations, and synthetic rows in every table: settings; areas with a sub-area; tasks with a subtask, a timed due date, done, waiting, cancelled and archived ones; task activity of every kind; captures that are new with a link, processed into a task, discarded with spaces and two lines kept as typed; and the capture output linking one to its task. Each table has an archived or deleted row where it can. |
| `avysen-0.2.5.db` | The 0.2.5 schema, made with the migrations of 0.2.5, and the same rows as `avysen-0.2.0.db`. Each area has a colour, none of them the one that upgrading from 0.2.0 would give it. |
| `avysen-0.3.0.db` | The 0.3.0 schema, made with the migrations of 0.3.0, the rows of `avysen-0.2.5.db` and more: nested pages of every document type and width, one archived, one deleted and one never saved; a page holding `every-node.json`, with the page, Area, task and attachments it refers to and its rows in `Links`; a capture processed into a page; and backups set to leave attachments out. The attachments' files aren't kept here. |
