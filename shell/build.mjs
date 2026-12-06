// Bundles the shell with esbuild into dist/, next to its static pages.
import { cpSync, rmSync } from 'node:fs';
import { build } from 'esbuild';

rmSync('dist', { recursive: true, force: true });

const common = { bundle: true, sourcemap: true, logLevel: 'warning', target: 'es2024' };

await Promise.all([
  // The main process and the preload run in Node; Electron itself is provided at run time.
  build({ ...common, entryPoints: ['src/main.ts'], outfile: 'dist/main.cjs', platform: 'node', format: 'cjs', external: ['electron'] }),
  build({ ...common, entryPoints: ['src/preload.ts'], outfile: 'dist/preload.cjs', platform: 'node', format: 'cjs', external: ['electron'] }),
  build({ ...common, entryPoints: ['src/capturePreload.ts'], outfile: 'dist/capturePreload.cjs', platform: 'node', format: 'cjs', external: ['electron'] }),
  build({ ...common, entryPoints: ['src/appPreload.ts'], outfile: 'dist/appPreload.cjs', platform: 'node', format: 'cjs', external: ['electron'] }),
  // Scripts for the shell's own pages run in a sandboxed renderer.
  build({ ...common, entryPoints: ['src/pages/error.ts'], outfile: 'dist/error.js', platform: 'browser', format: 'iife' }),
]);

cpSync('static', 'dist', { recursive: true });
