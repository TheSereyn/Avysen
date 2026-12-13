import assert from 'node:assert/strict';
import { test } from 'node:test';
import {
  appWindowState,
  closeAppWindow,
  minimizeAppWindow,
  stateEvents,
  toWindowState,
  toggleMaximizeAppWindow,
  trackWindowState,
  type TrackedWindow,
  type WindowState,
} from './windowControls.ts';

type Sent = { channel: string; state: WindowState };

/** A stand-in for the app window that records what is done to it and what it sends. */
function fakeWindow(initial: { maximized?: boolean; focused?: boolean } = {}) {
  const calls: string[] = [];
  const sent: Sent[] = [];
  const listeners = new Map<string, () => void>();
  const flags = { maximized: initial.maximized ?? false, focused: initial.focused ?? false, destroyed: false, contentsDestroyed: false };
  const window: TrackedWindow = {
    webContents: {
      send: (channel: string, state: WindowState) => void sent.push({ channel, state }),
      isDestroyed: () => flags.contentsDestroyed,
    },
    isDestroyed: () => flags.destroyed,
    isMaximized: () => flags.maximized,
    isFocused: () => flags.focused,
    minimize: () => void calls.push('minimize'),
    maximize: () => {
      calls.push('maximize');
      flags.maximized = true;
    },
    unmaximize: () => {
      calls.push('unmaximize');
      flags.maximized = false;
    },
    close: () => void calls.push('close'),
    on: (event, listener) => void listeners.set(event, listener),
  };
  return { window, calls, sent, flags, emit: (event: string) => listeners.get(event)?.(), listening: () => [...listeners.keys()] };
}

const stranger = {};

test('only the app window\'s own contents may minimise, maximise, restore or close it', () => {
  const { window, calls } = fakeWindow();

  for (const command of [minimizeAppWindow, toggleMaximizeAppWindow, closeAppWindow]) {
    command(stranger, window);
    command(undefined, window);
    command(window.webContents, undefined);
  }

  assert.deepEqual(calls, []);
});

test('a window that has gone is not acted on', () => {
  const { window, calls, flags } = fakeWindow();
  flags.destroyed = true;

  minimizeAppWindow(window.webContents, window);
  toggleMaximizeAppWindow(window.webContents, window);
  closeAppWindow(window.webContents, window);

  assert.deepEqual(calls, []);
});

test('minimise minimises, and close closes, which the shell turns into hiding to the tray', () => {
  const { window, calls } = fakeWindow();

  minimizeAppWindow(window.webContents, window);
  closeAppWindow(window.webContents, window);

  assert.deepEqual(calls, ['minimize', 'close']);
});

test('the maximise button maximises, and restores when the window is maximised', () => {
  const { window, calls } = fakeWindow();

  toggleMaximizeAppWindow(window.webContents, window);
  toggleMaximizeAppWindow(window.webContents, window);
  toggleMaximizeAppWindow(window.webContents, window);

  assert.deepEqual(calls, ['maximize', 'unmaximize', 'maximize']);
});

test('the state is the window\'s own for the app window, and unknown for anything else', () => {
  const { window } = fakeWindow({ maximized: true, focused: true });

  assert.deepEqual(appWindowState(window.webContents, window), { maximized: true, focused: true });
  assert.deepEqual(appWindowState(stranger, window), { maximized: false, focused: false });
  assert.deepEqual(appWindowState(window.webContents, undefined), { maximized: false, focused: false });
});

test('the state holds the two flags and nothing else', () => {
  const { window } = fakeWindow({ maximized: true });

  assert.deepEqual(Object.keys(appWindowState(window.webContents, window)).sort(), ['focused', 'maximized']);
});

test('the page is told after maximize, unmaximize, focus and blur, and after nothing else', () => {
  const { window, sent, listening } = fakeWindow();

  trackWindowState(window, 'avysen:window-state');

  assert.deepEqual(listening().sort(), [...stateEvents].sort());
  assert.deepEqual(sent, []);
});

test('each message carries the state as it is after the event', () => {
  const { window, sent, flags, emit } = fakeWindow();
  trackWindowState(window, 'avysen:window-state');

  flags.focused = true;
  emit('focus');
  flags.maximized = true;
  emit('maximize');
  flags.maximized = false;
  emit('unmaximize');
  flags.focused = false;
  emit('blur');

  assert.deepEqual(sent, [
    { channel: 'avysen:window-state', state: { maximized: false, focused: true } },
    { channel: 'avysen:window-state', state: { maximized: true, focused: true } },
    { channel: 'avysen:window-state', state: { maximized: false, focused: true } },
    { channel: 'avysen:window-state', state: { maximized: false, focused: false } },
  ]);
});

test('nothing is sent once the window or its page has gone', () => {
  const { window, sent, flags, emit } = fakeWindow();
  trackWindowState(window, 'avysen:window-state');

  flags.contentsDestroyed = true;
  emit('blur');
  flags.contentsDestroyed = false;
  flags.destroyed = true;
  emit('focus');

  assert.deepEqual(sent, []);
});

test('a message turns a flag on only if it is exactly true', () => {
  assert.deepEqual(toWindowState({ maximized: true, focused: true }), { maximized: true, focused: true });
  assert.deepEqual(toWindowState({ maximized: 'true', focused: 1 }), { maximized: false, focused: false });
  assert.deepEqual(toWindowState({ maximized: true }), { maximized: true, focused: false });
  assert.deepEqual(toWindowState({ maximized: true, focused: true, x: 10, title: 'Secret' }), { maximized: true, focused: true });
  for (const malformed of [undefined, null, 'maximized', 7, []]) {
    assert.deepEqual(toWindowState(malformed), { maximized: false, focused: false });
  }
});
