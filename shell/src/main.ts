// The Electron main process: splash, host start-up, the app and error windows, and the tray.
// It holds no application logic; everything else is the host's.
import { randomBytes } from 'node:crypto';
import { existsSync, mkdirSync } from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { BrowserWindow, Menu, Notification, Tray, app, ipcMain, nativeImage, session, shell, type WebPreferences } from 'electron';
import { channels } from './channels.ts';
import { logsDirectory, resolveDataDirectory } from './dataDirectory.ts';
import { hostExecutable } from './hostExecutable.ts';
import { HostProcess, describeExit } from './hostProcess.ts';
import { appOrigin, isAppUrl, isExternalWebUrl, launchUrl } from './navigation.ts';
import { readShellState, shellStateFileName, writeShellState } from './shellState.ts';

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

if (app.requestSingleInstanceLock()) {
  // A second launch hands over to this copy and exits; show what this copy is showing.
  app.on('second-instance', () => showCurrentWindow());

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

app.on('will-quit', () => tray?.destroy());

/** Shows the splash at once, starts the host, and swaps the splash for the app once it has rendered. */
async function start(): Promise<void> {
  splashWindow = createSplashWindow();
  closeWindow(errorWindow);
  closeWindow(appWindow);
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
    window.show();
    closeWindow(splashWindow);
    splashWindow = undefined;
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

function createSplashWindow(): BrowserWindow {
  const window = new BrowserWindow({
    width: 360,
    height: 220,
    frame: false,
    resizable: false,
    center: true,
    title: 'Avysen',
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
    show: false,
    title: 'Avysen',
    webPreferences: locked,
  });
  hideOnClose(window);
  return window;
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
      webPreferences: { ...locked, preload: path.join(__dirname, 'preload.cjs') },
    });
    hideOnClose(errorWindow);
    void errorWindow.loadFile(path.join(pages, 'error.html'));
  }

  currentWindow = errorWindow;

  closeWindow(splashWindow);
  closeWindow(appWindow);
  splashWindow = undefined;
  appWindow = undefined;
}

/** The tray icon, with Open Avysen and Quit. It stays for as long as Avysen runs, whatever the host does. */
function createTray(): Tray {
  const icon = new Tray(nativeImage.createFromPath(path.join(pages, 'tray.png')));
  icon.setToolTip('Avysen');
  icon.setContextMenu(
    Menu.buildFromTemplate([
      { label: 'Open Avysen', click: () => showCurrentWindow() },
      { type: 'separator' },
      { label: 'Quit', click: () => app.quit() },
    ]),
  );
  icon.on('click', () => showCurrentWindow());
  return icon;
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

  const title = 'Avysen is still running';
  const content = 'Closing the window keeps Avysen running in the tray. To stop it, choose Quit from the tray icon.';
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
