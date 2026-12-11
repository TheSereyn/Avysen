# 0016: Backups, restore and the messages they add

- Status: Accepted
- Date: 2026-12-06
- Issues: #29, #30

## Context

From 0.2 Avysen holds real data. It needs backups that run without being asked, can be checked before they are trusted, and can be restored into a clean install. The host owns the data, but some of the starting points belong to the shell. Back up now is in the tray menu. Choosing a second folder, or a backup file to restore, needs the system's file chooser. Restoring has to swap the database file, which can't be done safely while the host has it open. So the shell and the host need to talk about backups, and the control channel only carries a fixed set of messages.

## Decision

- **The archive.** A backup is one zip, named `avysen-backup-<UTC time>-<kind>.zip`, such as `avysen-backup-20261206T120000Z-daily.zip`, holding:
  - `avysen.db`, a consistent copy made with SQLite's online backup API, which passes `PRAGMA integrity_check` before it is packed;
  - `manifest.json`, with the format version, kind, time, app version, schema version (the last applied migration), a record count per table, and the size and SHA-256 of every file in the archive.

  - `attachments/<sha256>`, one for each attachment file the database records (from 0.3, #148). Each is listed in the manifest with its size and SHA-256 like any file, and the format version is unchanged. Files already compressed, known by their first bytes (JPEG, PNG, GIF, WebP, PDF, zip, gzip, 7z, MP4), are stored without compressing them again; everything else is compressed as before. The manifest may now be up to 64 MiB, for a library of many attachments, and is read no further than that.
- **Kinds.** `daily`, `manual`, `before-migration` and `before-restore`. Only `daily` backups are pruned, and only when a new daily backup is taken, so the backup taken before a restore can't prune the one being restored. The newest 10 are kept by default, and the number can be set from 1 to 100. The others are kept until the user deletes them.
- **Writing safely.** An archive is written under a `.partial` name, read back and checked against its manifest, and only then renamed into place. Pruning happens only after that. A failed backup removes its partial file and prunes nothing.
- **Where.** In `backups/` in the data directory. If a second folder is set, the verified archive is copied there, the copy is checked against the manifest again, and the same pruning applies there. A failed copy is reported but doesn't fail the backup.
- **When.**
  - Daily at a chosen local time, 12:00 by default. A daily backup is due at the first occurrence of that time after the newest daily backup, so one missed while Avysen was closed runs as soon as it starts.
  - Before every migration, replacing 0.1's plain copy of the database file. A failed migration puts back the database from that archive.
  - Before every restore.
  - On demand, from Settings and the tray.
- **Restore.**
  1. The chosen archive's manifest and checksums are checked before anything changes. An archive from a newer schema than this version knows is refused.
  2. The current data is backed up (`before-restore`).
  3. The database and its attachments are unpacked into `restore/` in the data directory and checked again: every checksum, then `PRAGMA integrity_check`, `PRAGMA foreign_key_check`, and the record counts against the manifest. A backup holding anything but the database and attachments named by their SHA-256 is refused.
  4. A marker file records that the staged copy is ready, and the host asks to be restarted.
  5. On its next start, before the database is opened, the host removes the old write-ahead log files, swaps the staged attachments folder for the current one, moves the staged database into place, and then migrates as usual. Each step is a rename, and a swap stopped part-way is finished at the next start. A backup from before attachments restores with none. An older backup is brought up to date by the normal migrations, with their own backup first.
- **Three new control messages.**
  - `backUpNow`, from the shell: the tray's Back up now.
  - `notify`, from the host, with a `title` and `body`: the shell shows a notification. The host sends it when a backup started from the tray finishes or fails, and when a daily backup fails. The text never contains record content or file paths.
  - `restart`, from the host: the shell stops the host and starts it again, as its error window's Restart does. The app window reloads once the new host is ready.
- **The file chooser.** The app window gains a preload that exposes `avysen.chooseFolder()` and `avysen.chooseBackup()`. Each opens the system's chooser and returns the chosen path, or null if cancelled. The main process accepts them only from the app window. They are between a page and its own window, so they don't go over the control channel. Run on its own, without the shell, Settings says the chooser needs the desktop app.

## Consequences

- **Upgrades are checked.** The backup taken before a migration has the same checks as any other, and the copies 0.1 left in `backups/` are left alone.
- **Testable restore.** A data test restores an archive into a clean data directory and compares every row of every table, and the hash of every attachment, with the original.
- **No swap under a running host.** Restoring needs a restart. Without the shell, as under `dotnet watch`, Settings says to restart Avysen to finish.
- **Flatpak.** The file chooser goes through the desktop's portal, so a second folder or a backup file chosen there is reached through the document portal without wider file system access. That a second folder still works after a restart is on the release checklist.
- **The control channel** now has six message types: `ready`, `captureShortcut`, `notify` and `restart` from the host, and `quit` and `backUpNow` from the shell.
