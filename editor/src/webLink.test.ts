import assert from 'node:assert/strict';
import { test } from 'node:test';
import { getSchema } from '@tiptap/core';
import { Node } from '@tiptap/pm/model';
import { extensions } from './extensions.ts';
import { hintOf, linkAt } from './webLink.ts';

const schema = getSchema(extensions());
const link = (title: string | null) => schema.marks['link']!.create({ href: 'https://example.com/', title });

test('a position in a link or at either end of it is in the link', () => {
  const doc = Node.fromJSON(schema, {
    type: 'doc',
    content: [{
      type: 'paragraph',
      content: [{ type: 'text', text: 'a ' }, { type: 'text', text: 'site', marks: [{ type: 'link', attrs: { href: 'https://example.com/', title: null } }] }, { type: 'text', text: ' b' }],
    }],
  });

  const inLink = [1, 2, 3, 5, 7, 8, 9].filter((position) => linkAt(doc.resolve(position)) !== undefined);
  assert.deepEqual(inLink, [3, 5, 7]);
});

test('a link\'s hint is its title, if it has one, its address and how to open it', () => {
  assert.equal(hintOf(link(null)), 'https://example.com/\nCtrl+click or Alt+Enter to open');
  assert.equal(hintOf(link('A site')), 'A site\nhttps://example.com/\nCtrl+click or Alt+Enter to open');
});
