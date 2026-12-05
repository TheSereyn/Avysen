// Checks that every place that carries the app's version agrees, and, given a release tag, that it
// matches the tag. Run from anywhere:
//   node packaging/check-version.mjs [vX.Y.Z]
import { readFileSync } from 'node:fs';
import path from 'node:path';

const root = path.resolve(import.meta.dirname, '..');
const read = (file) => readFileSync(path.join(root, file), 'utf8');

const versions = {
  'Directory.Build.props': read('Directory.Build.props').match(/<Version>([^<]+)<\/Version>/)?.[1],
  'shell/package.json': JSON.parse(read('shell/package.json')).version,
  'shell/package-lock.json': JSON.parse(read('shell/package-lock.json')).version,
  // The newest release listed in the Flatpak's AppStream metadata.
  'packaging/flatpak/com.thesereyn.Avysen.metainfo.xml': read('packaging/flatpak/com.thesereyn.Avysen.metainfo.xml').match(
    /<release\s+version="([^"]+)"/,
  )?.[1],
};

const tag = process.argv[2];
const expected = tag === undefined ? versions['Directory.Build.props'] : tag.replace(/^v/, '');
if (tag !== undefined && !/^v\d+\.\d+\.\d+$/.test(tag)) {
  console.error(`The tag ${tag} is not of the form vX.Y.Z.`);
  process.exit(1);
}

const wrong = Object.entries(versions).filter(([, version]) => version !== expected);
for (const [file, version] of wrong) {
  console.error(`${file} has version ${version ?? '(none)'}, expected ${expected}.`);
}

if (wrong.length > 0) {
  process.exit(1);
}

console.log(`Version ${expected} everywhere.`);
