// Bundles the editor island with esbuild into Avysen.UI's static web assets, where Blazor serves it
// as _content/Avysen.UI/editor/editor.js, with the licences of the packages in it beside it as
// licences.txt. Avysen.UI's build runs this when the sources change; the bundle isn't committed.
import { mkdirSync, readFileSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import path from 'node:path';
import { build } from 'esbuild';

const output = path.resolve(import.meta.dirname, '..', 'src', 'Avysen.UI', 'wwwroot', 'editor');
rmSync(output, { recursive: true, force: true });
mkdirSync(output, { recursive: true });

await build({
  entryPoints: [path.join(import.meta.dirname, 'src', 'editor.ts')],
  outfile: path.join(output, 'editor.js'),
  bundle: true,
  // Loaded by Blazor's JavaScript interop as a module.
  format: 'esm',
  platform: 'browser',
  target: 'es2024',
  minify: true,
  sourcemap: 'linked',
  legalComments: 'none',
  logLevel: 'warning',
});

writeFileSync(path.join(output, 'licences.txt'), licences());

/** The licence of every package the bundle can contain: all but those for development only. */
function licences() {
  const lock = JSON.parse(readFileSync(path.join(import.meta.dirname, 'package-lock.json'), 'utf8')).packages;
  const sections = Object.keys(lock)
    .filter((key) => key !== '' && lock[key].dev !== true)
    .sort()
    .map((key) => {
      const folder = path.join(import.meta.dirname, key);
      const files = readdirSync(folder).filter((name) => /^(licen[cs]e|copying)/i.test(name));
      if (files.length === 0) {
        throw new Error(`${key} has no licence file.`);
      }

      const name = key.slice(key.lastIndexOf('node_modules/') + 'node_modules/'.length);
      const texts = files.map((file) => readFileSync(path.join(folder, file), 'utf8').trim());
      return `${name} ${lock[key].version} (${lock[key].license})\n\n${texts.join('\n\n')}`;
    });

  return `The editor in Avysen is built from these packages, under their own licences.\n\n${sections.join(`\n\n${'-'.repeat(72)}\n\n`)}\n`;
}
