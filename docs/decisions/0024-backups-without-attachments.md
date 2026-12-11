# 0024: Backups without attachments

- Status: Accepted
- Date: 2026-12-11
- Issue: #172

## Context

Every backup holds its own copy of every attachment, so images and files can make backups large. Some people keep those files elsewhere and would rather have small backups. Restore replaces the whole attachments folder with the backup's, so a backup without attachments needs rules of its own, or restoring it would remove every attachment.

This adds to the backup format and the restore steps of [0016](0016-backups-and-restore.md), which otherwise stand.

## Decision

- **The setting.** Settings, Backups has Attachments: Included, the default, or Left out. It applies to daily, manual and before-upgrade backups, and so to their copies in the second folder.
- **Before a restore, always included.** A restore can replace the attachments, or leave some with no record, which housekeeping then removes. The backup taken first is the only way back, so it holds attachments whatever the setting.
- **The manifest** has a new property, `attachmentsLeftOut`, true when they were left out by choice. Without it, such a backup would look like one of data with no attachments. A manifest from before this has no such property and is read as false. The format version stays 1: an Avysen that doesn't know the property refuses the manifest, as it is read strictly.
- **The file name** says so too, as in `avysen-backup-20261211T120000Z-daily-without-attachments.zip`, so Settings can list which backups have none without opening each one, and so can anyone looking in the folder. Restore goes by the manifest, never the name.
- **Restoring one** brings back the database and leaves the attachments folder as it is. Settings says before it's confirmed that it holds no attachments, and that images and files no longer on this computer will be missing. A backup that says attachments were left out but holds some is refused.
- **Missing or damaged attachments.** A backup that had to leave out an attachment, because its file is missing or damaged, still finishes and says how many: in Settings, or in the notification for a backup from the tray or a daily one. Attachments left out by choice aren't counted.

## Consequences

- Restoring a backup without attachments into a clean install brings back every record, but images and files are missing from their pages.
- Daily backups are pruned by number, whether or not they hold attachments. Ten days after attachments are left out, by default, no daily backup holds any.
- An attachment whose file is gone for good is reported by every backup until no page uses it.
- A before-upgrade backup with missing attachments says so only in the log, as the upgrade runs before there is a window.
- Storing each attachment once across backups (#178) would make leaving them out less useful, and would need to keep these rules.
