import assert from 'node:assert/strict';
import { test } from 'node:test';
import { hostExecutable } from './hostExecutable.ts';
import { appOrigin, isAppUrl, isExternalWebUrl, launchUrl } from './navigation.ts';

const origin = appOrigin(51234);

test('keeps the app on the host origin only', () => {
  assert.equal(origin, 'http://127.0.0.1:51234');
  assert.equal(isAppUrl('http://127.0.0.1:51234/tasks?x=1', origin), true);
  assert.equal(isAppUrl('http://127.0.0.1:51235/', origin), false);
  assert.equal(isAppUrl('http://localhost:51234/', origin), false);
  assert.equal(isAppUrl('https://127.0.0.1:51234/', origin), false);
  assert.equal(isAppUrl('file:///etc/passwd', origin), false);
  assert.equal(isAppUrl('not a url', origin), false);
  assert.equal(isAppUrl('http://127.0.0.1:51234/', undefined), false);
});

test('hands only web links to the system browser', () => {
  assert.equal(isExternalWebUrl('https://example.org/'), true);
  assert.equal(isExternalWebUrl('http://example.org/'), true);
  assert.equal(isExternalWebUrl('file:///home/sam/notes.txt'), false);
  assert.equal(isExternalWebUrl('javascript:alert(1)'), false);
  assert.equal(isExternalWebUrl('smb://server/share'), false);
  assert.equal(isExternalWebUrl('not a url'), false);
});

test('builds the launch URL with the secret encoded', () => {
  assert.equal(launchUrl(51234, 'a+b/c'), 'http://127.0.0.1:51234/launch?secret=a%2Bb%2Fc');
});

test('a packaged app always runs the host bundled beside it', () => {
  const location = { isPackaged: true, resourcesPath: '/app/resources', appPath: '/app/resources/app.asar', env: { AVYSEN_HOST_PATH: '/tmp/other' } };
  assert.equal(hostExecutable({ ...location, platform: 'linux' }), '/app/resources/host/Avysen.Host');
  assert.equal(
    hostExecutable({ ...location, platform: 'win32', resourcesPath: 'C:\\Avysen\\resources' }),
    'C:\\Avysen\\resources\\host\\Avysen.Host.exe',
  );
});

test('from the repository the shell runs the Debug build, or the one it is pointed at', () => {
  const location = { isPackaged: false, platform: 'linux' as const, resourcesPath: '/electron/resources', appPath: '/repo/shell' };
  assert.equal(hostExecutable({ ...location, env: {} }), '/repo/src/Avysen.Host/bin/Debug/net10.0/Avysen.Host');
  assert.equal(hostExecutable({ ...location, env: { AVYSEN_HOST_PATH: '/repo/build/Avysen.Host' } }), '/repo/build/Avysen.Host');
});
