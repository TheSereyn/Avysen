import assert from 'node:assert/strict';
import { test } from 'node:test';
import { displayAccelerator, matchesAccelerator, wantsCapture, type KeyInput } from './quickCapture.ts';

const press = (code: string, modifiers: Partial<KeyInput> = {}): KeyInput => ({
  type: 'keyDown',
  code,
  control: false,
  alt: false,
  shift: false,
  meta: false,
  ...modifiers,
});

test('the capture flag can be anywhere in the arguments', () => {
  assert.equal(wantsCapture(['/opt/avysen/avysen', '--capture']), true);
  assert.equal(wantsCapture(['electron', '/shell', '--capture', '--other']), true);
  assert.equal(wantsCapture(['/opt/avysen/avysen']), false);
  assert.equal(wantsCapture(['/opt/avysen/avysen', '--capture-now']), false);
});

test('matches the shortcut by key position and exact modifiers', () => {
  assert.equal(matchesAccelerator(press('Space', { control: true, alt: true }), 'Control+Alt+Space'), true);
  assert.equal(matchesAccelerator(press('KeyK', { control: true, shift: true }), 'Control+Shift+K'), true);
  assert.equal(matchesAccelerator(press('Digit5', { meta: true }), 'Super+5'), true);
  assert.equal(matchesAccelerator(press('F12', { alt: true }), 'Alt+F12'), true);
});

test('does not match other keys, extra or missing modifiers, or key releases', () => {
  assert.equal(matchesAccelerator(press('Space', { control: true }), 'Control+Alt+Space'), false);
  assert.equal(matchesAccelerator(press('Space', { control: true, alt: true, shift: true }), 'Control+Alt+Space'), false);
  assert.equal(matchesAccelerator(press('Enter', { control: true, alt: true }), 'Control+Alt+Space'), false);
  assert.equal(matchesAccelerator({ ...press('Space', { control: true, alt: true }), type: 'keyUp' }, 'Control+Alt+Space'), false);
  assert.equal(matchesAccelerator(press('F25', { alt: true }), 'Alt+F25'), false);
});

test('shows Control as Ctrl', () => {
  assert.equal(displayAccelerator('Control+Alt+Space'), 'Ctrl+Alt+Space');
  assert.equal(displayAccelerator('Super+K'), 'Super+K');
});
