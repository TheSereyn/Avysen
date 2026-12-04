import assert from 'node:assert/strict';
import { test } from 'node:test';
import { logsDirectory, resolveDataDirectory } from './dataDirectory.ts';

// The same cases as tests/Avysen.Host.Tests/Storage/DataDirectoryTests.cs, so shell and host agree.

test('uses LOCALAPPDATA on Windows', () => {
  const env = { LOCALAPPDATA: 'C:\\Users\\Sam\\AppData\\Local' };
  assert.equal(resolveDataDirectory({ platform: 'win32', env, home: 'C:\\Users\\Sam' }), 'C:\\Users\\Sam\\AppData\\Local\\Avysen');
});

test('falls back to the profile on Windows without LOCALAPPDATA', () => {
  assert.equal(resolveDataDirectory({ platform: 'win32', env: {}, home: 'C:\\Users\\Sam' }), 'C:\\Users\\Sam\\AppData\\Local\\Avysen');
});

test('uses XDG_DATA_HOME on Linux', () => {
  const env = { XDG_DATA_HOME: '/home/sam/.data' };
  assert.equal(resolveDataDirectory({ platform: 'linux', env, home: '/home/sam' }), '/home/sam/.data/avysen');
});

test('ignores a relative XDG_DATA_HOME', () => {
  const env = { XDG_DATA_HOME: 'relative' };
  assert.equal(resolveDataDirectory({ platform: 'linux', env, home: '/home/sam' }), '/home/sam/.local/share/avysen');
});

test('uses the Flatpak data folder without XDG_DATA_HOME', () => {
  const env = { FLATPAK_ID: 'com.thesereyn.Avysen' };
  assert.equal(
    resolveDataDirectory({ platform: 'linux', env, home: '/home/sam' }),
    '/home/sam/.var/app/com.thesereyn.Avysen/data/avysen',
  );
});

test('uses ~/.local/share on Linux otherwise', () => {
  assert.equal(resolveDataDirectory({ platform: 'linux', env: {}, home: '/home/sam' }), '/home/sam/.local/share/avysen');
});

test('honours the same override the host reads', () => {
  const env = { Avysen__DataDirectory: ' /srv/avysen-data ', XDG_DATA_HOME: '/home/sam/.data' };
  assert.equal(resolveDataDirectory({ platform: 'linux', env, home: '/home/sam' }), '/srv/avysen-data');
});

test('keeps logs in the data directory', () => {
  assert.equal(logsDirectory('/home/sam/.local/share/avysen', 'linux'), '/home/sam/.local/share/avysen/logs');
  assert.equal(logsDirectory('C:\\Data\\Avysen', 'win32'), 'C:\\Data\\Avysen\\logs');
});
