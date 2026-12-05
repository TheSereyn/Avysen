import { mkdirSync, readFileSync, renameSync, writeFileSync } from 'node:fs';
import path from 'node:path';

// The shell's own small state, kept apart from the host's data: only what Electron needs itself.

/** The file, in the shell's folder inside the data directory, that holds the shell's state. */
export const shellStateFileName = 'state.json';

export interface ShellState {
  /** Whether the one-off notice that closing the window keeps Avysen in the tray has been shown. */
  readonly trayNoticeShown: boolean;
}

const defaults: ShellState = { trayNoticeShown: false };

/** Reads the shell's state. A missing or unreadable file gives the defaults. */
export function readShellState(file: string): ShellState {
  let parsed: unknown;
  try {
    parsed = JSON.parse(readFileSync(file, 'utf8'));
  } catch {
    return defaults;
  }

  if (typeof parsed !== 'object' || parsed === null || Array.isArray(parsed)) {
    return defaults;
  }

  const shown = (parsed as Record<string, unknown>)['trayNoticeShown'];
  return { trayNoticeShown: shown === true };
}

/** Writes the shell's state, replacing the file in one step so a crash never leaves half of it. */
export function writeShellState(file: string, state: ShellState): void {
  mkdirSync(path.dirname(file), { recursive: true });
  const temporary = `${file}.tmp`;
  writeFileSync(temporary, `${JSON.stringify(state, null, 2)}\n`, 'utf8');
  renameSync(temporary, file);
}
