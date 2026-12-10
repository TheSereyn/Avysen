import assert from 'node:assert/strict';
import { randomBytes } from 'node:crypto';
import { existsSync, mkdtempSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { afterEach, test } from 'node:test';
import { hostExecutable } from './hostExecutable.ts';
import type { HostMessage } from './controlChannel.ts';
import { HostProcess } from './hostProcess.ts';

// These run the real host as the app does: the self-contained one `npm run host` publishes, or the one
// named by AVYSEN_HOST_PATH. A plain build serves its static assets only in Development.
const executable = hostExecutable({
  isPackaged: false,
  platform: process.platform,
  resourcesPath: '',
  appPath: path.join(import.meta.dirname, '..'),
  env: process.env,
});

if (!existsSync(executable)) {
  throw new Error(`No host at ${executable}. Run \`npm run host\` first.`);
}

const options = { timeout: 60_000 };
const folders: string[] = [];
const hosts: HostProcess[] = [];

afterEach(async () => {
  await Promise.all(hosts.splice(0).map((host) => host.quit(5_000)));
  for (const folder of folders.splice(0)) {
    rmSync(folder, { recursive: true, force: true, maxRetries: 20, retryDelay: 100 });
  }
});

function startHost(
  dataDirectory = temporaryFolder(),
  onMessage?: (message: HostMessage) => void,
): { host: HostProcess; launchSecret: string; dataDirectory: string } {
  const launchSecret = randomBytes(32).toString('base64url');
  const env = { ...process.env };
  delete env['ASPNETCORE_ENVIRONMENT'];
  delete env['DOTNET_ENVIRONMENT'];
  const host = HostProcess.start({ executable, dataDirectory, launchSecret, env, ...(onMessage ? { onMessage } : {}) });
  hosts.push(host);
  return { host, launchSecret, dataDirectory };
}

function temporaryFolder(): string {
  const folder = mkdtempSync(path.join(os.tmpdir(), 'avysen-shell-tests-'));
  folders.push(folder);
  return folder;
}

test('starts the host, which serves the app once the launch secret is exchanged', options, async () => {
  const { host, launchSecret, dataDirectory } = startHost();

  const port = await host.ready;

  const refused = await fetch(`http://127.0.0.1:${port}/`, { redirect: 'manual' });
  assert.equal(refused.status, 403);

  const launch = await fetch(`http://127.0.0.1:${port}/launch?secret=${launchSecret}`, { redirect: 'manual' });
  assert.equal(launch.status, 302);
  const cookie = launch.headers.get('set-cookie')?.split(';')[0];
  assert.ok(cookie);

  const page = await fetch(`http://127.0.0.1:${port}/`, { headers: { cookie } });
  assert.equal(page.status, 200);

  // The host keeps its database and logs in the data directory the shell gave it.
  assert.ok(readdirSync(dataDirectory).includes('avysen.db'));
});

test('serves the stylesheets and scripts the page needs, whatever the shell\'s working directory', options, async () => {
  const { host, launchSecret } = startHost();
  const port = await host.ready;
  const launch = await fetch(`http://127.0.0.1:${port}/launch?secret=${launchSecret}`, { redirect: 'manual' });
  const cookie = launch.headers.get('set-cookie')?.split(';')[0] ?? '';

  const html = await (await fetch(`http://127.0.0.1:${port}/`, { headers: { cookie } })).text();
  const assets = [...html.matchAll(/(?:href|src)="([^"]+\.(css|js))"/g)].map((match) => ({ url: match[1]!, kind: match[2]! }));
  assert.ok(assets.some((asset) => asset.kind === 'css'));
  assert.ok(assets.some((asset) => asset.url.startsWith('_framework/blazor.web.')));
  // The editor island is loaded as a module when a page needs it, so the page doesn't link it.
  assets.push({ url: '_content/Avysen.UI/editor/editor.js', kind: 'js' });

  for (const asset of assets) {
    const response = await fetch(new URL(asset.url, `http://127.0.0.1:${port}/`), { headers: { cookie } });
    assert.equal(response.status, 200, asset.url);
    assert.match(response.headers.get('content-type') ?? '', asset.kind === 'css' ? /^text\/css/ : /javascript/, asset.url);
    assert.ok((await response.text()).length > 0, `${asset.url} is empty`);
  }
});

test('the published host carries the licences of what ships with it', () => {
  for (const file of [
    'LICENSE',
    'THIRD-PARTY-NOTICES.md',
    'Microsoft.NETCore.App/LICENSE.txt',
    'Microsoft.NETCore.App/THIRD-PARTY-NOTICES.txt',
    'Microsoft.AspNetCore.App/LICENSE.txt',
    'Microsoft.AspNetCore.App/THIRD-PARTY-NOTICES.txt',
  ]) {
    assert.ok(existsSync(path.join(path.dirname(executable), 'licences', file)), `No licences/${file}.`);
  }

  // The editor's packages, with the bundle they are in.
  assert.ok(existsSync(path.join(path.dirname(executable), 'wwwroot', '_content', 'Avysen.UI', 'editor', 'licences.txt')), 'No editor licences.');
});

test('quits the host cleanly', options, async () => {
  const { host } = startHost();
  await host.ready;

  const exit = await host.quit();

  assert.deepEqual(exit, { code: 0, signal: null });
  assert.equal(host.quitting, true);
});

test('asking the host to quit again waits for the same stop', options, async () => {
  const { host } = startHost();
  await host.ready;

  const first = host.quit();
  const second = host.quit();

  assert.equal(second, first);
  assert.deepEqual(await second, { code: 0, signal: null });
});

test('notices when the host stops without being asked', options, async () => {
  const { host } = startHost();
  await host.ready;

  process.kill(host.pid!, 'SIGKILL');
  const exit = await host.exited;

  assert.notDeepEqual(exit, { code: 0, signal: null });
  assert.equal(host.quitting, false);
});

test('fails start-up when the host stops before it is ready', options, async () => {
  // A file where the data directory should be, so the host cannot open its database.
  const blocked = path.join(temporaryFolder(), 'not-a-folder');
  writeFileSync(blocked, '');
  const { host } = startHost(blocked);

  await assert.rejects(host.ready, /stopped before it was ready/);
});

test('fails start-up when the host cannot be run', options, async () => {
  const launchSecret = randomBytes(32).toString('base64url');
  const host = HostProcess.start({
    executable: path.join(temporaryFolder(), 'missing-host'),
    dataDirectory: temporaryFolder(),
    launchSecret,
    env: process.env,
  });

  await assert.rejects(host.ready, /stopped before it was ready/);
});

test('passes on the quick capture shortcut the host sends after ready', options, async () => {
  const message = new Promise<HostMessage>((resolve) => startHost(undefined, resolve));

  assert.deepEqual(await message, { type: 'captureShortcut', accelerator: 'Control+Alt+Space' });
});

test('asks the host to back up, and passes on its notification', options, async () => {
  let notified: (message: HostMessage) => void = () => {};
  const notification = new Promise<HostMessage>((resolve) => (notified = resolve));
  const { host } = startHost(undefined, (message) => {
    if (message.type === 'notify') {
      notified(message);
    }
  });
  await host.ready;

  assert.equal(host.send({ type: 'backUpNow' }), true);

  assert.deepEqual(await notification, { type: 'notify', title: 'Backup complete', body: 'Your data is backed up.' });
});

test('sends nothing once the host is stopping', options, async () => {
  const { host } = startHost();
  await host.ready;

  await host.quit();

  assert.equal(host.send({ type: 'backUpNow' }), false);
});
