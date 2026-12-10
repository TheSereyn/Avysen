import assert from 'node:assert/strict';
import { test } from 'node:test';
import { getSchema } from '@tiptap/core';
import { extensions } from './extensions.ts';

test('the extensions make a schema without a browser', () => {
  const schema = getSchema(extensions());

  assert.deepEqual(Object.keys(schema.nodes).sort(), ['doc', 'paragraph', 'text']);
  assert.deepEqual(Object.keys(schema.marks), []);
});
