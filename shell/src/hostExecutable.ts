import path from 'node:path';

export interface HostLocation {
  readonly isPackaged: boolean;
  readonly platform: NodeJS.Platform;
  /** Electron's resources folder, where packaging puts the host. */
  readonly resourcesPath: string;
  /** The shell folder (shell/) when running from the repository. */
  readonly appPath: string;
  readonly env: Readonly<Record<string, string | undefined>>;
}

/**
 * Where the host executable is. A packaged app always runs the host bundled beside it. From the
 * repository the shell runs the self-contained host that `npm run host` publishes into shell/host/,
 * so the desktop running Electron needs no .NET, or the one named by AVYSEN_HOST_PATH.
 */
export function hostExecutable({ isPackaged, platform, resourcesPath, appPath, env }: HostLocation): string {
  const paths = platform === 'win32' ? path.win32 : path.posix;
  const name = platform === 'win32' ? 'Avysen.Host.exe' : 'Avysen.Host';

  if (isPackaged) {
    return paths.join(resourcesPath, 'host', name);
  }

  const override = env['AVYSEN_HOST_PATH'];
  if (override) {
    return paths.resolve(override);
  }

  return paths.join(appPath, 'host', name);
}
