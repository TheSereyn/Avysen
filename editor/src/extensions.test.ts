import assert from 'node:assert/strict';
import { test } from 'node:test';
import { getSchema } from '@tiptap/core';
import { extensions } from './extensions.ts';

test('the extensions make a schema without a browser', () => {
  const schema = getSchema(extensions());

  assert.deepEqual(Object.keys(schema.nodes).sort(), [
    'attachment', 'blockquote', 'bulletList', 'callout', 'codeBlock', 'doc', 'hardBreak', 'heading', 'horizontalRule', 'image', 'listItem', 'orderedList',
    'paragraph', 'recordLink', 'table', 'tableCell', 'tableHeader', 'tableRow', 'taskItem', 'taskList', 'taskQuery', 'taskRef', 'text',
  ]);
  assert.deepEqual(Object.keys(schema.marks).sort(), ['bold', 'code', 'italic', 'link', 'strike']);
});

test('a document heading is drawn a level below the page title, and reads back at the level it was drawn from', () => {
  const schema = getSchema(extensions());
  const heading = schema.nodes['heading'];
  assert.ok(heading);

  const drawn = [1, 2, 3].map((level) => (heading.spec.toDOM?.(heading.create({ level })) as unknown as unknown[])[0]);
  assert.deepEqual(drawn, ['h2', 'h3', 'h4']);

  const read = Object.fromEntries((heading.spec.parseDOM ?? []).map((rule) => [rule.tag, (rule.attrs as { level: number }).level]));
  assert.deepEqual(read, { h1: 1, h2: 1, h3: 2, h4: 3, h5: 3, h6: 3 });
});
