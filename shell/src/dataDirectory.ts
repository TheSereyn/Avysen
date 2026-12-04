import path from 'node:path';

// The data directory rules, as in Avysen.Host/Storage/DataDirectory.cs. The shell resolves the folder
// and passes it to the host, so both always agree on where the database and logs are.

/** Environment variable that sets the data directory, read by the host's configuration. */
export const dataDirectoryVariable = 'Avysen__DataDirectory';

export interface Platform {
  readonly platform: NodeJS.Platform;
  readonly env: Readonly<Record<string, string | undefined>>;
  readonly home: string;
}

export function resolveDataDirectory({ platform, env, home }: Platform): string {
  const paths = platform === 'win32' ? path.win32 : path.posix;

  const configured = env[dataDirectoryVariable]?.trim();
  if (configured) {
    return paths.resolve(configured);
  }

  if (platform === 'win32') {
    const localAppData = env['LOCALAPPDATA'] || paths.join(home, 'AppData', 'Local');
    return paths.join(localAppData, 'Avysen');
  }

  // Flatpak sets XDG_DATA_HOME to ~/.var/app/<app id>/data; elsewhere it is usually ~/.local/share.
  let dataHome = env['XDG_DATA_HOME'];
  if (!dataHome || !paths.isAbsolute(dataHome)) {
    const flatpakId = env['FLATPAK_ID'];
    dataHome = flatpakId
      ? paths.join(home, '.var', 'app', flatpakId, 'data')
      : paths.join(home, '.local', 'share');
  }

  return paths.join(dataHome, 'avysen');
}

/** The host writes its log files here (Avysen.Host/Logging/FileLoggerProvider.cs). */
export function logsDirectory(dataDirectory: string, platform: NodeJS.Platform): string {
  return (platform === 'win32' ? path.win32 : path.posix).join(dataDirectory, 'logs');
}
