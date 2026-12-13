// The Electron main process: splash, host start-up, the app, error and quick capture windows, and the tray.
// It holds no application logic; everything else is the host's.
import { randomBytes } from 'node:crypto';
import { existsSync, mkdirSync } from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { BrowserWindow, Menu, Notification, Tray, app, dialog, globalShortcut, ipcMain, nativeImage, nativeTheme, session, shell, type WebPreferences } from 'electron';
import { channels } from './channels.ts';
import { folderChooserTitle } from './choosers.ts';
import { logsDirectory, resolveDataDirectory } from './dataDirectory.ts';
import { hostExecutable } from './hostExecutable.ts';
import { HostProcess, describeExit } from './hostProcess.ts';
import { appOrigin, isAppUrl, isExternalWebUrl, launchUrl } from './navigation.ts';
import { displayAccelerator, matchesAccelerator, wantsCapture } from './quickCapture.ts';
import { readShellState, shellStateFileName, writeShellState } from './shellState.ts';
import { appWindowState, closeAppWindow, minimizeAppWindow, toggleMaximizeAppWindow, trackWindowState } from './windowControls.ts';

const pages = __dirname;

/** Every window: sandboxed renderer, context isolation on, Node integration off. */
const locked: WebPreferences = {
  sandbox: true,
  contextIsolation: true,
  nodeIntegration: false,
  nodeIntegrationInSubFrames: false,
  webviewTag: false,
};

const dataDirectory = resolveDataDirectory({ platform: process.platform, env: process.env, home: os.homedir() });

// Electron's own files (its browser profile and the shell's state) go in the data directory too. The
// single-instance lock is held on this folder, so one copy of Avysen runs per data directory.
const shellDirectory = path.join(dataDirectory, 'shell');
const shellStateFile = path.join(shellDirectory, shellStateFileName);

let host: HostProcess | undefined;
let currentOrigin: string | undefined;
let splashWindow: BrowserWindow | undefined;
let appWindow: BrowserWindow | undefined;
let errorWindow: BrowserWindow | undefined;
/** Quick capture: created hidden once the app has loaded, and shown and hidden from then on. */
let captureWindow: BrowserWindow | undefined;
/** Whether the capture page is interactive, so the window can show at once and keep what is typed. */
let captureReady = false;
/** Quick capture was asked for before its window was ready; it shows as soon as it is. */
let capturePending = wantsCapture(process.argv);
/** Started by `avysen --capture`: the first start opens quick capture and leaves the app window in the tray. */
let startingForCapture = capturePending;
/** The quick capture shortcut the host last sent, as an Electron accelerator. */
let captureAccelerator: string | undefined;
/** Shortcuts already reported as unavailable, so the notice shows once each. */
const unavailableShortcuts = new Set<string>();
/** The window that Open Avysen, a click on the tray icon or a second launch brings back. */
let currentWindow: BrowserWindow | undefined;
let tray: Tray | undefined;
/** Set once the user quits: windows may then close for real, and the host is being stopped. */
let quitting = false;
let hostStopped = false;

app.setName('Avysen');
if (process.platform === 'win32') {
  // As the installer's shortcuts carry it, so Windows groups the windows and notices under Avysen.
  app.setAppUserModelId('com.thesereyn.Avysen');
}
app.setPath('userData', shellDirectory);
if (process.platform === 'linux') {
  // On Wayland, shortcuts that work across the desktop go through its GlobalShortcuts portal.
  app.commandLine.appendSwitch('enable-features', 'GlobalShortcutsPortal');
}

if (app.requestSingleInstanceLock()) {
  // A second launch hands over to this copy and exits: it opens quick capture if asked, and
  // otherwise shows what this copy is showing.
  app.on('second-instance', (_event, argv) => (wantsCapture(argv) ? openCapture() : showCurrentWindow()));

  app.whenReady().then(() => {
    lockDown();
    ipcMain.on(channels.restart, (event) => {
      if (event.sender === errorWindow?.webContents) {
        void start();
      }
    });
    ipcMain.on(channels.openLogs, (event) => {
      if (event.sender === errorWindow?.webContents) {
        void openLogs();
      }
    });
    ipcMain.on(channels.closeCapture, (event) => {
      if (event.sender === captureWindow?.webContents) {
        captureWindow.hide();
      }
    });
    // The page says so once Blazor has made it interactive; showing it any earlier, a typed Enter
    // would do nothing.
    ipcMain.on(channels.captureReady, (event) => {
      if (event.sender === captureWindow?.webContents) {
        captureReady = true;
        if (capturePending) {
          openCapture();
        }
      }
    });
    // The system's choosers: for the second backup folder or an export's folder, and a backup to restore.
    ipcMain.handle(channels.chooseFolder, (event, purpose: unknown) =>
      choose(event.sender, { title: folderChooserTitle(purpose), properties: ['openDirectory', 'createDirectory'] }),
    );
    ipcMain.handle(channels.chooseBackup, (event) =>
      choose(event.sender, {
        title: 'Choose a backup to restore',
        defaultPath: path.join(dataDirectory, 'backups'),
        filters: [{ name: 'Avysen backups', extensions: ['zip'] }],
        properties: ['openFile'],
      }),
    );
    // The app window's own controls, which its page draws. Only the app window's contents may use them.
    ipcMain.on(channels.windowMinimize, (event) => minimizeAppWindow(event.sender, appWindow));
    ipcMain.on(channels.windowToggleMaximize, (event) => toggleMaximizeAppWindow(event.sender, appWindow));
    ipcMain.on(channels.windowClose, (event) => closeAppWindow(event.sender, appWindow));
    ipcMain.handle(channels.windowGetState, (event) => appWindowState(event.sender, appWindow));
    nativeTheme.on('updated', () => BrowserWindow.getAllWindows().forEach((window) => window.setBackgroundColor(ground())));
    tray = createTray();
    void start();
  });
} else {
  app.quit();
}

// Closing a window only hides it, and Avysen keeps running in the tray until the user quits.
// Listening here stops Electron's default of quitting when the last window goes.
app.on('window-all-closed', () => {});

app.on('before-quit', (event) => {
  quitting = true;
  if (hostStopped || host === undefined) {
    return;
  }

  // Stop the host cleanly first, then quit for real. The windows go first, so the pages' connections
  // to the host are closed and nothing holds up its shutdown.
  event.preventDefault();
  for (const window of BrowserWindow.getAllWindows()) {
    window.destroy();
  }
  void host
    .quit()
    .then((exit) => console.log(`The host stopped (${describeExit(exit)}).`))
    .finally(() => {
      hostStopped = true;
      app.quit();
    });
});

app.on('will-quit', () => {
  globalShortcut.unregisterAll();
  tray?.destroy();
});

/** Shows the splash at once, starts the host, and swaps the splash for the app once it has rendered. */
async function start(): Promise<void> {
  splashWindow = createSplashWindow();
  closeWindow(errorWindow);
  closeWindow(appWindow);
  closeCaptureWindow();
  errorWindow = undefined;
  appWindow = undefined;
  if (host !== undefined && !host.quitting) {
    await host.quit();
  }

  if (quitting) {
    return;
  }

  const executable = hostExecutable({
    isPackaged: app.isPackaged,
    platform: process.platform,
    resourcesPath: process.resourcesPath,
    appPath: app.getAppPath(),
    env: process.env,
  });
  if (!app.isPackaged && !existsSync(executable)) {
    console.error(`No host at ${executable}. Run \`npm run host\` in shell/ where .NET is installed, such as the Dev Container.`);
  }

  const launchSecret = randomBytes(32).toString('base64url');
  const started = HostProcess.start({
    executable,
    dataDirectory,
    launchSecret,
    env: process.env,
    onMessage: (message) => {
      if (host !== started) {
        return;
      }
      if (message.type === 'captureShortcut') {
        useCaptureShortcut(message.accelerator);
      } else if (message.type === 'notify') {
        notify(message.title, message.body);
      } else if (message.type === 'restart') {
        // To finish a restore: the host swaps the restored data in as it starts.
        console.log('The host asked to be restarted.');
        void start();
      }
    },
  });
  host = started;

  void started.exited.then((exit) => {
    if (host === started && !started.quitting) {
      console.error(`The host stopped unexpectedly (${describeExit(exit)}).`);
      showError();
    }
  });

  let port: number;
  try {
    port = await started.ready;
  } catch (error) {
    console.error(error instanceof Error ? error.message : error);
    if (host === started && !started.quitting) {
      await started.quit();
      showError();
    }
    return;
  }

  if (quitting) {
    return;
  }

  currentOrigin = appOrigin(port);
  const window = createAppWindow();
  appWindow = window;

  // ready-to-show follows the first paint of the page the launch redirect lands on.
  window.once('ready-to-show', () => {
    currentWindow = window;
    if (startingForCapture) {
      // Started for quick capture: the app stays in the tray until opened.
      startingForCapture = false;
    } else {
      window.show();
    }
    closeWindow(splashWindow);
    splashWindow = undefined;
    // The launch has signed the session in, so the capture page can load now.
    createCaptureWindow();
  });

  try {
    await window.loadURL(launchUrl(port, launchSecret));
  } catch (error) {
    console.error(`Could not load the app: ${error instanceof Error ? error.message : error}`);
    if (host === started && !started.quitting) {
      await started.quit();
      showError();
    }
  }
}

/** The background every page has, DESIGN.md's --ground, for a window to show until its page is drawn. */
function ground(): string {
  return nativeTheme.shouldUseDarkColors ? '#111a17' : '#ffffff';
}

function createSplashWindow(): BrowserWindow {
  const window = new BrowserWindow({
    width: 360,
    height: 220,
    frame: false,
    resizable: false,
    center: true,
    title: 'Avysen',
    backgroundColor: ground(),
    webPreferences: locked,
  });
  currentWindow = window;
  void window.loadFile(path.join(pages, 'splash.html'));
  return window;
}

function createAppWindow(): BrowserWindow {
  const window = new BrowserWindow({
    width: 1200,
    height: 800,
    minWidth: 640,
    minHeight: 480,
    // No system title bar: the page draws the controls and the regions that move the window (decision 0025).
    // thickFrame, hasShadow and roundedCorners stay at their defaults, and the window isn't transparent.
    frame: false,
    show: false,
    title: 'Avysen',
    backgroundColor: ground(),
    webPreferences: { ...locked, preload: path.join(__dirname, 'appPreload.cjs') },
  });
  hideOnClose(window);
  trackWindowState(window, channels.windowState);
  // The quick capture shortcut also works inside the app, even where it can't be registered globally.
  window.webContents.on('before-input-event', (event, input) => {
    if (captureAccelerator !== undefined && matchesAccelerator(input, captureAccelerator)) {
      event.preventDefault();
      openCapture();
    }
  });
  return window;
}

/**
 * A small window on top of everything with one field, kept loaded and hidden so it opens at once.
 * Its page says when it's ready, saves to the Inbox and asks to be hidden again; closing it also
 * only hides it. It hides when it loses focus too, such as after a click elsewhere, keeping what
 * was typed for next time.
 */
function createCaptureWindow(): void {
  if (currentOrigin === undefined) {
    return;
  }

  const window = new BrowserWindow({
    width: 560,
    height: 120,
    show: false,
    frame: false,
    resizable: false,
    minimizable: false,
    maximizable: false,
    fullscreenable: false,
    alwaysOnTop: true,
    skipTaskbar: true,
    center: true,
    title: 'Quick capture',
    backgroundColor: ground(),
    webPreferences: { ...locked, preload: path.join(__dirname, 'capturePreload.cjs') },
  });
  captureWindow = window;
  captureReady = false;
  window.on('close', (event) => {
    if (!quitting) {
      event.preventDefault();
      window.hide();
    }
  });
  // Hiding leaves the page as it is: the text stays, and a save already under way finishes.
  window.on('blur', () => {
    if (!quitting && window.isVisible()) {
      window.hide();
    }
  });
  window.loadURL(`${currentOrigin}/capture`).catch((error: unknown) => {
    console.error(`Could not load quick capture: ${error instanceof Error ? error.message : error}`);
  });
}

/** Shows quick capture ready for typing, or as soon as it can be. Without a host, shows the error window. */
function openCapture(): void {
  const window = captureWindow;
  if (window === undefined || window.isDestroyed() || !captureReady) {
    if (errorWindow !== undefined && currentWindow === errorWindow) {
      showCurrentWindow();
    } else {
      capturePending = true;
    }
    return;
  }

  capturePending = false;
  window.show();
  window.focus();
  window.webContents.focus();
}

function closeCaptureWindow(): void {
  closeWindow(captureWindow);
  captureWindow = undefined;
  captureReady = false;
}

/** Registers the quick capture shortcut across the desktop, replacing the one before. */
function useCaptureShortcut(accelerator: string): void {
  if (captureAccelerator !== undefined) {
    globalShortcut.unregister(captureAccelerator);
  }
  captureAccelerator = accelerator;

  let registered = false;
  try {
    registered = globalShortcut.register(accelerator, () => openCapture());
  } catch (error) {
    console.error(`Could not register ${accelerator}: ${error instanceof Error ? error.message : error}`);
  }

  if (!registered && !unavailableShortcuts.has(accelerator)) {
    unavailableShortcuts.add(accelerator);
    console.error(`The quick capture shortcut ${accelerator} could not be registered.`);
    notify(
      'Quick capture shortcut unavailable',
      `${displayAccelerator(accelerator)} is in use by another app or can't be used here, so it only works inside Avysen. ` +
        'Choose another in Settings, or set up a desktop shortcut that runs avysen --capture.',
    );
  }
}

/** Replaces whatever is showing with the error window, which offers Restart and Open logs. */
function showError(): void {
  currentOrigin = undefined;
  if (errorWindow === undefined || errorWindow.isDestroyed()) {
    errorWindow = new BrowserWindow({
      width: 480,
      height: 260,
      resizable: false,
      center: true,
      title: 'Avysen stopped',
      backgroundColor: ground(),
      webPreferences: { ...locked, preload: path.join(__dirname, 'preload.cjs') },
    });
    hideOnClose(errorWindow);
    void errorWindow.loadFile(path.join(pages, 'error.html'));
  }

  currentWindow = errorWindow;

  closeWindow(splashWindow);
  closeWindow(appWindow);
  closeCaptureWindow();
  splashWindow = undefined;
  appWindow = undefined;
}

/** The tray icon, with Open Avysen, Quick capture, Back up now and Quit. It stays for as long as Avysen runs, whatever the host does. */
function createTray(): Tray {
  const icon = new Tray(nativeImage.createFromPath(path.join(pages, 'tray.png')));
  icon.setToolTip('Avysen');
  icon.setContextMenu(
    Menu.buildFromTemplate([
      { label: 'Open Avysen', click: () => showCurrentWindow() },
      { label: 'Quick capture', click: () => openCapture() },
      { label: 'Back up now', click: () => backUpNow() },
      { type: 'separator' },
      { label: 'Quit', click: () => app.quit() },
    ]),
  );
  icon.on('click', () => showCurrentWindow());
  return icon;
}

/** Opens a system chooser for the app window, and only for it. Resolves to the chosen path, or null. */
async function choose(sender: Electron.WebContents, options: Electron.OpenDialogOptions): Promise<string | null> {
  const window = appWindow;
  if (window === undefined || sender !== window.webContents) {
    return null;
  }
  const chosen = await dialog.showOpenDialog(window, options);
  return chosen.canceled ? null : (chosen.filePaths[0] ?? null);
}

/** Asks the host for a backup; it says how it went in a notification. Without a host, shows why. */
function backUpNow(): void {
  if (currentOrigin === undefined || host === undefined || !host.send({ type: 'backUpNow' })) {
    showCurrentWindow();
  }
}

function showCurrentWindow(): void {
  const window = currentWindow;
  if (window === undefined || window.isDestroyed()) {
    return;
  }

  if (window.isMinimized()) {
    window.restore();
  }
  window.show();
  window.focus();
}

/** Closing the window hides it instead, unless the user is quitting. */
function hideOnClose(window: BrowserWindow): void {
  window.on('close', (event) => {
    if (quitting) {
      return;
    }

    event.preventDefault();
    window.hide();
    showTrayNoticeOnce();
  });
}

/** The first time a window is closed, explains that Avysen is still running in the tray. */
function showTrayNoticeOnce(): void {
  if (readShellState(shellStateFile).trayNoticeShown) {
    return;
  }

  try {
    writeShellState(shellStateFile, { trayNoticeShown: true });
  } catch (error) {
    console.error(`Could not save the shell's state: ${error instanceof Error ? error.message : error}`);
  }

  notify('Avysen is still running', 'Closing the window keeps Avysen running in the tray. To stop it, choose Quit from the tray icon.');
}

/** A one-off notice: a tray balloon on Windows, a notification elsewhere. */
function notify(title: string, content: string): void {
  if (process.platform === 'win32' && tray !== undefined) {
    tray.displayBalloon({ title, content, iconType: 'info' });
  } else if (Notification.isSupported()) {
    new Notification({ title, body: content }).show();
  }
}

async function openLogs(): Promise<void> {
  const logs = logsDirectory(dataDirectory, process.platform);
  mkdirSync(logs, { recursive: true });
  const failure = await shell.openPath(logs);
  if (failure) {
    console.error(`Could not open the logs folder: ${failure}`);
  }
}

function closeWindow(window: BrowserWindow | undefined): void {
  if (window !== undefined && !window.isDestroyed()) {
    window.destroy();
  }
}

/**
 * Keeps every window on the app's own origin or the shell's local pages. Web links open in the
 * system browser; anything else is refused. No permissions are granted.
 */
function lockDown(): void {
  if (app.isPackaged) {
    Menu.setApplicationMenu(null);
  }

  session.defaultSession.setPermissionRequestHandler((_contents, _permission, callback) => callback(false));
  session.defaultSession.setPermissionCheckHandler(() => false);

  app.on('web-contents-created', (_event, contents) => {
    const guard = (event: { preventDefault(): void }, url: string): void => {
      if (isAppUrl(url, currentOrigin)) {
        return;
      }

      event.preventDefault();
      if (isExternalWebUrl(url)) {
        void shell.openExternal(url);
      }
    };

    contents.on('will-navigate', guard);
    contents.on('will-redirect', guard);
    contents.on('will-attach-webview', (event) => event.preventDefault());
    contents.setWindowOpenHandler(({ url }) => {
      if (isExternalWebUrl(url) && !isAppUrl(url, currentOrigin)) {
        void shell.openExternal(url);
      }
      return { action: 'deny' };
    });
  });
}
