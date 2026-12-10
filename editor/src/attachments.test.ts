import assert from 'node:assert/strict';
import { test } from 'node:test';
import { getSchema, type Editor } from '@tiptap/core';
import { addFiles, attachmentHref, type AttachmentOptions, type StoredAttachment } from './attachments.ts';
import { extensions } from './extensions.ts';

const id = '0193a1b2-0000-7000-8000-000000000004';

const element = (attributes: Record<string, string>) => ({ getAttribute: (name: string) => attributes[name] ?? null }) as unknown as HTMLElement;

test('an attachment is served from the app\'s own route, by its id', () => {
  assert.equal(attachmentHref(id), `attachments/${id}`);
});

test('pasted markup keeps only images and files that are already Avysen\'s, by their exact id', () => {
  const schema = getSchema(extensions());
  const image = schema.nodes['image']?.spec.parseDOM?.[0];
  const file = schema.nodes['attachment']?.spec.parseDOM?.[0];
  assert.ok(image?.getAttrs && file?.getAttrs);

  assert.equal(image.tag, 'img[data-attachment-id]');
  assert.deepEqual(image.getAttrs(element({ 'data-attachment-id': id, alt: 'Garden' })), { id, alt: 'Garden' });
  assert.equal(image.getAttrs(element({ 'data-attachment-id': id.toUpperCase() })), false);
  assert.equal(image.getAttrs(element({ 'data-attachment-id': '../avysen.db' })), false);
  assert.deepEqual(file.getAttrs(element({ 'data-attachment-id': id, 'data-name': 'Manual.pdf' })), { id, name: 'Manual.pdf' });
  assert.equal(file.getAttrs(element({ 'data-attachment-id': id, 'data-name': '' })), false);
});

test('an image shows from the route with its text, and a file is a download under its name', () => {
  const schema = getSchema(extensions());
  const image = schema.nodes['image']!.create({ id, alt: 'Garden' });
  const file = schema.nodes['attachment']!.create({ id, name: 'Manual.pdf' });

  assert.deepEqual(schema.nodes['image']!.spec.toDOM!(image), ['img', { class: 'attachment-image', src: `attachments/${id}`, alt: 'Garden', 'data-attachment-id': id, draggable: 'false' }]);
  assert.deepEqual(schema.nodes['attachment']!.spec.toDOM!(file), ['div', { class: 'attachment', 'data-attachment-id': id, 'data-name': 'Manual.pdf' },
    ['a', { href: `attachments/${id}`, download: 'Manual.pdf', draggable: 'false' }, 'Manual.pdf']]);
});

/** Just enough of an editor for addFiles: its options, and a record of what it inserted. */
function fakeEditor(options: AttachmentOptions) {
  const inserted: unknown[] = [];
  const chain = {
    focus: () => chain,
    insertContentAt: (_at: number, content: unknown) => {
      inserted.push(content);
      return chain;
    },
    run: () => true,
  };
  const editor = {
    isDestroyed: false,
    extensionManager: { extensions: [{ name: 'attachments', options }] },
    state: { selection: { from: 1 }, doc: { content: { size: 10 } } },
    chain: () => chain,
  } as unknown as Editor;
  return { editor, inserted };
}

const file = (name: string, size: number) => ({ name, size, type: '' }) as File;

test('files are stored one by one and inserted together, and one too large is refused without being sent', async () => {
  const sent: string[] = [];
  const refused: string[] = [];
  const { editor, inserted } = fakeEditor({
    maxSize: 100,
    upload: async (chosen) => {
      sent.push(chosen.name);
      return chosen.name.endsWith('.png')
        ? { id, image: true, name: chosen.name } satisfies StoredAttachment
        : { id, image: false, name: chosen.name };
    },
    refuse: (chosen) => refused.push(chosen.name),
  });

  const added = await addFiles(editor, [file('garden.png', 10), file('huge.mov', 101), file('manual.pdf', 100)]);

  assert.equal(added, 2);
  assert.deepEqual(sent, ['garden.png', 'manual.pdf']);
  assert.deepEqual(refused, ['huge.mov']);
  assert.deepEqual(inserted, [[
    { type: 'image', attrs: { id, alt: 'garden.png' } },
    { type: 'attachment', attrs: { id, name: 'manual.pdf' } },
  ]]);
});

test('nothing is inserted when no file was stored, or files can\'t be added', async () => {
  const failing = fakeEditor({ maxSize: 100, upload: async () => null, refuse: null });
  assert.equal(await addFiles(failing.editor, [file('garden.png', 10)]), 0);
  assert.deepEqual(failing.inserted, []);

  const off = fakeEditor({ maxSize: 100, upload: null, refuse: null });
  assert.equal(await addFiles(off.editor, [file('garden.png', 10)]), 0);
});
