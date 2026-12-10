import assert from 'node:assert/strict';
import { test } from 'node:test';
import { getSchema } from '@tiptap/core';
import { extensions } from './extensions.ts';
import { filterSlashItems, slashItems } from './slashMenu.ts';

const titles = (query: string) => filterSlashItems(query).map((item) => item.title);

test('with nothing typed, the menu lists every block', () => {
  assert.deepEqual(titles(''), slashItems.map((item) => item.title));
});

test('typing filters by the start of the title, a word in it, or a keyword, ignoring case', () => {
  assert.deepEqual(titles('head'), ['Heading 1', 'Heading 2', 'Heading 3']);
  assert.deepEqual(titles('H2'), ['Heading 2']);
  assert.deepEqual(titles('list'), ['Bulleted list', 'Numbered list']);
  assert.deepEqual(titles('todo'), ['Checklist']);
  assert.deepEqual(titles('hr'), ['Divider']);
  assert.deepEqual(titles('nothing like this'), []);
});

// Tables and task embeds join the menu with their own issues (#145, #150).
const notYetInTheMenu = ['table', 'taskRef'];

test('the menu offers every block in the schema', () => {
  const schema = getSchema(extensions());
  const blocks = Object.values(schema.nodes)
    .filter((type) => type.spec.group?.split(' ').includes('block'))
    .map((type) => type.name)
    .filter((name) => !notYetInTheMenu.includes(name));
  const offered = slashItems.map((item) => item.id.replace(/^heading\d$/, 'heading'));

  assert.deepEqual([...new Set(offered)].sort(), blocks.sort());
  assert.ok(notYetInTheMenu.every((name) => !offered.includes(name)), 'a block that is in the menu should come off the list above');
});
