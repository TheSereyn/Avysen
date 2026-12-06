import { spawn, type ChildProcessByStdio } from 'node:child_process';
import path from 'node:path';
import { createInterface } from 'node:readline';
import type { Readable, Writable } from 'node:stream';
import { parseHostLine, serialize, type HostMessage, type ShellMessage } from './controlChannel.ts';
import { dataDirectoryVariable } from './dataDirectory.ts';

/** Environment variable that carries the launch secret; the host clears it once read. */
export const launchSecretVariable = 'Avysen__LaunchSecret';

export interface HostOptions {
  readonly executable: string;
  readonly dataDirectory: string;
  readonly launchSecret: string;
  /** The environment the host inherits; the shell adds the launch secret and data directory. */
  readonly env: Readonly<Record<string, string | undefined>>;
  /** How long to wait for ready before giving up on the host. */
  readonly readyTimeoutMs?: number;
  /** Receives every message after ready. */
  readonly onMessage?: (message: HostMessage) => void;
}

/** How the host ended: its exit code, or the signal that stopped it. */
export interface HostExit {
  readonly code: number | null;
  readonly signal: NodeJS.Signals | null;
}

/**
 * The .NET host as a child process, with the control channel on its standard input and output.
 * Standard error, where the host logs, passes through to the shell's own.
 */
export class HostProcess {
  /** The port the host serves on, once it reports ready. Rejects if it stops or times out first. */
  readonly ready: Promise<number>;

  /** Settles when the host process has ended, however that happened. */
  readonly exited: Promise<HostExit>;

  readonly #child: ChildProcessByStdio<Writable, Readable, null>;
  #quitting = false;
  #stopping: Promise<HostExit> | undefined;

  private constructor(options: HostOptions) {
    this.#child = spawn(options.executable, ['--Avysen:ControlChannel=true'], {
      env: {
        ...options.env,
        [launchSecretVariable]: options.launchSecret,
        [dataDirectoryVariable]: options.dataDirectory,
      },
      // The host finds wwwroot and appsettings.json in its working directory.
      cwd: path.dirname(options.executable),
      stdio: ['pipe', 'pipe', 'inherit'],
      windowsHide: true,
    });

    this.exited = new Promise((resolve) => {
      // 'close' follows both a normal exit and a failure to start, after the output is drained.
      this.#child.once('close', (code, signal) => resolve({ code, signal }));
    });

    // Writing to a host that has already gone fails; how it went is reported through exited.
    this.#child.stdin.on('error', () => {});
    this.#child.once('error', (error) => console.error(`Could not run the host: ${error.message}`));

    this.ready = new Promise((resolve, reject) => {
      const timeout = setTimeout(
        () => reject(new Error('The host did not report ready in time.')),
        options.readyTimeoutMs ?? 60_000,
      );

      const lines = createInterface({ input: this.#child.stdout, crlfDelay: Infinity });
      lines.on('line', (line) => {
        const parsed = parseHostLine(line);
        if (parsed.kind === 'message' && parsed.message.type === 'ready') {
          clearTimeout(timeout);
          resolve(parsed.message.port);
        } else if (parsed.kind === 'message') {
          options.onMessage?.(parsed.message);
        } else if (parsed.kind === 'unknown') {
          console.error(`Ignored a control message of unknown type ${parsed.type}.`);
        } else if (parsed.kind === 'invalid') {
          // The content is not logged: it is not ours to repeat.
          console.error(`Ignored an invalid control message: ${parsed.reason}.`);
        }
      });

      void this.exited.then((exit) => {
        clearTimeout(timeout);
        reject(new Error(`The host stopped before it was ready (${describeExit(exit)}).`));
      });
    });

    // Callers that only watch exited should not see an unhandled rejection.
    this.ready.catch(() => {});
  }

  static start(options: HostOptions): HostProcess {
    return new HostProcess(options);
  }

  /** The host's process ID, if it started. */
  get pid(): number | undefined {
    return this.#child.pid;
  }

  /** Whether the shell asked the host to stop, so an exit is expected. */
  get quitting(): boolean {
    return this.#quitting;
  }

  /**
   * Sends a message other than quit, which has {@link quit}. Returns false, sending nothing, once
   * the host is stopping or has gone.
   */
  send(message: Exclude<ShellMessage, { type: 'quit' }>): boolean {
    if (this.#quitting || this.#child.exitCode !== null || this.#child.signalCode !== null) {
      return false;
    }

    this.#child.stdin.write(serialize(message));
    return true;
  }

  /**
   * Asks the host to quit and waits for it, ending it forcibly if it takes too long. Asking again
   * waits for the same stop.
   */
  quit(timeoutMs = 10_000): Promise<HostExit> {
    this.#stopping ??= this.#stop(timeoutMs);
    return this.#stopping;
  }

  async #stop(timeoutMs: number): Promise<HostExit> {
    this.#quitting = true;

    if (this.#child.exitCode === null && this.#child.signalCode === null) {
      this.#child.stdin.write(serialize({ type: 'quit' }));
      this.#child.stdin.end();

      const timer = setTimeout(() => this.#child.kill('SIGKILL'), timeoutMs);
      try {
        return await this.exited;
      } finally {
        clearTimeout(timer);
      }
    }

    return this.exited;
  }
}

export function describeExit({ code, signal }: HostExit): string {
  return signal ? `signal ${signal}` : `exit code ${code ?? 'unknown'}`;
}
