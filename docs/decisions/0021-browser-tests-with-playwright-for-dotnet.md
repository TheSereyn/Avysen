# 0021: Browser tests with Playwright for .NET

- Status: Proposed
- Date: 2026-12-10
- Issue: #140

## Context

The architecture plans Playwright for .NET for end-to-end tests of the UI: workflows, editor embeds, drag and drop and keyboard paths. Until now only the shell had browser tests, with `playwright-core` driving Electron. The editor needs tests in a real browser from its first slice: typing, IME composition, undo, paste and drag around live embeds, and the Content Security Policy. Each .NET package needs a record.

## Decision

- **`Microsoft.Playwright`** (MIT, Microsoft), pinned to the same release as the shell's `playwright-core` (1.65.2). It brings only Microsoft packages with it.
- **`tests/Avysen.EndToEnd.Tests`**, a TUnit project, runs with `dotnet test` like the others. Each test starts the host in-process on its own data directory and signs a page in through `/launch`, as the app's window does.
- **Chromium** is installed by Playwright on first use, into its own cache outside the repository, and one browser is shared by the test run. Tests that use the clipboard take turns, since every page in the browser shares it.
- **The host runs in the Development environment** in these tests, which serves static web assets from the build rather than a published folder. Everything else behaves as in the app: the same session, Host and Origin checks and Content Security Policy.
- **Test pages live in the test project.** `AvysenHost.Create` takes an optional `configure` hook, used only by tests. Through it they register `RouteAssemblies` with their own assembly, and any components their pages need. The app registers none, so test pages are never reachable in it.
- **Content Security Policy violations** are collected from each page through the browser's `securitypolicyviolation` event, so a test can require none.

## Consequences

- The first `dotnet test` on a machine downloads Chromium's headless shell (about 100 MB), and CI downloads it on every run. Running the tests needs Chromium's system libraries, which the Dev Container and CI's Linux runners have.
- Playwright's .NET driver ships Node for Windows x64 only, so on Windows arm64 it relies on x64 emulation. That is checked when CI runs on all platforms.
- A workflow test drives the real app in a browser without the shell. The shell's own smoke test still covers start-up, the tray and the window.
