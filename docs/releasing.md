# Releasing Avysen

A release is a version tag, `vX.Y.Z`, and a GitHub Release carrying the Flatpak and both Windows installers. Pushing the tag builds the packages and drafts the release. The maintainer checks the packages by hand, edits the notes and publishes. Only the maintainer tags and publishes releases.

## 1. Prepare the version

On a branch named `chore/release-X.Y.Z`, in a pull request. The name makes the Release checks workflow test it on Windows, and build and install the packages:

- [ ] Set the version in `Directory.Build.props` (`<Version>`) and in `shell/package.json`, then run `npm install --package-lock-only` in `shell/` so the lock file carries it too.
- [ ] Add a `<release version="X.Y.Z" date="YYYY-MM-DD"/>` entry at the top of `<releases>` in `packaging/flatpak/com.thesereyn.Avysen.metainfo.xml`.
- [ ] Run `node packaging/check-version.mjs`. CI runs it too.
- [ ] Add an upgrade fixture, `tests/Avysen.Data.Tests/UpgradeFixtures/avysen-X.Y.Z.db`: a database made by this version holding synthetic data in every table, as that folder's README describes. The upgrade tests fail without it once the metainfo lists the version.
- [ ] If any dependency, the .NET SDK or Electron changed since the last release, check that `node packaging/flatpak/generate-sources.mjs` leaves `packaging/flatpak/generated/` unchanged. The Packages workflow also checks this.
- [ ] Fix any fault the checks find. Merge once CI and Release checks are green.

## 2. Tag

- [ ] On `main` at the merged commit: `git tag -a vX.Y.Z -m "Avysen X.Y.Z"` and `git push origin vX.Y.Z`.
- [ ] The Release workflow checks that the tag matches the version, builds every package (the same Packages workflow, including the install and smoke tests on both Windows architectures), and drafts a release with:
  - `Avysen-X.Y.Z-x86_64.flatpak`
  - `Avysen-Setup-X.Y.Z-x64.exe` and `Avysen-Setup-X.Y.Z-arm64.exe`
  - `SHA256SUMS`
  - notes drafted from the pull requests merged since the previous tag, grouped by label (`.github/release.yml`)

## 3. Check the packages by hand

Use the files attached to the draft release. Use synthetic data only.

**Flatpak on KDE Plasma (Wayland)**

- [ ] `flatpak install --user Avysen-X.Y.Z-x86_64.flatpak` installs, and Avysen appears in the launcher with its icon.
- [ ] Launching shows the splash at once, then the page. The window has the Avysen icon, not a generic one.
- [ ] The tray icon appears, with Open Avysen, Quick capture, Back up now and Quit.
- [ ] Back up now in the tray shows a "Backup complete" notification, and the backup is listed in Settings.
- [ ] In Settings, Choose folder… opens the desktop's folder chooser. Choose a folder in the home folder, then Back up now: a copy appears in that folder. Quit and start Avysen again, then Back up now: the copy still reaches that folder.
- [ ] Restore from a file… opens the file chooser in the backups folder. Restoring a backup asks to confirm, then Avysen restarts with the data as it was, and a "Before a restore" backup is listed.
- [ ] In a page, Image or file in the slash menu opens the desktop's file chooser. Choose a picture in the home folder: it shows in the page. Add a PDF the same way, then click it: the save dialog is the desktop's, and the file saved where it was chosen.
- [ ] With another app focused, Ctrl+Alt+Space opens quick capture on top, ready for typing; KDE may first ask to allow the shortcut. Enter saves to the Inbox and closes it; Escape closes it. If the shortcut can't be registered, a notification says so.
- [ ] A custom shortcut in System Settings that runs `flatpak run com.thesereyn.Avysen --capture` opens quick capture.
- [ ] Closing the window hides it, and the first time a notification explains that Avysen is still in the tray. Open Avysen shows it again.
- [ ] Launching Avysen again shows the existing window instead of a second copy.
- [ ] Quit ends both processes: `flatpak ps` lists nothing.
- [ ] The database and a log file are in `~/.var/app/com.thesereyn.Avysen/data/avysen`, and nothing is written in the home folder outside `~/.var/app/com.thesereyn.Avysen`.

**Windows x64 and Windows arm64**, each on its own architecture:

- [ ] The installer runs without asking for administrator rights and starts Avysen.
- [ ] The splash, then the page. The tray icon with Open Avysen, Quick capture, Back up now and Quit.
- [ ] Back up now in the tray shows a "Backup complete" balloon. In Settings, Choose folder… opens the folder chooser, and the next backup is copied to the chosen folder. Restoring a backup asks to confirm, then Avysen restarts with the data as it was.
- [ ] With another app focused, Ctrl+Alt+Space opens quick capture on top, ready for typing. Enter saves to the Inbox and closes it; Escape closes it.
- [ ] In a page, Image or file in the slash menu opens the file chooser and the picture shows in the page; a PDF added the same way downloads through the save dialog when clicked.
- [ ] Closing hides the window, with a tray balloon the first time. Starting Avysen from the Start menu shows the window.
- [ ] Quit ends both `Avysen.exe` and `Avysen.Host.exe` (Task Manager).
- [ ] The database and a log file are in `%LOCALAPPDATA%\Avysen`.
- [ ] Uninstalling from Settings, then Apps, removes the app and keeps the data.

**Upgrade from the previous release**, on each platform (skip for the first release):

- [ ] Install the previous release, add some synthetic data, quit.
- [ ] Install the new release over it. On launch, the data is all there, `backups/` has a `before-migration` backup (Settings lists it as "Before an upgrade"), and the log records any migrations applied.

**Sleep and resume**, on one platform:

- [ ] With Avysen open, suspend and resume the computer. The page reconnects without a reload and still responds.

## 4. Publish

- [ ] Edit the drafted notes: short, plain sentences about what changed for the user, then the known issues. Remove entries that only matter to development.
- [ ] Publish the release.
- [ ] If a check failed, delete the draft and the tag (`git push --delete origin vX.Y.Z`), fix the problem in a pull request, and start again with the same or the next version.
