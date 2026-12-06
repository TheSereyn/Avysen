// The control channel's messages, as defined by Avysen.Host/ControlChannel/ControlMessages.cs.
// Each message is one line of UTF-8 JSON with a "type" property. Lines are read strictly:
// unknown properties and duplicate properties make a message invalid.

/** Messages the host sends. */
export type HostMessage =
  | { readonly type: 'ready'; readonly port: number }
  /** The quick capture shortcut as an Electron accelerator, after ready and on every change (decision 0015). */
  | { readonly type: 'captureShortcut'; readonly accelerator: string }
  /** A desktop notification, such as how a backup from the tray went (decision 0016). */
  | { readonly type: 'notify'; readonly title: string; readonly body: string }
  /** Stop the host and start it again, to finish a restore (decision 0016). */
  | { readonly type: 'restart' };

/** Messages the shell sends. */
export type ShellMessage =
  | { readonly type: 'quit' }
  /** Back up now, from the tray (decision 0016). */
  | { readonly type: 'backUpNow' };

/** The longest notification title and body the shell accepts. */
export const notifyLimits = { title: 100, body: 500 } as const;

/** What a line from the host turned out to be. */
export type HostLine =
  | { readonly kind: 'message'; readonly message: HostMessage }
  | { readonly kind: 'unknown'; readonly type: string }
  | { readonly kind: 'invalid'; readonly reason: string };

/** The line to write to the host's standard input, with its newline. */
export function serialize(message: ShellMessage): string {
  return `${JSON.stringify(message)}\n`;
}

export function parseHostLine(line: string): HostLine {
  let value: unknown;
  try {
    value = JSON.parse(line);
  } catch {
    return invalid('not JSON');
  }

  if (typeof value !== 'object' || value === null || Array.isArray(value)) {
    return invalid('not a JSON object');
  }

  const keys = topLevelKeys(line);
  if (new Set(keys).size !== keys.length) {
    return invalid('duplicate property');
  }

  const message = value as Record<string, unknown>;
  if (typeof message['type'] !== 'string') {
    return invalid('missing type');
  }

  switch (message['type']) {
    case 'ready': {
      const port = message['port'];
      if (!onlyProperties(message, ['type', 'port'])) {
        return invalid('unknown property');
      }
      if (typeof port !== 'number' || !Number.isInteger(port) || port < 1 || port > 65535) {
        return invalid('ready needs a port from 1 to 65535');
      }
      return { kind: 'message', message: { type: 'ready', port } };
    }
    case 'captureShortcut': {
      const accelerator = message['accelerator'];
      if (!onlyProperties(message, ['type', 'accelerator'])) {
        return invalid('unknown property');
      }
      if (typeof accelerator !== 'string' || !/^[A-Za-z0-9]+(\+[A-Za-z0-9]+)+$/.test(accelerator) || accelerator.length > 64) {
        return invalid('captureShortcut needs an accelerator such as Control+Alt+Space');
      }
      return { kind: 'message', message: { type: 'captureShortcut', accelerator } };
    }
    case 'notify': {
      const { title, body } = message;
      if (!onlyProperties(message, ['type', 'title', 'body'])) {
        return invalid('unknown property');
      }
      if (
        typeof title !== 'string' ||
        typeof body !== 'string' ||
        title.trim() === '' ||
        title.length > notifyLimits.title ||
        body.length > notifyLimits.body
      ) {
        return invalid(`notify needs a title of up to ${notifyLimits.title} characters and a body of up to ${notifyLimits.body}`);
      }
      return { kind: 'message', message: { type: 'notify', title, body } };
    }
    case 'restart':
      if (!onlyProperties(message, ['type'])) {
        return invalid('unknown property');
      }
      return { kind: 'message', message: { type: 'restart' } };
    default:
      return { kind: 'unknown', type: message['type'] };
  }
}

function invalid(reason: string): HostLine {
  return { kind: 'invalid', reason };
}

function onlyProperties(message: Record<string, unknown>, allowed: readonly string[]): boolean {
  return Object.keys(message).every((key) => allowed.includes(key));
}

/**
 * The property names of the outermost object, in order and with repeats, which JSON.parse hides.
 * Only called on text JSON.parse has accepted, so it can assume the text is well formed.
 */
function topLevelKeys(json: string): string[] {
  const keys: string[] = [];
  let depth = 0;
  let expectKey = false;

  for (let i = 0; i < json.length; i++) {
    const char = json[i];
    if (char === '"') {
      const start = i;
      for (i++; json[i] !== '"'; i++) {
        if (json[i] === '\\') {
          i++;
        }
      }
      if (depth === 1 && expectKey) {
        keys.push(JSON.parse(json.slice(start, i + 1)) as string);
        expectKey = false;
      }
    } else if (char === '{' || char === '[') {
      depth++;
      expectKey = depth === 1 && char === '{';
    } else if (char === '}' || char === ']') {
      depth--;
    } else if (char === ',' && depth === 1) {
      expectKey = true;
    }
  }

  return keys;
}
