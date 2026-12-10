// Generates the Flatpak build's offline sources from the repository's pins: the .NET SDK in global.json,
// the NuGet lock files (through a locked restore), and the editor's and shell's npm lock files.
// flatpak-builder downloads and checks these before a build that has no network.
//
// Run from anywhere, where .NET and the shell's node_modules are installed (the Dev Container or CI):
//   node packaging/flatpak/generate-sources.mjs
// Commit the files it writes to packaging/flatpak/generated/. CI regenerates them and fails if they differ.
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import os from 'node:os';
import path from 'node:path';

const root = path.resolve(import.meta.dirname, '..', '..');
const output = path.join(import.meta.dirname, 'generated');

/** The Flatpak architectures built, with the matching .NET, npm and Electron names. */
const arches = [{ flatpak: 'x86_64', dotnet: 'linux-x64', node: 'x64' }];

mkdirSync(output, { recursive: true });
write('dotnet-sdk.json', await dotnetSdkSources());
write('nuget-sources.json', nugetSources());
write('editor-sources.json', editorSources());
write('shell-sources.json', shellSources());

function write(name, sources) {
  writeFileSync(path.join(output, name), `${JSON.stringify(sources, null, 2)}\n`);
  console.log(`Wrote ${sources.length} source(s) to ${path.relative(root, path.join(output, name))}.`);
}

/** The exact SDK global.json pins, from Microsoft's release metadata. */
async function dotnetSdkSources() {
  const version = JSON.parse(readFileSync(path.join(root, 'global.json'), 'utf8')).sdk.version;
  const channel = version.split('.').slice(0, 2).join('.');
  const response = await fetch(`https://builds.dotnet.microsoft.com/dotnet/release-metadata/${channel}/releases.json`);
  if (!response.ok) {
    throw new Error(`Could not read the .NET ${channel} release metadata: ${response.status}.`);
  }

  const releases = (await response.json()).releases;
  const sdk = releases.flatMap((release) => release.sdks ?? [release.sdk]).find((candidate) => candidate.version === version);
  if (sdk === undefined) {
    throw new Error(`.NET SDK ${version} is not in the release metadata.`);
  }

  return arches.map((arch) => {
    const file = sdk.files.find((candidate) => candidate.name === `dotnet-sdk-${arch.dotnet}.tar.gz`);
    if (file === undefined) {
      throw new Error(`.NET SDK ${version} has no ${arch.dotnet} download.`);
    }

    return {
      type: 'archive',
      url: file.url,
      sha512: file.hash.toLowerCase(),
      dest: 'dotnet-sdk',
      'strip-components': 0,
      'only-arches': [arch.flatpak],
    };
  });
}

/**
 * Every package a locked, self-contained restore of the host needs, runtime packs included, as a local
 * feed. The restore checks each package against the lock files' content hashes.
 */
function nugetSources() {
  const sources = [];
  for (const arch of arches) {
    const packages = mkdtempSync(path.join(os.tmpdir(), 'avysen-flatpak-nuget-'));
    try {
      execFileSync(
        'dotnet',
        [
          'restore', path.join(root, 'src', 'Avysen.Host', 'Avysen.Host.csproj'),
          '--locked-mode',
          // As `dotnet publish --runtime` sets it; restore's own --runtime would replace RuntimeIdentifiers.
          `-p:RuntimeIdentifier=${arch.dotnet}`,
          '--packages', packages,
          '-p:SelfContained=true',
          '--verbosity', 'quiet',
        ],
        { stdio: 'inherit', env: { ...process.env, DOTNET_CLI_TELEMETRY_OPTOUT: '1', DOTNET_NOLOGO: '1' } },
      );

      for (const id of readdirSync(packages).sort()) {
        for (const version of readdirSync(path.join(packages, id)).sort()) {
          const name = `${id}.${version}`;
          const hashFile = path.join(packages, id, version, `${name}.nupkg.sha512`);
          if (!existsSync(hashFile)) {
            continue;
          }

          sources.push({
            type: 'file',
            url: `https://api.nuget.org/v3-flatcontainer/${id}/${version}/${name}.nupkg`,
            sha512: Buffer.from(readFileSync(hashFile, 'utf8').trim(), 'base64').toString('hex'),
            dest: 'nuget-sources',
            'dest-filename': `${name}.nupkg`,
            'only-arches': [arch.flatpak],
          });
        }
      }
    } finally {
      rmSync(packages, { recursive: true, force: true });
    }
  }

  return sources;
}

/** An npm package from a lock file, unpacked where npm would put it under `dest`. */
function npmArchive(lock, key, dest, onlyArches) {
  const entry = lock[key];
  if (entry === undefined) {
    throw new Error(`${key} is not in the lock file.`);
  }

  const [algorithm, digest] = entry.integrity.split('-');
  if (algorithm !== 'sha512') {
    throw new Error(`${key} has a ${algorithm} integrity, not sha512.`);
  }

  return {
    type: 'archive',
    url: entry.resolved,
    sha512: Buffer.from(digest, 'base64').toString('hex'),
    dest: `${dest}/${key}`,
    ...(onlyArches ? { 'only-arches': onlyArches } : {}),
  };
}

/**
 * What the editor's bundle needs from npm (decision 0020): every package that isn't only for
 * development, which the bundle is made from, and esbuild with its native binary. TypeScript and the
 * test tools aren't needed to build.
 */
function editorSources() {
  const lock = JSON.parse(readFileSync(path.join(root, 'editor', 'package-lock.json'), 'utf8')).packages;
  const sources = Object.keys(lock)
    .filter((key) => key !== '' && lock[key].dev !== true)
    .sort()
    .map((key) => npmArchive(lock, key, 'editor'));

  sources.push(npmArchive(lock, 'node_modules/esbuild', 'editor'));
  for (const arch of arches) {
    sources.push(npmArchive(lock, `node_modules/@esbuild/linux-${arch.node}`, 'editor', [arch.flatpak]));
  }

  return sources;
}

/**
 * What the shell's build needs from npm (esbuild and its native binary), placed in node_modules as npm
 * would, and the Electron release the shell is pinned to, checked against the checksums the electron
 * package carries.
 */
function shellSources() {
  const shell = path.join(root, 'shell');
  const lock = JSON.parse(readFileSync(path.join(shell, 'package-lock.json'), 'utf8')).packages;
  const sources = [];

  const npmPackage = (name, onlyArches) => sources.push(npmArchive(lock, `node_modules/${name}`, 'shell', onlyArches));

  npmPackage('esbuild');
  for (const arch of arches) {
    npmPackage(`@esbuild/linux-${arch.node}`, [arch.flatpak]);
  }

  const electronVersion = lock['node_modules/electron'].version;
  const checksumsFile = path.join(shell, 'node_modules', 'electron', 'checksums.json');
  if (!existsSync(checksumsFile)) {
    throw new Error('Run `npm ci` in shell/ first: the Electron checksums come from the installed electron package.');
  }
  const installed = JSON.parse(readFileSync(path.join(shell, 'node_modules', 'electron', 'package.json'), 'utf8')).version;
  if (installed !== electronVersion) {
    throw new Error(`shell/node_modules has Electron ${installed}, but the lock file pins ${electronVersion}. Run \`npm ci\`.`);
  }

  const checksums = JSON.parse(readFileSync(checksumsFile, 'utf8'));
  for (const arch of arches) {
    const zip = `electron-v${electronVersion}-linux-${arch.node}.zip`;
    sources.push({
      type: 'archive',
      url: `https://github.com/electron/electron/releases/download/v${electronVersion}/${zip}`,
      sha256: checksums[zip],
      dest: 'electron',
      'strip-components': 0,
      'only-arches': [arch.flatpak],
    });
  }

  return sources;
}
