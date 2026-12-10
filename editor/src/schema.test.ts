import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { describeSchema } from './schema.ts';

// The host checks every document against its own copy of the schema. Both must equal this file, and
// the host's DocumentSchemaTests check its side, so a change to one that isn't made to the other fails.
test('the editor schema is the one the host checks documents against', () => {
  const expected = JSON.parse(readFileSync(new URL('../schema.json', import.meta.url), 'utf8'));

  assert.deepStrictEqual(describeSchema(), expected);
});

// The fixture is a document in exactly the form the editor writes, which the host's tests read too.
test('the fixture with every node and mark is a document as the editor writes it', async () => {
  const { getSchema } = await import('@tiptap/core');
  const { Node } = await import('@tiptap/pm/model');
  const { extensions } = await import('./extensions.ts');
  const fixture = JSON.parse(readFileSync(new URL('../fixtures/every-node.json', import.meta.url), 'utf8'));
  const schema = getSchema(extensions());

  const document = Node.fromJSON(schema, fixture);
  document.check();

  assert.deepStrictEqual(JSON.parse(JSON.stringify(document.toJSON())), fixture);
  const used = new Set<string>();
  document.descendants((node) => {
    used.add(node.type.name);
    node.marks.forEach((mark) => used.add(mark.type.name));
  });
  used.add('doc');
  assert.deepStrictEqual([...used].sort(), [...Object.keys(schema.nodes), ...Object.keys(schema.marks)].sort());
});
