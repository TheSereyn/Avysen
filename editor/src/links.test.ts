import assert from 'node:assert/strict';
import { test } from 'node:test';
import { getSchema } from '@tiptap/core';
import { extensions } from './extensions.ts';
import { pickerItems } from './linkPicker.ts';
import { hrefOf, textOf } from './recordLink.ts';

const id = '0193a1b2-0000-7000-8000-000000000001';

test('a link shows its target\'s current title, and says when the target is archived, deleted or gone', () => {
  assert.equal(textOf('page', { kind: 'page', id, title: 'Garden', state: 'live' }), 'Garden');
  assert.equal(textOf('page', { kind: 'page', id, title: 'Garden', state: 'archived' }), 'Garden (archived)');
  assert.equal(textOf('area', { kind: 'area', id, title: 'Home', state: 'deleted' }), 'Home (deleted)');
  assert.equal(textOf('area', { kind: 'area', id, title: '', state: 'missing' }), 'Missing area');
  assert.equal(textOf('page', undefined), 'Linked page');
});

test('a link goes to its target\'s screen', () => {
  assert.equal(hrefOf('page', id), `pages/${id}`);
  assert.equal(hrefOf('area', id), `areas/${id}`);
});

test('the picker lists pages and areas, saying which each is', () => {
  const items = pickerItems([
    { kind: 'page', id, title: 'Garden', state: 'live' },
    { kind: 'area', id, title: 'Home', state: 'live' },
  ]);

  assert.deepEqual(items.map((item) => [item.title, item.detail]), [['Garden', 'Page'], ['Home', 'Area']]);
});

test('pasted markup makes a link only to a page or an area, by its exact id', () => {
  const rule = getSchema(extensions()).nodes['recordLink']?.spec.parseDOM?.[0];
  assert.ok(rule?.getAttrs);
  const element = (kind: string, linkId: string) => ({ getAttribute: (name: string) => (name === 'data-kind' ? kind : name === 'data-id' ? linkId : null) }) as unknown as HTMLElement;

  assert.deepEqual(rule.getAttrs(element('page', id)), { kind: 'page', id });
  assert.deepEqual(rule.getAttrs(element('area', id)), { kind: 'area', id });
  assert.equal(rule.getAttrs(element('task', id)), false);
  assert.equal(rule.getAttrs(element('page', id.toUpperCase())), false);
  assert.equal(rule.getAttrs(element('page', 'javascript:alert(1)')), false);
});
