import assert from 'node:assert/strict';
import { test } from 'node:test';
import { parseHostLine, serialize } from './controlChannel.ts';

test('reads ready with its port', () => {
  assert.deepEqual(parseHostLine('{"type":"ready","port":51234}'), {
    kind: 'message',
    message: { type: 'ready', port: 51234 },
  });
});

test('reads the quick capture shortcut', () => {
  assert.deepEqual(parseHostLine('{"type":"captureShortcut","accelerator":"Control+Alt+Space"}'), {
    kind: 'message',
    message: { type: 'captureShortcut', accelerator: 'Control+Alt+Space' },
  });
});

test('reads a notification', () => {
  assert.deepEqual(parseHostLine('{"type":"notify","title":"Backup complete","body":"Your data is backed up."}'), {
    kind: 'message',
    message: { type: 'notify', title: 'Backup complete', body: 'Your data is backed up.' },
  });
});

test('reads restart', () => {
  assert.deepEqual(parseHostLine('{"type":"restart"}'), { kind: 'message', message: { type: 'restart' } });
});

test('reports an unknown type without treating it as invalid', () => {
  assert.deepEqual(parseHostLine('{"type":"show-window"}'), { kind: 'unknown', type: 'show-window' });
});

for (const [line, reason] of [
  ['not json', 'not JSON'],
  ['[1,2]', 'not a JSON object'],
  ['{"port":51234}', 'missing type'],
  ['{"type":"ready","port":51234,"extra":true}', 'unknown property'],
  ['{"type":"ready","port":1,"port":2}', 'duplicate property'],
  ['{"type":"ready","type":"ready","port":1}', 'duplicate property'],
  ['{"type":"ready","port":"51234"}', 'ready needs a port from 1 to 65535'],
  ['{"type":"ready","port":70000}', 'ready needs a port from 1 to 65535'],
  ['{"type":"ready","port":1.5}', 'ready needs a port from 1 to 65535'],
  ['{"type":"captureShortcut","accelerator":"Control+Alt+Space","extra":1}', 'unknown property'],
  ['{"type":"captureShortcut","accelerator":"Space"}', 'captureShortcut needs an accelerator such as Control+Alt+Space'],
  ['{"type":"captureShortcut","accelerator":"Control+Alt+ "}', 'captureShortcut needs an accelerator such as Control+Alt+Space'],
  ['{"type":"captureShortcut","accelerator":7}', 'captureShortcut needs an accelerator such as Control+Alt+Space'],
  ['{"type":"notify","title":"Backup","body":"Done","extra":1}', 'unknown property'],
  ['{"type":"restart","now":true}', 'unknown property'],
  ['{"type":"notify","title":" ","body":"Done"}', 'notify needs a title of up to 100 characters and a body of up to 500'],
  ['{"type":"notify","title":"Backup"}', 'notify needs a title of up to 100 characters and a body of up to 500'],
  [`{"type":"notify","title":"Backup","body":"${'x'.repeat(501)}"}`, 'notify needs a title of up to 100 characters and a body of up to 500'],
] as const) {
  test(`rejects ${line.slice(0, 80)}`, () => {
    assert.deepEqual(parseHostLine(line), { kind: 'invalid', reason });
  });
}

test('does not mistake nested or quoted names for duplicates', () => {
  assert.deepEqual(parseHostLine('{"type":"later","detail":{"type":"x","port":1},"note":"\\"type\\":"}'), {
    kind: 'unknown',
    type: 'later',
  });
});

test('writes quit as one line', () => {
  assert.equal(serialize({ type: 'quit' }), '{"type":"quit"}\n');
});

test('writes back up now as one line', () => {
  assert.equal(serialize({ type: 'backUpNow' }), '{"type":"backUpNow"}\n');
});
