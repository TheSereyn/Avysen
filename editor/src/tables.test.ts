import assert from 'node:assert/strict';
import { test } from 'node:test';
import { getSchema } from '@tiptap/core';
import { extensions } from './extensions.ts';
import { tableKeys } from './tables.ts';

// A cell with text in it, as pasted markup has.
const element = (attributes: Record<string, string>) =>
  ({ getAttribute: (name: string) => attributes[name] ?? null, style: { textAlign: '' }, closest: () => null, children: [], textContent: 'Text' }) as unknown as HTMLElement;

test('a pasted cell never spans rows or columns', () => {
  const schema = getSchema(extensions());
  for (const name of ['tableCell', 'tableHeader']) {
    // The rule that reads a cell with content.
    const rule = schema.nodes[name]?.spec.parseDOM?.find((candidate) => candidate.getAttrs?.(element({})) !== false);
    assert.ok(rule?.getAttrs, name);

    const attrs = rule.getAttrs(element({ colspan: '3', rowspan: '2' })) as Record<string, unknown>;

    assert.equal(attrs['colspan'], 1, name);
    assert.equal(attrs['rowspan'], 1, name);
  }
});

test('a cell\'s alignment is drawn with a data attribute, never a style', () => {
  const schema = getSchema(extensions());
  const cell = schema.nodes['tableCell']!;
  const paragraph = schema.nodes['paragraph']!.create();

  const aligned = cell.spec.toDOM!(cell.create({ align: 'center' }, paragraph)) as [string, Record<string, unknown>, number];
  const plain = cell.spec.toDOM!(cell.create(null, paragraph)) as [string, Record<string, unknown>, number];

  assert.equal(aligned[1]['data-align'], 'center');
  assert.equal(aligned[1]['style'], undefined);
  assert.equal(plain[1]['data-align'], undefined);
  assert.equal(plain[1]['style'], undefined);
});

test('the keys that change a table add and remove rows and columns', () => {
  assert.deepEqual(tableKeys, {
    'Alt-Shift-ArrowDown': 'addRowAfter',
    'Alt-Shift-ArrowUp': 'addRowBefore',
    'Alt-Shift-ArrowRight': 'addColumnAfter',
    'Alt-Shift-ArrowLeft': 'addColumnBefore',
    'Alt-Shift-Backspace': 'deleteRow',
    'Alt-Shift-Delete': 'deleteColumn',
  });
});
