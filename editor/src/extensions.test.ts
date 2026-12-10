import assert from 'node:assert/strict';
import { test } from 'node:test';
import { getSchema } from '@tiptap/core';
import { extensions } from './extensions.ts';

test('the extensions make a schema without a browser', () => {
  const schema = getSchema(extensions());

  assert.deepEqual(Object.keys(schema.nodes).sort(), [
    'blockquote', 'bulletList', 'callout', 'codeBlock', 'doc', 'hardBreak', 'heading', 'horizontalRule', 'listItem', 'orderedList',
    'paragraph', 'table', 'tableCell', 'tableHeader', 'tableRow', 'taskItem', 'taskList', 'taskRef', 'text',
  ]);
  assert.deepEqual(Object.keys(schema.marks).sort(), ['bold', 'code', 'italic', 'link', 'strike']);
});
