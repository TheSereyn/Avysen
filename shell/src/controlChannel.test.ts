import assert from 'node:assert/strict';
import { test } from 'node:test';
import { parseHostLine, serialize } from './controlChannel.ts';

test('reads ready with its port', () => {
  assert.deepEqual(parseHostLine('{"type":"ready","port":51234}'), {
    kind: 'message',
    message: { type: 'ready', port: 51234 },
  });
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
] as const) {
  test(`rejects ${line}`, () => {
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
