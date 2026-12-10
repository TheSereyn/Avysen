import assert from 'node:assert/strict';
import { test } from 'node:test';
import { droppedElements, fileFromDataAddress, formattingOf, isWebAddress } from './paste.ts';

// A 1 × 1 PNG.
const png = 'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==';

test('formatting written as styles is read as the editor\'s marks and alignment', () => {
  assert.deepEqual(formattingOf('font-weight:700'), { bold: true });
  assert.deepEqual(formattingOf('FONT-WEIGHT: bold !important'), { bold: true });
  assert.deepEqual(formattingOf('font-weight:normal'), { bold: false });
  assert.deepEqual(formattingOf('font-weight:400;font-style:italic'), { bold: false, italic: true });
  assert.deepEqual(formattingOf('font-style:normal'), { italic: false });
  assert.deepEqual(formattingOf('text-decoration: underline line-through'), { strike: true });
  assert.deepEqual(formattingOf('text-align:center'), { align: 'center' });
  assert.deepEqual(formattingOf('text-align:justify;color:red;background:url(https://example.com/x)'), {});
  assert.deepEqual(formattingOf('font-weight:heavy;nonsense'), {});
});

test('only web addresses are kept as links', () => {
  assert.ok(isWebAddress('https://example.com'));
  assert.ok(isWebAddress(' HTTP://example.com/a'));
  for (const href of ['javascript:alert(1)', 'data:text/html,x', 'file:///etc/passwd', 'mailto:someone@example.com', '//example.com', 'vbscript:x', '']) {
    assert.equal(isWebAddress(href), false, href);
  }
});

test('an image written in as data becomes a file of its type; anything else is nothing', () => {
  const file = fileFromDataAddress(`data:image/png;base64,${png}`, 0);
  assert.ok(file);
  assert.equal(file.name, 'Pasted image.png');
  assert.equal(file.type, 'image/png');
  assert.equal(file.size, 70);
  assert.equal(fileFromDataAddress(`data:image/jpeg;base64,${png}`, 2)?.name, 'Pasted image 3.jpg');

  for (const address of [
    'https://example.com/tracker.png',
    `data:image/svg+xml;base64,${png}`,
    'data:image/png,not-base64',
    'data:text/html;base64,PHNjcmlwdD4=',
    'data:image/png;base64,***',
    'blob:https://example.com/1',
  ]) {
    assert.equal(fileFromDataAddress(address, 0), null, address);
  }
});

test('active and embedded content is dropped with everything in it', () => {
  for (const tag of ['script', 'style', 'iframe', 'frame', 'object', 'embed', 'svg', 'math', 'template', 'video', 'audio', 'textarea', 'button', 'link', 'meta', 'base']) {
    assert.ok(droppedElements.includes(tag), tag);
  }
});
