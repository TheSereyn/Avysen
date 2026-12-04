import assert from 'node:assert/strict';
import { randomBytes } from 'node:crypto';
import { mkdtempSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { afterEach, test } from 'node:test';
import { HostProcess } from './hostProcess.ts';

// These run the real host: the Debug build from `dotnet build`, or the one named by AVYSEN_HOST_PATH
// (CI points it at its Release build).
const executable = path.resolve(
  process.env['AVYSEN_HOST_PATH'] ??
    path.join(import.meta.dirname, '..', '..', 'src', 'Avysen.Host', 'bin', 'Debug', 'net10.0', process.platform === 'win32' ? 'Avysen.Host.exe' : 'Avysen.Host'),
);

const options = { timeout: 60_000 };
const folders: string[] = [];
const hosts: HostProcess[] = [];

afterEach(async () => {
  await Promise.all(hosts.splice(0).map((host) => host.quit(5_000)));
  for (const folder of folders.splice(0)) {
    rmSync(folder, { recursive: true, force: true, maxRetries: 20, retryDelay: 100 });
  }
});

function startHost(dataDirectory = temporaryFolder()): { host: HostProcess; launchSecret: string; dataDirectory: string } {
  const launchSecret = randomBytes(32).toString('base64url');
  const env = { ...process.env };
  delete env['ASPNETCORE_ENVIRONMENT'];
  delete env['DOTNET_ENVIRONMENT'];
  const host = HostProcess.start({ executable, dataDirectory, launchSecret, env });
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

test('quits the host cleanly', options, async () => {
  const { host } = startHost();
  await host.ready;

  const exit = await host.quit();

  assert.deepEqual(exit, { code: 0, signal: null });
  assert.equal(host.quitting, true);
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
