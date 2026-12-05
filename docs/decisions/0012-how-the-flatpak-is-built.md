# 0012: How the Flatpak is built

- Status: Accepted
- Date: 2026-12-05
- Issue: #14

## Context

Flatpak builds run without network, so every source must be listed with a checksum ahead of time. The usual generators, in flatpak-builder-tools, are separate Python tools: the npm one mirrors a whole lock file, and the .NET one restores inside the Flathub .NET SDK extension, whose SDK version doesn't follow `global.json`. The shell's build needs only esbuild and Electron, and the host must be built with the SDK the repository pins.

## Decision

- The manifest, `packaging/flatpak/com.thesereyn.Avysen.yml`, uses `org.freedesktop.Platform` 26.08 with the `org.electronjs.Electron2.BaseApp` base and the Node 26 SDK extension. It builds for x86_64.
- `packaging/flatpak/generate-sources.mjs`, a Node script with no dependencies, writes the offline sources to `packaging/flatpak/generated/`:
  - the .NET SDK `global.json` pins, from Microsoft's release metadata, with its SHA-512;
  - every NuGet package a locked, self-contained restore of the host uses, runtime packs included, as a local feed;
  - esbuild and its Linux binary from `shell/package-lock.json`, and the pinned Electron release, checked against the SHA-256 the electron package carries.
- The build publishes the host self-contained with `--source` set to that feed and the lock files enforced, then lays the shell out the way a packaged Electron app is laid out: the app in `resources/app`, the host in `resources/host`. The BaseApp's zypak starts Electron with Chromium's sandbox.
- CI regenerates the sources and fails if they differ from the committed ones, then builds the bundle.

## Consequences

- No new build tool to install or trust. The Flatpak build uses exactly the SDK, packages and Electron that CI tests.
- Changing a NuGet or npm dependency, the SDK or Electron means running the generator and committing its output. CI says so when it's forgotten.
- An aarch64 Flatpak would need `linux-arm64` added to `RuntimeIdentifiers` and to the generator.
- The Flatpak is built outside Flathub's infrastructure for now and installed from CI artifacts or GitHub Releases.
