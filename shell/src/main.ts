// The Electron main process: splash, host start-up, the app window and the error window.
// It holds no application logic; everything else is the host's.
import { randomBytes } from 'node:crypto';
import { existsSync, mkdirSync } from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { BrowserWindow, Menu, app, ipcMain, session, shell, type WebPreferences } from 'electron';
import { channels } from './channels.ts';
import { logsDirectory, resolveDataDirectory } from './dataDirectory.ts';
import { hostExecutable } from './hostExecutable.ts';
import { HostProcess, describeExit } from './hostProcess.ts';
import { appOrigin, isAppUrl, isExternalWebUrl, launchUrl } from './navigation.ts';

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

let host: HostProcess | undefined;
let currentOrigin: string | undefined;
let splashWindow: BrowserWindow | undefined;
let appWindow: BrowserWindow | undefined;
let errorWindow: BrowserWindow | undefined;
let quitting = false;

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
  void start();
});

// Closing the last window quits for now; the tray keeps the app running later (#13).
app.on('window-all-closed', () => app.quit());

app.on('before-quit', (event) => {
  if (quitting || host === undefined) {
    return;
  }

  // Stop the host cleanly first, then quit for real.
  event.preventDefault();
  quitting = true;
  void host.quit().finally(() => app.quit());
});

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

  currentOrigin = appOrigin(port);
  const window = createAppWindow();
  appWindow = window;

  // ready-to-show follows the first paint of the page the launch redirect lands on.
  window.once('ready-to-show', () => {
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
  void window.loadFile(path.join(pages, 'splash.html'));
  return window;
}

function createAppWindow(): BrowserWindow {
  return new BrowserWindow({
    width: 1200,
    height: 800,
    minWidth: 640,
    minHeight: 480,
    show: false,
    title: 'Avysen',
    webPreferences: locked,
  });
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
    void errorWindow.loadFile(path.join(pages, 'error.html'));
  }

  closeWindow(splashWindow);
  closeWindow(appWindow);
  splashWindow = undefined;
  appWindow = undefined;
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
