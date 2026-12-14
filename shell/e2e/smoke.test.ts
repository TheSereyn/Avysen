import assert from 'node:assert/strict';
import { execFileSync, spawn } from 'node:child_process';
import { existsSync, mkdtempSync, readFileSync, readdirSync, rmSync } from 'node:fs';
import { createRequire } from 'node:module';
import os from 'node:os';
import path from 'node:path';
import { after, test } from 'node:test';
import type { BrowserWindow } from 'electron';
import { _electron, type ElectronApplication, type JSHandle, type Page } from 'playwright-core';
import { hostExecutable } from '../src/hostExecutable.ts';

// Runs the built shell (npm run build) with the published host (npm run host), as a user would. With
// AVYSEN_APP_PATH set to an installed app's executable, runs that instead, to check a package.
// Electron needs a display: on Linux without a desktop session, run this under xvfb-run.

const shellFolder = path.join(import.meta.dirname, '..');
const installedApp = process.env['AVYSEN_APP_PATH'];
const appExecutable = installedApp ?? (createRequire(import.meta.url)('electron') as string);
const appArgs = installedApp ? [] : [shellFolder];

if (installedApp) {
  if (!existsSync(installedApp)) {
    throw new Error(`No app at ${installedApp}.`);
  }
} else {
  const executable = hostExecutable({ isPackaged: false, platform: process.platform, resourcesPath: '', appPath: shellFolder, env: process.env });
  if (!existsSync(executable)) {
    throw new Error(`No host at ${executable}. Run \`npm run host\` first.`);
  }
  if (!existsSync(path.join(shellFolder, 'dist', 'main.cjs'))) {
    throw new Error('The shell is not built. Run `npm run build` first.');
  }
}

const dataDirectory = mkdtempSync(path.join(os.tmpdir(), 'avysen-smoke-'));
after(() => rmSync(dataDirectory, { recursive: true, force: true, maxRetries: 20, retryDelay: 100 }));

const env: Record<string, string> = {};
for (const [name, value] of Object.entries(process.env)) {
  if (value !== undefined && name !== 'ASPNETCORE_ENVIRONMENT' && name !== 'DOTNET_ENVIRONMENT') {
    env[name] = value;
  }
}
env['Avysen__DataDirectory'] = dataDirectory;

test('starts with a splash, closes to the tray, comes back on a second launch and quits', { timeout: 180_000 }, async () => {
  const app = await _electron.launch({ executablePath: appExecutable, args: appArgs, cwd: shellFolder, env, timeout: 60_000 });
  const electronProcess = app.process();
  const exited = new Promise<number | null>((resolve) => electronProcess.once('exit', (code) => resolve(code)));
  let output = '';
  electronProcess.stdout?.on('data', (chunk: Buffer) => (output += chunk.toString()));

  try {
    // Start-up: the splash shows at once, then the page the host renders.
    const splash = await app.firstWindow();
    assert.match(splash.url(), /splash\.html$/);
    assert.equal(await app.evaluate(({ app: electronApp }) => electronApp.isPackaged), installedApp !== undefined);

    const page = await appPage(app);
    await page.locator('h1', { hasText: 'Today' }).waitFor({ timeout: 60_000 });
    const window = await app.browserWindow(page);
    await until(() => window.evaluate((w) => w.isVisible()), 'the app window to show');
    await until(async () => app.windows().every((w) => !w.url().endsWith('splash.html')), 'the splash to close');

    // The app frame: Ctrl+/ lists the keyboard shortcuts and Escape closes them.
    await untilInteractive(page);

    // The window has no title bar: the page draws its controls, and the shell offers only the decided members.
    assert.deepEqual(
      await page.evaluate(() => Object.keys((window as unknown as { avysen: object }).avysen).sort()),
      ['chooseBackup', 'chooseFolder', 'closeWindow', 'getWindowState', 'minimizeWindow', 'onWindowState', 'toggleMaximizeWindow'],
    );
    const controls = page.getByRole('group', { name: 'Window' });
    for (const name of ['Minimise', 'Maximise', 'Close']) {
      await controls.getByRole('button', { name }).waitFor();
      assert.equal(await controls.getByRole('button', { name }).getAttribute('title'), name);
    }
    assert.deepEqual(await page.evaluate(() => (window as unknown as { avysen: { getWindowState(): Promise<object> } }).avysen.getWindowState()), { maximized: false, focused: await window.evaluate((w) => w.isFocused()) });
    // The sidebar's top and a strip across the content move the window, at the widest and the smallest sizes.
    for (const size of [[1200, 800], [640, 480]] as const) {
      await window.evaluate((w, [width, height]) => w.setContentSize(width, height), size);
      await until(async () => (await page.evaluate(() => innerWidth)) === size[0], `the window to be ${size[0]} px wide`);
      for (const region of ['.brand', '.window-drag']) {
        assert.equal(await page.locator(region).evaluate((element) => getComputedStyle(element).getPropertyValue('-webkit-app-region')), 'drag', `${region} at ${size[0]} px`);
      }
      assert.deepEqual(await clickablesUnderDragRegions(page), [], `something clickable lies under a drag region at ${size[0]} px`);
      assert.deepEqual(await page.locator('.window-controls button').evaluateAll((buttons) => buttons.map((button) => getComputedStyle(button).getPropertyValue('-webkit-app-region'))), ['none', 'none', 'none']);
    }

    // The buttons reach the shell and its state reaches the page. With no window manager to maximise the window,
    // a stand-in plays its part: it maximises or restores when asked, and the shell reports it as it does for the real one.
    await window.evaluate((w) => {
      const stood = { maximized: false, minimized: 0 };
      Object.assign(globalThis, { standIn: stood });
      w.isMaximized = () => stood.maximized;
      w.maximize = () => {
        stood.maximized = true;
        w.emit('maximize');
      };
      w.unmaximize = () => {
        stood.maximized = false;
        w.emit('unmaximize');
      };
      w.minimize = () => void (stood.minimized += 1);
    });
    await controls.getByRole('button', { name: 'Maximise' }).click();
    await controls.getByRole('button', { name: 'Restore' }).waitFor();
    assert.equal(await controls.getAttribute('data-maximized'), 'true');
    assert.deepEqual(await page.evaluate(() => (window as unknown as { avysen: { getWindowState(): Promise<object> } }).avysen.getWindowState()), { maximized: true, focused: await window.evaluate((w) => w.isFocused()) });
    await controls.getByRole('button', { name: 'Restore' }).click();
    await controls.getByRole('button', { name: 'Maximise' }).waitFor();
    await window.evaluate((w) => {
      w.isFocused = () => false;
      w.emit('blur');
    });
    await page.locator('.window-controls[data-focused="false"]').waitFor();
    await controls.getByRole('button', { name: 'Minimise' }).click();
    await until(() => window.evaluate(() => (globalThis as unknown as { standIn: { minimized: number } }).standIn.minimized === 1), 'Minimise to reach the window');
    await window.evaluate((w) => {
      for (const name of ['isMaximized', 'maximize', 'unmaximize', 'minimize', 'isFocused'] as const) {
        delete (w as unknown as Record<string, unknown>)[name];
      }
      w.setContentSize(1200, 800);
    });
    // The window is resized by the system, which can take a moment, and what follows needs the wide layout.
    await until(async () => (await page.evaluate(() => innerWidth)) === 1200, 'the window to be 1200 px wide again');

    // The app's own font loads, and the licences of the font and icons come with it.
    assert.ok(await page.evaluate(async () => (await document.fonts.load('1rem "Atkinson Hyperlegible Next"')).length > 0), 'the font did not load');

    for (const [licence, text] of [['atkinson-hyperlegible-next', 'SIL OPEN FONT LICENSE'], ['lucide', 'ISC License']] as const) {
      const served = await page.evaluate(async (name) => (await fetch(`/_content/Avysen.UI/licences/${name}.txt`)).text(), licence);
      assert.ok(served.includes(text), `the ${licence} licence is missing`);
    }

    // New task in the sidebar opens the same dialog as Ctrl+N, and has focus again once it closes.
    await page.getByRole('button', { name: 'New task' }).click();
    await page.getByRole('dialog', { name: 'New task' }).getByLabel('Title').press('Escape');
    await until(() => page.getByRole('button', { name: 'New task' }).evaluate((button) => button === document.activeElement), 'New task to have focus again');

    // Areas: create one, give it a sub-area, and both show in the sidebar as a tree.
    await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Areas', exact: true }).click();
    await page.getByRole('textbox', { name: 'New area', exact: true }).fill('Home');
    await page.getByRole('button', { name: 'Create' }).click();
    const sidebar = page.getByRole('navigation', { name: 'Main' });
    await sidebar.getByRole('link', { name: 'Home' }).click();
    await page.locator('h1', { hasText: 'Home' }).waitFor();
    // An area's own menu, in its margin, makes the sub-area and sets the colour.
    const areaMargin = page.locator('.area-margin');
    await areaMargin.getByRole('button', { name: 'Actions for Home' }).click();
    await page.getByRole('menuitem', { name: 'New area inside' }).click();
    await page.getByRole('dialog', { name: 'New area' }).getByLabel('Name').fill('Garden');
    await page.getByRole('button', { name: 'Create' }).click();
    await sidebar.locator('.area-tree .area-tree').getByRole('link', { name: 'Garden' }).waitFor();

    // Choosing a colour for an area changes it in the sidebar too.
    for (const colour of ['blue', 'pink']) {
      await areaMargin.getByRole('button', { name: 'Actions for Home' }).click();
      await page.getByRole('menuitem', { name: 'Settings…' }).click();
      // The swatch is the radio itself, so it has a size, and it is chosen as a user does: by clicking it or its label.
      const dialog = page.getByRole('dialog', { name: 'Home settings' });
      const swatch = dialog.getByRole('radio', { name: colour });
      const box = await swatch.evaluate((element) => ({ ...element.getBoundingClientRect().toJSON(), innerWidth, devicePixelRatio }));
      assert.ok(box.width > 0 && box.height > 0, `the ${colour} swatch has no size: ${JSON.stringify(box)}`);
      await dialog.getByText(new RegExp(`^${colour}$`, 'i')).click();
      await until(() => swatch.isChecked(), `the ${colour} swatch to be chosen`);
      await page.getByRole('button', { name: 'Save' }).click();
      await sidebar.locator(`a:has(.area-colour-${colour})`, { hasText: 'Home' }).waitFor();
    }

    // Reloading on a page more than one level deep keeps its styles, and its links work.
    await page.reload();
    await page.locator('h1', { hasText: 'Home' }).waitFor();
    assert.notEqual(await page.evaluate(() => getComputedStyle(document.documentElement).getPropertyValue('--ground')), '', 'the styles did not load');
    await untilInteractive(page);
    await sidebar.getByRole('link', { name: 'Inbox' }).click();
    await page.locator('h1', { hasText: 'Inbox' }).waitFor();

    // Tasks: Ctrl+N creates one and opens it; saving logs the change; deleting offers undo.
    await page.keyboard.press('Control+KeyN');
    await page.getByRole('dialog', { name: 'New task' }).getByLabel('Title').fill('Mow the lawn');
    await page.keyboard.press('Enter');
    await page.locator('h1', { hasText: 'Mow the lawn' }).waitFor();
    await page.getByLabel('New subtask').fill('Trim the edges');
    await page.getByRole('button', { name: 'Add' }).click();
    await page.getByRole('checkbox', { name: 'Done: Trim the edges' }).waitFor();
    // Completing a task with an open subtask asks first, and keeping it open leaves its ring open.
    await sidebar.getByRole('link', { name: 'All tasks' }).click();
    // The task's own page has a ring of the same name.
    await page.locator('h1', { hasText: 'All tasks' }).waitFor();
    const lawnRing = page.getByRole('checkbox', { name: 'Done: Mow the lawn' });
    await lawnRing.click();
    await page.getByRole('button', { name: 'Keep the task open' }).click();
    await page.getByRole('button', { name: 'Keep the task open' }).waitFor({ state: 'detached' });
    assert.equal(await lawnRing.isChecked(), false, 'the ring is filled though the task is open');
    await page.getByRole('link', { name: 'Mow the lawn' }).click();
    await page.locator('h1', { hasText: 'Mow the lawn' }).waitFor();
    await page.getByLabel('Status').selectOption({ label: 'Done' });
    await page.getByRole('button', { name: 'Save' }).click();
    await page.getByRole('button', { name: 'Complete all' }).click();
    await page.getByText('Status: To do → Done').waitFor();
    assert.equal(await page.getByRole('checkbox', { name: 'Done: Trim the edges' }).isChecked(), true);
    await page.getByRole('button', { name: 'Delete' }).click();
    await page.locator('h1', { hasText: 'All tasks' }).waitFor();
    await page.getByRole('button', { name: 'Undo' }).click();
    await page.getByRole('link', { name: 'Mow the lawn' }).waitFor();


    // Today: a task due today shows there; rescheduling it to tomorrow can be undone; completing clears it.
    await page.getByRole('link', { name: 'Mow the lawn' }).click();
    await page.getByLabel('Status').selectOption({ label: 'To do' });
    await page.getByLabel('Due date').fill(localDate(new Date()));
    await page.getByRole('button', { name: 'Save' }).click();
    await page.getByText('Saved').waitFor();
    await sidebar.getByRole('link', { name: 'Today' }).click();
    await page.getByRole('link', { name: 'Mow the lawn' }).waitFor();
    await page.getByRole('button', { name: 'Reschedule Mow the lawn' }).click();
    await page.getByRole('group', { name: 'Reschedule Mow the lawn' }).getByRole('button', { name: 'Tomorrow' }).click();
    await page.getByRole('link', { name: 'Mow the lawn' }).waitFor({ state: 'detached' });
    await page.getByRole('button', { name: 'Undo' }).click();
    await page.getByRole('checkbox', { name: 'Done: Mow the lawn' }).click();
    await page.getByText('Nothing due today or overdue.').waitFor();

    // Inbox: a capture is processed into a task in an area, which shows the capture as its origin.
    await sidebar.getByRole('link', { name: 'Inbox' }).click();
    await page.getByLabel('Capture').fill('Ring the garage about the MOT');
    await page.getByRole('button', { name: 'Add to Inbox' }).click();
    await page.getByRole('button', { name: 'Make a task from Ring the garage about the MOT' }).click();
    const processing = page.getByRole('group', { name: 'Make a task from Ring the garage about the MOT' });
    await processing.getByLabel('Title').fill('Book the MOT');
    await processing.getByLabel('Area', { exact: true }).selectOption({ label: 'Home' });
    await processing.getByRole('button', { name: 'Create task' }).click();
    await page.getByText('Nothing to process. New captures land here.').waitFor();
    await page.getByRole('button', { name: 'Open' }).click();
    await page.locator('h1', { hasText: 'Book the MOT' }).waitFor();
    await page.locator('blockquote', { hasText: 'Ring the garage about the MOT' }).waitFor();

    // Pages: a web link opens in the system's browser, stood in for here, and the app's window stays where it is.
    await app.evaluate(({ shell }) => {
      const opened: string[] = [];
      Object.assign(globalThis, { openedAddresses: opened });
      shell.openExternal = async (address) => void opened.push(address);
    });
    const openedAddresses = () => app.evaluate(() => (globalThis as unknown as { openedAddresses: string[] }).openedAddresses);
    await sidebar.getByRole('link', { name: 'Pages' }).click();
    await page.getByRole('button', { name: 'New page', exact: true }).click();
    await page.waitForURL(/\/pages\/.+/);
    await page.getByLabel('Title', { exact: true }).fill('Links');
    await page.keyboard.press('Enter');
    await page.getByRole('treeitem', { name: 'Links', exact: true }).waitFor();
    await page.getByRole('textbox', { name: 'Content' }).click();
    await page.keyboard.type('[the site](https://example.com/garden)');
    await page.keyboard.press('Alt+Enter');
    await until(async () => (await openedAddresses()).length === 1, 'the link to open by the keyboard');
    const pageAddress = page.url();
    const windows = app.windows().length;
    await page.getByRole('link', { name: 'the site' }).click({ modifiers: ['Control'] });
    await until(async () => (await openedAddresses()).length === 2, 'the link to open by Ctrl+click');
    assert.deepEqual(await openedAddresses(), ['https://example.com/garden', 'https://example.com/garden']);
    assert.equal(page.url(), pageAddress);
    assert.equal(app.windows().length, windows);

    // Quick capture: the shortcut opens a small window on top, ready for typing. Enter saves to the
    // Inbox, which updates, and hides the window; Escape hides it without saving.
    const capture = await capturePage(app);
    const captureWindow = await app.browserWindow(capture);
    await capture.locator('#quick-capture').waitFor();
    assert.equal(await captureWindow.evaluate((w) => w.isVisible()), false);
    await sidebar.getByRole('link', { name: 'Inbox' }).click();
    await page.getByText('Nothing to process. New captures land here.').waitFor();
    const pressed = Date.now();
    await pressCaptureShortcut(window);
    await until(() => captureWindow.evaluate((w) => w.isVisible()), 'quick capture to open', 5_000);
    console.log(`Quick capture opened ${Date.now() - pressed} ms after the shortcut.`);
    assert.equal(await captureWindow.evaluate((w) => w.isAlwaysOnTop()), true);
    assert.equal(await capture.locator('#quick-capture').evaluate((field) => field === document.activeElement), true);
    await capture.keyboard.type('Buy a birthday card');
    await capture.keyboard.press('Enter');
    await until(async () => !(await captureWindow.evaluate((w) => w.isVisible())), 'quick capture to close');
    await page.getByText('Buy a birthday card').waitFor();

    await pressCaptureShortcut(window);
    await until(() => captureWindow.evaluate((w) => w.isVisible()), 'quick capture to open again', 5_000);
    assert.equal(await capture.locator('#quick-capture').inputValue(), '');
    await capture.keyboard.type('Never mind');
    await capture.keyboard.press('Escape');
    await until(async () => !(await captureWindow.evaluate((w) => w.isVisible())), 'quick capture to close without saving');
    assert.equal(await page.getByText('Never mind').count(), 0);

    // Losing focus, as after a click elsewhere, hides it without saving and keeps what was typed.
    await pressCaptureShortcut(window);
    await until(() => captureWindow.evaluate((w) => w.isVisible()), 'quick capture to open for a third time', 5_000);
    await until(() => captureWindow.evaluate((w) => w.isFocused()), 'quick capture to have focus', 5_000);
    await capture.keyboard.type('Half a thought');
    await window.evaluate((w) => w.focus());
    await until(async () => !(await captureWindow.evaluate((w) => w.isVisible())), 'quick capture to hide when it loses focus');
    assert.equal(await page.getByText('Half a thought').count(), 0);
    await pressCaptureShortcut(window);
    await until(() => captureWindow.evaluate((w) => w.isVisible()), 'quick capture to open with the text kept', 5_000);
    assert.equal(await capture.locator('#quick-capture').inputValue(), 'Half a thought');
    await capture.keyboard.press('Escape');
    await until(async () => !(await captureWindow.evaluate((w) => w.isVisible())), 'quick capture to close after losing focus');

    // Backups: the first daily backup is taken at start. Back up now in Settings writes another, and
    // copies it to a second folder chosen through the system's chooser, stood in for here.
    const backups = path.join(dataDirectory, 'backups');
    await until(async () => listFiles(backups).some((name) => name.endsWith('-daily.zip')), 'the first daily backup');
    const secondFolder = mkdtempSync(path.join(os.tmpdir(), 'avysen-smoke-second-'));
    await app.evaluate(({ dialog }, folder) => {
      dialog.showOpenDialog = (async () => ({ canceled: false, filePaths: [folder] })) as typeof dialog.showOpenDialog;
    }, secondFolder);
    await sidebar.getByRole('link', { name: 'Settings' }).click();
    await page.getByRole('button', { name: 'Choose folder…' }).click();
    await page.locator('#second-folder', { hasText: secondFolder }).waitFor();
    await page.getByRole('button', { name: 'Back up now' }).click();
    await page.getByRole('status').filter({ hasText: 'Backed up' }).waitFor();
    assert.equal(listFiles(backups).filter((name) => name.endsWith('-manual.zip')).length, 1);
    assert.equal(listFiles(secondFolder).filter((name) => name.endsWith('-manual.zip')).length, 1);
    await page.locator('.backup-list li').filter({ hasText: 'Backed up by you' }).waitFor();
    await page.getByRole('button', { name: 'Stop copying' }).click();
    await page.locator('#second-folder', { hasText: 'No second folder' }).waitFor();
    rmSync(secondFolder, { recursive: true, force: true });

    await sidebar.getByRole('link', { name: 'Today' }).click();
    await page.locator('h1', { hasText: 'Today' }).waitFor();

    // Close to the tray: the window hides, the app and host keep running, and the notice is recorded.
    await controls.getByRole('button', { name: 'Close' }).click();
    await until(async () => !(await window.evaluate((w) => w.isVisible())), 'the window to hide');
    assert.equal(electronProcess.exitCode, null, 'Avysen quit when its window was closed');
    assert.deepEqual(readJson(path.join(dataDirectory, 'shell', 'state.json')), { trayNoticeShown: true });
    await page.reload();
    await page.locator('h1', { hasText: 'Today' }).waitFor();

    // A second launch hands over to the running copy, which shows its window again.
    const second = spawn(appExecutable, appArgs, { cwd: shellFolder, env, stdio: 'ignore' });
    const secondExit = await new Promise<number | null>((resolve, reject) => {
      const timer = setTimeout(() => {
        second.kill();
        reject(new Error('The second launch kept running instead of handing over.'));
      }, 30_000);
      second.once('exit', (code) => {
        clearTimeout(timer);
        resolve(code);
      });
    });
    assert.equal(secondExit, 0);
    await until(() => window.evaluate((w) => w.isVisible()), 'the window to show again');

    // `avysen --capture` on a running copy opens quick capture.
    const captureLaunch = spawn(appExecutable, [...appArgs, '--capture'], { cwd: shellFolder, env, stdio: 'ignore' });
    assert.equal(await new Promise<number | null>((resolve) => captureLaunch.once('exit', resolve)), 0);
    const quickCapture = await app.browserWindow(await capturePage(app));
    await until(() => quickCapture.evaluate((w) => w.isVisible()), 'avysen --capture to open quick capture');
    await quickCapture.evaluate((w) => w.close());
    await until(async () => !(await quickCapture.evaluate((w) => w.isVisible())), 'quick capture to hide when closed');

    // Quit, as the tray's Quit does: the host stops cleanly, then the shell.
    await app.evaluate(({ app: electronApp }) => electronApp.quit());
    assert.equal(await exited, 0);
    assert.match(output, /The host stopped \(exit code 0\)\./, 'the shell exited without stopping the host first');
    assert.match(hostLog(), /Application is shutting down/);
  } finally {
    if (electronProcess.exitCode === null) {
      await app.close();
    }
  }
});

test('avysen --capture starts with quick capture open and the app in the tray', { timeout: 120_000 }, async () => {
  const app = await _electron.launch({ executablePath: appExecutable, args: [...appArgs, '--capture'], cwd: shellFolder, env, timeout: 60_000 });
  const electronProcess = app.process();
  try {
    const capture = await capturePage(app);
    const captureWindow = await app.browserWindow(capture);
    await until(() => captureWindow.evaluate((w) => w.isVisible()), 'quick capture to open', 60_000);
    const appWindow = await app.browserWindow(await appPage(app));
    assert.equal(await appWindow.evaluate((w) => w.isVisible()), false);

    await capture.locator('#quick-capture').fill('Started from a desktop shortcut');
    await capture.keyboard.press('Enter');
    await until(async () => !(await captureWindow.evaluate((w) => w.isVisible())), 'quick capture to close');
  } finally {
    if (electronProcess.exitCode === null) {
      await app.evaluate(({ app: electronApp }) => electronApp.quit());
      await new Promise((resolve) => electronProcess.once('exit', resolve));
    }
  }
});

test('restores a backup: the host restarts with the data as it was', { timeout: 180_000 }, async () => {
  const app = await _electron.launch({ executablePath: appExecutable, args: appArgs, cwd: shellFolder, env, timeout: 60_000 });
  const electronProcess = app.process();
  try {
    const page = await appPage(app);
    await page.locator('h1', { hasText: 'Today' }).waitFor({ timeout: 60_000 });
    await untilInteractive(page);
    const sidebar = page.getByRole('navigation', { name: 'Main' });

    // Back up, then add a capture the backup doesn't have.
    await sidebar.getByRole('link', { name: 'Settings' }).click();
    await page.locator('#backup-folder').waitFor();
    await page.getByRole('button', { name: 'Back up now' }).click();
    await page.getByRole('status').filter({ hasText: 'Backed up' }).waitFor();
    await sidebar.getByRole('link', { name: 'Inbox' }).click();
    await page.locator('h1', { hasText: 'Inbox' }).waitFor();
    await page.getByLabel('Capture', { exact: true }).fill('Added after the backup');
    await page.getByRole('button', { name: 'Add to Inbox' }).click();
    await page.getByText('Added after the backup').waitFor();

    // Restore the newest manual backup. The shell restarts the host, and a new app window loads.
    await sidebar.getByRole('link', { name: 'Settings' }).click();
    await page.locator('.backup-list li').filter({ hasText: 'Backed up by you' }).first().getByRole('button', { name: /^Restore the backup from/ }).click();
    const confirm = page.getByRole('group', { name: /^Restore the backup from/ });
    await confirm.getByText('Avysen restarts with the restored data.').waitFor();
    await confirm.getByRole('button', { name: 'Restore', exact: true }).click();
    await until(async () => page.isClosed(), 'the old app window to close');
    const restored = await appPage(app);
    try {
      await restored.locator('h1', { hasText: 'Today' }).waitFor({ timeout: 60_000 });
      await untilInteractive(restored);
      const restoredSidebar = restored.getByRole('navigation', { name: 'Main' });

      await restoredSidebar.getByRole('link', { name: 'Inbox' }).click();
      await restored.locator('h1', { hasText: 'Inbox' }).waitFor();
      // Captured by the previous test, before the backup.
      await restored.getByText('Started from a desktop shortcut').waitFor();
      assert.equal(await restored.getByText('Added after the backup').count(), 0);
      await restoredSidebar.getByRole('link', { name: 'Settings' }).click();
      await restored.locator('.backup-list li').filter({ hasText: 'Before a restore' }).waitFor();
      assert.match(hostLog(), /Restored the database from the backup chosen before restarting\./);
    } catch (error) {
      // What the restored window showed, and what the host logged, which hold only synthetic data.
      console.error(`The restored window at ${restored.url()} showed:\n${await restored.locator('body').innerText().catch(() => '(unreadable)')}`);
      console.error(`The host logged:\n${hostLog().split('\n').slice(-60).join('\n')}`);
      throw error;
    }
  } finally {
    if (electronProcess.exitCode === null) {
      await app.evaluate(({ app: electronApp }) => electronApp.quit());
      await new Promise((resolve) => electronProcess.once('exit', resolve));
    }
  }
});

// The sample data comes from a .NET tool, which the machines that check installed apps don't build.
test('reaches every task in a long list, without it jumping', { timeout: 300_000, skip: installedApp !== undefined }, async () => {
  const longData = mkdtempSync(path.join(os.tmpdir(), 'avysen-long-'));
  const tool = path.join(shellFolder, '..', 'tools', 'Avysen.SampleData');
  execFileSync('dotnet', ['run', '--project', tool, '--', '--data', longData, '--tasks', '2000'], { stdio: 'inherit' });

  const app = await _electron.launch({ executablePath: appExecutable, args: appArgs, cwd: shellFolder, env: { ...env, Avysen__DataDirectory: longData }, timeout: 60_000 });
  const electronProcess = app.process();
  try {
    const page = await appPage(app);
    await page.locator('h1', { hasText: 'Today' }).waitFor({ timeout: 60_000 });
    await untilInteractive(page);
    const window = await app.browserWindow(page);
    // The smallest window, where rows are most likely to differ.
    await window.evaluate((w) => w.setContentSize(640, 480));
    await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'All tasks' }).click();
    await page.locator('.task-row').first().waitFor();
    await page.waitForTimeout(1_000);

    const counts = await page.locator('.task-group .count').allInnerTexts();
    const total = counts.reduce((sum, count) => sum + Number(count), 0);
    assert.ok(total > 1_000, `only ${total} tasks to scroll through`);

    const step = 280;
    const seen = new Set<string>();
    let previous = await rowsInView(page);
    for (;;) {
      previous.rows.forEach((row) => seen.add(row.task));
      if (previous.atEnd) {
        break;
      }

      await page.evaluate((by) => scrollBy(0, by), step);
      await page.waitForTimeout(100);
      const current = await rowsInView(page);

      // What was in the lower half of the window has moved up by one step, and no further.
      const kept = previous.rows.filter((row) => row.top > step && row.bottom < 480);
      for (const row of current.atEnd ? [] : kept) {
        const now = current.rows.find((other) => other.task === row.task);
        assert.ok(now && Math.abs(row.top - step - now.top) <= 2, `the list jumped after ${seen.size} tasks`);
      }

      previous = current;
    }

    assert.equal(seen.size, total);
  } finally {
    if (electronProcess.exitCode === null) {
      await app.evaluate(({ app: electronApp }) => electronApp.quit());
      await new Promise((resolve) => electronProcess.once('exit', resolve));
    }
    rmSync(longData, { recursive: true, force: true, maxRetries: 20, retryDelay: 100 });
  }
});

test('fits every page in the window, in both themes', { timeout: 300_000 }, async () => {
  const pagesData = mkdtempSync(path.join(os.tmpdir(), 'avysen-pages-'));
  const app = await _electron.launch({ executablePath: appExecutable, args: appArgs, cwd: shellFolder, env: { ...env, Avysen__DataDirectory: pagesData }, timeout: 60_000 });
  const electronProcess = app.process();
  try {
    const page = await appPage(app);
    await page.locator('h1', { hasText: 'Today' }).waitFor({ timeout: 60_000 });
    await untilInteractive(page);
    const sidebar = page.getByRole('navigation', { name: 'Main' });
    const origin = new URL(page.url()).origin;

    // Long words, which are the likeliest to push a page wider than the window.
    const longWord = 'Reallylongwordthatcantbebroken'.repeat(3);
    await sidebar.getByRole('link', { name: 'Areas', exact: true }).click();
    await page.getByRole('textbox', { name: 'New area', exact: true }).fill(longWord);
    await page.getByRole('button', { name: 'Create' }).click();
    await sidebar.getByRole('link', { name: longWord }).click();
    await page.locator('h1', { hasText: longWord }).waitFor();
    const areaPath = new URL(page.url()).pathname;
    await sidebar.getByRole('link', { name: 'Inbox' }).click();
    await page.getByLabel('Capture', { exact: true }).fill(longWord);
    await page.getByRole('button', { name: 'Add to Inbox' }).click();
    await page.getByRole('button', { name: `Make a task from ${longWord}` }).waitFor();
    await page.keyboard.press('Control+KeyN');
    await page.getByRole('dialog', { name: 'New task' }).getByLabel('Title').fill(longWord);
    await page.keyboard.press('Enter');
    await page.waitForURL(/\/tasks\/.+/);
    const taskPath = new URL(page.url()).pathname;
    await page.getByLabel('Area', { exact: true }).selectOption({ label: longWord });
    await page.getByLabel('Due date').fill(localDate(new Date()));
    await page.getByRole('button', { name: 'Save' }).click();
    await page.getByText('Saved').waitFor();
    await page.goto(`${origin}/pages`);
    await untilInteractive(page);
    await page.getByRole('button', { name: 'New page', exact: true }).click();
    await page.waitForURL(/\/pages\/.+/);
    await page.getByLabel('Title', { exact: true }).fill(longWord);
    await page.keyboard.press('Enter');
    await page.getByRole('treeitem', { name: longWord, exact: true }).waitFor();
    const pagePath = new URL(page.url()).pathname;
    // A page is added to an area from the area, with Add pages.
    await page.goto(origin + areaPath);
    await untilInteractive(page);
    await page.getByRole('button', { name: `Add pages to ${longWord}` }).click();
    const addPages = page.getByRole('dialog', { name: `Add pages to ${longWord}` });
    await addPages.getByRole('treeitem', { name: longWord, exact: true }).click();
    await addPages.getByRole('button', { name: 'Done' }).click();
    // The area's margin lists the page once it is added, and the long title is one more thing that must fit.
    await page.locator('.area-margin').getByRole('treeitem', { name: longWord, exact: true }).waitFor();
    // The page's header links back to the area, with the long name in it.
    await page.goto(origin + pagePath);
    await page.locator('.page-header .summary').getByRole('link', { name: longWord }).waitFor();

    const paths = pageRoutes().map((route) => {
      const path = route
        .replace('/areas/{AreaId:guid}/pages/{Id:guid}', `${areaPath}/pages/${pagePath.split('/').pop()}`)
        .replace('/areas/{AreaId:guid}', areaPath)
        .replace('/tasks/{Id:guid}', taskPath)
        .replace('/pages/{Id:guid}', pagePath);
      assert.ok(!path.includes('{'), `this test doesn't know what to put in ${route}`);
      return path;
    });
    assert.ok(paths.length > 10, `only ${paths.length} pages found`);

    const window = await app.browserWindow(page);
    for (const theme of ['light', 'dark'] as const) {
      await page.emulateMedia({ colorScheme: theme });
      for (const [width, height] of [[1200, 800], [640, 480]] as const) {
        await window.evaluate((w, size) => w.setContentSize(size.width, size.height), { width, height });
        await until(() => page.evaluate((expected) => innerWidth === expected, width), `the window to be ${width} wide`);
        for (const path of paths) {
          await page.goto(origin + path);
          await page.locator(path === '/capture' ? '#quick-capture' : 'h1').first().waitFor();
          const where = `${path}, ${theme}, ${width} × ${height}`;
          assert.equal(await page.evaluate(() => matchMedia('(prefers-color-scheme: dark)').matches), theme === 'dark', where);
          assert.deepEqual(await tooWide(page), [], where);
        }

        await page.goto(`${origin}/today`);
        await untilInteractive(page);
        await page.keyboard.press('Control+KeyN');
        await page.getByRole('dialog', { name: 'New task' }).waitFor();
        assert.deepEqual(await tooWide(page), [], `New task, ${theme}, ${width} × ${height}`);
      }
    }
  } finally {
    if (electronProcess.exitCode === null) {
      await app.evaluate(({ app: electronApp }) => electronApp.quit());
      await new Promise((resolve) => electronProcess.once('exit', resolve));
    }
    rmSync(pagesData, { recursive: true, force: true, maxRetries: 20, retryDelay: 100 });
  }
});

/** The routes of the app's pages, read from their source so that a new page is checked too. */
function pageRoutes(): string[] {
  const source = path.join(shellFolder, '..', 'src', 'Avysen.UI');
  return readdirSync(source, { recursive: true, encoding: 'utf8' })
    .filter((file) => file.endsWith('.razor'))
    .flatMap((file) => [...readFileSync(path.join(source, file), 'utf8').matchAll(/^@page "(.+)"/gm)].map((match) => match[1]!));
}

/** What makes the page scroll sideways, and any control that reaches past the window's edge. */
async function tooWide(page: Page): Promise<string[]> {
  return page.evaluate(() => {
    const name = (element: Element) => `<${element.localName} class="${element.className}">`;
    const scrolls = [...document.querySelectorAll('*')].filter(
      (element) =>
        element.scrollWidth > element.clientWidth &&
        (element === document.scrollingElement || (!element.matches('input, textarea') && ['auto', 'scroll'].includes(getComputedStyle(element).overflowX))),
    );
    const cutOff = [...document.querySelectorAll('button, input, select, textarea')].filter((element) => element.getBoundingClientRect().right > innerWidth);
    return [...scrolls.map((element) => `${name(element)} scrolls sideways`), ...cutOff.map((element) => `${name(element)} is cut off`)];
  });
}

/** The tasks in view and where they are, and whether the page is scrolled to its end. */
async function rowsInView(page: Page) {
  return page.evaluate(() => ({
    atEnd: innerHeight + scrollY >= document.documentElement.scrollHeight - 1,
    rows: [...document.querySelectorAll('.task-row')]
      .map((row) => ({ task: row.querySelector('a')!.getAttribute('href')!, top: row.getBoundingClientRect().top, bottom: row.getBoundingClientRect().bottom }))
      .filter((row) => row.bottom > 0 && row.top < innerHeight),
  }));
}

/**
 * Waits until the page is interactive, using Ctrl+/, which lists the keyboard shortcuts, and Escape,
 * which closes them. Keys and clicks before then go unhandled, so press until the list shows. Pressing again
 * would hide it, so each press is given time to work. Escape reaches the list once it has focus.
 */
/** What can be clicked, focused or selected by pointer that lies under a drag region, which would take its clicks. */
async function clickablesUnderDragRegions(page: Page): Promise<string[]> {
  return page.evaluate(() => {
    const regions = [...document.querySelectorAll('.drag-region')].map((region) => region.getBoundingClientRect());
    const clickable = 'a[href], button, input, select, textarea, summary, [tabindex]:not([tabindex="-1"]), [contenteditable="true"]';
    return [...document.querySelectorAll(clickable)]
      .filter((element) => !element.closest('.drag-region') && getComputedStyle(element).visibility === 'visible')
      .filter((element) => {
        const box = element.getBoundingClientRect();
        return box.width > 0 && box.height > 0 && regions.some((region) => box.left < region.right && box.right > region.left && box.top < region.bottom && box.bottom > region.top);
      })
      .map((element) => `${element.tagName.toLowerCase()}.${element.className} ${element.getAttribute('aria-label') ?? element.textContent?.trim().slice(0, 30) ?? ''}`);
  });
}

async function untilInteractive(page: Page): Promise<void> {
  const shortcuts = page.getByRole('dialog', { name: 'Keyboard shortcuts' });
  await until(async () => {
    await page.keyboard.press('Control+Slash');
    return shortcuts.waitFor({ timeout: 2_000 }).then(() => true, () => false);
  }, 'Ctrl+/ to show the keyboard shortcuts');
  await until(() => shortcuts.evaluate((dialog) => dialog === document.activeElement), 'the keyboard shortcuts to have focus');
  await page.keyboard.press('Escape');
  await shortcuts.waitFor({ state: 'detached' });
  // Focus goes back to the app a moment later, and keys pressed before then are lost.
  await until(() => page.evaluate(() => document.activeElement?.classList.contains('app') === true), 'the app to have focus again');
}

/** The window showing the host's page, once the launch redirect has landed on it. */
async function appPage(app: ElectronApplication): Promise<Page> {
  let found: Page | undefined;
  await until(async () => {
    found = app.windows().find((w) => w.url().startsWith('http://127.0.0.1:') && !isCapturePage(w));
    return found !== undefined;
  }, 'the app window');
  return found!;
}

/**
 * Presses Ctrl+Alt+Space in the app window as the keyboard would, through Electron's input path.
 * Playwright's own key presses bypass the shell's handling of keys, so they can't stand in for it.
 */
async function pressCaptureShortcut(window: JSHandle<BrowserWindow>): Promise<void> {
  await window.evaluate((w) => {
    w.webContents.sendInputEvent({ type: 'keyDown', keyCode: 'Space', modifiers: ['control', 'alt'] });
    w.webContents.sendInputEvent({ type: 'keyUp', keyCode: 'Space', modifiers: ['control', 'alt'] });
  });
}

/** The quick capture window's page, which the shell loads hidden once the app has started. */
async function capturePage(app: ElectronApplication): Promise<Page> {
  let found: Page | undefined;
  await until(async () => {
    found = app.windows().find(isCapturePage);
    return found !== undefined;
  }, 'the quick capture window');
  return found!;
}

function isCapturePage(page: Page): boolean {
  return new URL(page.url()).pathname === '/capture';
}

async function until(condition: () => Promise<boolean>, what: string, timeoutMs = 30_000): Promise<void> {
  const deadline = Date.now() + timeoutMs;
  while (!(await condition())) {
    if (Date.now() > deadline) {
      throw new Error(`Timed out waiting for ${what}.`);
    }
    await new Promise((resolve) => setTimeout(resolve, 100));
  }
}

/** A date as YYYY-MM-DD in the local zone, the value a date field takes. */
function localDate(date: Date): string {
  const pad = (value: number) => String(value).padStart(2, '0');
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
}

function readJson(file: string): unknown {
  return JSON.parse(readFileSync(file, 'utf8'));
}

function hostLog(): string {
  const logs = path.join(dataDirectory, 'logs');
  return readdirSync(logs)
    .map((name) => readFileSync(path.join(logs, name), 'utf8'))
    .join('');
}

/** The names of the files in a folder, or none if it doesn't exist yet. */
function listFiles(folder: string): string[] {
  return existsSync(folder) ? readdirSync(folder) : [];
}
