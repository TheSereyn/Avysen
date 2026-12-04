// Navigation rules: the app window stays on the host's origin, and only web links leave the app.

/** Whether a URL belongs to the app, served by the host at the given origin. */
export function isAppUrl(url: string, appOrigin: string | undefined): boolean {
  if (appOrigin === undefined) {
    return false;
  }

  try {
    return new URL(url).origin === appOrigin;
  } catch {
    return false;
  }
}

/** Whether a link may be handed to the system browser: only http and https. */
export function isExternalWebUrl(url: string): boolean {
  try {
    const { protocol } = new URL(url);
    return protocol === 'https:' || protocol === 'http:';
  } catch {
    return false;
  }
}

/** The host serves the app here; Kestrel binds to the loopback address only. */
export function appOrigin(port: number): string {
  return `http://127.0.0.1:${port}`;
}

/** The first URL the app window loads. The host exchanges the secret once for a session cookie. */
export function launchUrl(port: number, launchSecret: string): string {
  return `${appOrigin(port)}/launch?secret=${encodeURIComponent(launchSecret)}`;
}
