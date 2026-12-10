import assert from 'node:assert/strict';
import { test } from 'node:test';
import { getSchema, type Editor } from '@tiptap/core';
import { extensions } from './extensions.ts';
import { filterSlashItems, slashItems, tableItems } from './slashMenu.ts';

const titles = (query: string) => filterSlashItems(query).map((item) => item.title);

test('with nothing typed, the menu lists every block', () => {
  assert.deepEqual(titles(''), slashItems.map((item) => item.title));
});

test('typing filters by the start of the title, a word in it, or a keyword, ignoring case', () => {
  // Header row is offered only inside a table, where its actions come first.
  assert.deepEqual(titles('head'), ['Header row', 'Heading 1', 'Heading 2', 'Heading 3']);
  assert.deepEqual(titles('H2'), ['Heading 2']);
  assert.deepEqual(titles('list'), ['Bulleted list', 'Numbered list', 'Task list']);
  assert.deepEqual(titles('todo'), ['Checklist']);
  assert.deepEqual(titles('hr'), ['Divider']);
  assert.deepEqual(titles('nothing like this'), []);
});

// Every block is in the menu now.
const notYetInTheMenu: string[] = [];

test('the menu offers every block in the schema', () => {
  const schema = getSchema(extensions());
  const blocks = Object.values(schema.nodes)
    .filter((type) => type.spec.group?.split(' ').includes('block'))
    .map((type) => type.name)
    .filter((name) => !notYetInTheMenu.includes(name));
  // One item adds a file, which shows as an image or a download by what it is.
  const offered = slashItems
    .filter((item) => !tableItems.includes(item))
    .flatMap((item) => (item.id === 'file' ? ['image', 'attachment'] : [item.id.replace(/^heading\d$/, 'heading')]));

  assert.deepEqual([...new Set(offered)].sort(), blocks.sort());
  assert.ok(notYetInTheMenu.every((name) => !offered.includes(name)), 'a block that is in the menu should come off the list above');
});

test('the task embeds are offered only where the page can show them and make tasks', () => {
  const editorWith = (options: Record<string, Record<string, unknown>>) =>
    ({ extensionManager: { extensions: Object.entries(options).map(([name, value]) => ({ name, options: value })) } }) as unknown as Editor;
  const item = (id: string) => slashItems.find((candidate) => candidate.id === id);
  const none = editorWith({ taskRef: { createTask: null }, taskQuery: { component: null } });
  const both = editorWith({ taskRef: { createTask: async () => null }, taskQuery: { component: 'task-list-embed' } });

  assert.equal(item('taskRef')?.available?.(none), false);
  assert.equal(item('taskQuery')?.available?.(none), false);
  assert.equal(item('taskRef')?.available?.(both), true);
  assert.equal(item('taskQuery')?.available?.(both), true);
});

test('a table is offered outside a table, and ways to change it only inside one', () => {
  const editorIn = (table: boolean) => ({ isActive: (name: string) => table && name === 'table' }) as unknown as Editor;
  const table = slashItems.find((item) => item.id === 'table');

  assert.equal(table?.available?.(editorIn(false)), true);
  assert.equal(table?.available?.(editorIn(true)), false);
  assert.ok(tableItems.length > 0);
  assert.ok(tableItems.every((item) => item.available?.(editorIn(true)) === true && item.available?.(editorIn(false)) === false));
  assert.deepEqual(filterSlashItems('row', tableItems).map((item) => item.title), ['Add row below', 'Add row above', 'Delete row', 'Header row']);
  assert.deepEqual(filterSlashItems('column', tableItems).map((item) => item.title), ['Add column right', 'Add column left', 'Delete column']);
  // Each action that has keys shows them.
  assert.deepEqual(tableItems.map((item) => item.detail), [
    'Alt+Shift+↓', 'Alt+Shift+↑', 'Alt+Shift+→', 'Alt+Shift+←', 'Alt+Shift+Backspace', 'Alt+Shift+Delete', undefined, undefined,
  ]);
});

test('images and files are offered only where the page can store them', () => {
  const editorWith = (upload: unknown) =>
    ({ extensionManager: { extensions: [{ name: 'attachments', options: { upload, refuse: null, maxSize: 1 } }] } }) as unknown as Editor;
  const item = slashItems.find((candidate) => candidate.id === 'file');

  assert.equal(item?.available?.(editorWith(null)), false);
  assert.equal(item?.available?.(editorWith(async () => null)), true);
});
