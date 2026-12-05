import assert from 'node:assert/strict';
import { mkdtempSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { afterEach, test } from 'node:test';
import { readShellState, writeShellState } from './shellState.ts';

const folders: string[] = [];

afterEach(() => {
  for (const folder of folders.splice(0)) {
    rmSync(folder, { recursive: true, force: true });
  }
});

function temporaryFolder(): string {
  const folder = mkdtempSync(path.join(os.tmpdir(), 'avysen-shell-state-'));
  folders.push(folder);
  return folder;
}

test('a missing file gives the defaults', () => {
  assert.deepEqual(readShellState(path.join(temporaryFolder(), 'state.json')), { trayNoticeShown: false });
});

test('what is written is read back, creating the folder', () => {
  const file = path.join(temporaryFolder(), 'shell', 'state.json');

  writeShellState(file, { trayNoticeShown: true });

  assert.deepEqual(readShellState(file), { trayNoticeShown: true });
  assert.deepEqual(readdirSync(path.dirname(file)), ['state.json']);
});

for (const [name, content] of [
  ['not JSON', '{ trayNoticeShown'],
  ['an array', '[true]'],
  ['null', 'null'],
  ['a value of the wrong type', '{"trayNoticeShown":"yes"}'],
] as const) {
  test(`a file holding ${name} gives the defaults`, () => {
    const file = path.join(temporaryFolder(), 'state.json');
    writeFileSync(file, content);

    assert.deepEqual(readShellState(file), { trayNoticeShown: false });
  });
}
