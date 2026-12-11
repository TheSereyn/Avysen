import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { getSchema } from '@tiptap/core';
import { Node } from '@tiptap/pm/model';
import { EditorState, TextSelection } from '@tiptap/pm/state';
import { extensions } from './extensions.ts';
import { limits, webAddress, withinLimits } from './limits.ts';

const schema = getSchema(extensions());

interface Json {
  type: string;
  attrs?: Record<string, unknown>;
  content?: Json[];
}

const text = (value: string, link?: Record<string, unknown>) =>
  ({ type: 'text', text: value, ...(link ? { marks: [{ type: 'link', attrs: link }] } : {}) });
const paragraph = (...content: Json[]): Json => ({ type: 'paragraph', content });
const stateOf = (...content: Json[]) => EditorState.create({ doc: Node.fromJSON(schema, { type: 'doc', content }) });

/** The document after the limits, checked against the schema, or the same one if nothing needed changing. */
function fit(...content: Json[]): Node {
  const state = stateOf(...content);
  const doc = withinLimits(state)?.doc ?? state.doc;
  doc.check();
  return doc;
}

const depthOf = (node: Node): number => 1 + Math.max(0, ...node.children.map(depthOf));

test('a web address is kept, mended or dropped, as the host accepts', () => {
  const addresses = JSON.parse(readFileSync(new URL('../fixtures/addresses.json', import.meta.url), 'utf8')) as
    { kept: string[]; mended: Record<string, string>; dropped: string[] };

  addresses.kept.forEach((address) => assert.equal(webAddress(address), address));
  Object.entries(addresses.mended).forEach(([address, mended]) => assert.equal(webAddress(address), mended));
  addresses.dropped.forEach((address) => assert.equal(webAddress(address), null, address));
  const longest = 'https://example.com/'.padEnd(limits.hrefMaxLength, 'a');
  assert.equal(webAddress(longest), longest);
  assert.equal(webAddress(`${longest}a`), null);
});

test('a link with a bad address becomes text, and one with a long title loses the title', () => {
  const doc = fit(paragraph(
    text('bad', { href: 'https://[bad', title: null }),
    text(' and '),
    text('titled', { href: 'https://example.com/', title: 'a'.repeat(limits.titleMaxLength + 1) }),
  ));

  assert.equal(doc.textContent, 'bad and titled');
  assert.deepEqual(doc.firstChild?.children.map((node) => node.marks.map((mark) => ({ ...mark.attrs }))), [[], [{ href: 'https://example.com/', title: null }]]);
});

test('a list, code block or cell with a value the host refuses goes back to its default', () => {
  const item = { type: 'listItem', content: [paragraph(text('item'))] };
  const doc = fit(
    { type: 'orderedList', attrs: { start: Number.NaN, type: 'disc' }, content: [item] },
    { type: 'orderedList', attrs: { start: limits.listStartMax + 1, type: 'a' }, content: [item] },
    { type: 'orderedList', attrs: { start: 5, type: 'I' }, content: [item] },
    { type: 'codeBlock', attrs: { language: 'a b' }, content: [text('code')] },
    { type: 'codeBlock', attrs: { language: 'c++' }, content: [text('code')] },
    { type: 'table', content: [{ type: 'tableRow', content: [{ type: 'tableCell', attrs: { colwidth: [Number.NaN] }, content: [paragraph(text('cell'))] }] }] },
  );

  assert.deepEqual(doc.children.slice(0, 5).map((node) => ({ ...node.attrs })), [
    { start: 1, type: null }, { start: 1, type: 'a' }, { start: 5, type: 'I' }, { language: null }, { language: 'c++' },
  ]);
  assert.equal(doc.lastChild?.firstChild?.firstChild?.attrs['colwidth'], null);
});

test('blocks nested too deep are flattened, keeping their text in order', () => {
  const quotes = (count: number, ...inner: Json[]): Json[] =>
    Array.from({ length: count }).reduce<Json[]>((content) => [{ type: 'blockquote', content }], inner);
  const list = (...content: Json[]): Json => ({ type: 'bulletList', content: [{ type: 'listItem', content }] });

  // The deepest that fits: the document, quotes, a paragraph and its text.
  const deepest = quotes(limits.maxDepth - 3, paragraph(text('deep')));
  assert.equal(withinLimits(stateOf(...deepest)), null);

  for (const content of [
    quotes(60, paragraph(text('one')), paragraph(text('two'))),
    quotes(36, paragraph(text('one')), list(paragraph(text('two')))),
    Array.from({ length: 30 }).reduce<Json[]>((inner) => [list(paragraph(), ...inner)], [paragraph(text('one')), paragraph(text('two'))]),
    quotes(35, { type: 'table', content: [{ type: 'tableRow', content: ['one', 'two'].map((cell) => ({ type: 'tableCell', content: [paragraph(text(cell))] })) }] }),
  ]) {
    const doc = fit(...content, paragraph(text('after')));
    assert.ok(depthOf(doc) <= limits.maxDepth);
    assert.equal(doc.textContent, 'onetwoafter');
    assert.equal(withinLimits(EditorState.create({ doc })), null);
  }
});

test('flattening around the cursor leaves it at the end of the text it was in', () => {
  const content = Array.from({ length: 50 }).reduce<Json[]>((inner) => [{ type: 'blockquote', content: inner }], [paragraph(text('deep'))]);
  const state = stateOf(...content, paragraph(text('after')));
  const changed = withinLimits(state.apply(state.tr.setSelection(TextSelection.create(state.doc, 53))));

  assert.ok(changed);
  assert.equal(changed.selection.$from.parent.textContent, 'deep');
  assert.equal(changed.selection.$from.parentOffset, 4);
});
