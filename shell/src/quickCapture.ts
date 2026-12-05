// Quick capture: the command-line flag that opens it, and matching its shortcut inside the app.

/** `avysen --capture` opens quick capture, for a desktop shortcut where a global one can't work. */
export const captureFlag = '--capture';

export function wantsCapture(argv: readonly string[]): boolean {
  return argv.includes(captureFlag);
}

/** The parts of Electron's Input that a shortcut depends on. */
export interface KeyInput {
  readonly type: string;
  readonly code: string;
  readonly control: boolean;
  readonly alt: boolean;
  readonly shift: boolean;
  readonly meta: boolean;
}

/**
 * Whether a key press in the app window is the shortcut, as the host writes it: modifiers from
 * Control, Alt, Shift and Super, then a letter, digit, function key or Space. The key is matched by
 * its position, like the setting is recorded, and the modifiers must match exactly.
 */
export function matchesAccelerator(input: KeyInput, accelerator: string): boolean {
  if (input.type !== 'keyDown') {
    return false;
  }

  const parts = accelerator.split('+');
  const key = parts.pop();
  const modifiers = new Set(parts);
  return (
    key !== undefined &&
    keyOfCode(input.code) === key &&
    input.control === modifiers.has('Control') &&
    input.alt === modifiers.has('Alt') &&
    input.shift === modifiers.has('Shift') &&
    input.meta === modifiers.has('Super')
  );
}

/** The accelerator as people read it, such as Ctrl+Alt+Space. */
export function displayAccelerator(accelerator: string): string {
  return accelerator.replace(/\bControl\b/, 'Ctrl');
}

function keyOfCode(code: string): string | undefined {
  if (code === 'Space' || /^F([1-9]|1[0-9]|2[0-4])$/.test(code)) {
    return code;
  }

  const match = /^(?:Key([A-Z])|Digit([0-9]))$/.exec(code);
  return match?.[1] ?? match?.[2];
}
