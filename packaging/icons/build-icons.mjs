// Draws Avysen's icons: a green rounded square with a white line running through it, a filled dot and an
// open ring. Writes the SVG masters to packaging/icons/svg, the icons the repository uses to packaging/icons
// and shell/static, and the full set (hicolor tree, Windows .ico, tray variants) to a folder of your choice.
// Needs the shell's npm packages and Playwright's Chromium; the .ico files also need ImageMagick. Run from
// the repository root:
//   node packaging/icons/build-icons.mjs [folder for the full set]
import { mkdirSync, writeFileSync } from 'node:fs';
import { execFileSync } from 'node:child_process';
import os from 'node:os';
import path from 'node:path';
import { createRequire } from 'node:module';

const ROOT = path.resolve(import.meta.dirname, '..', '..');
const { chromium } = createRequire(path.join(ROOT, 'shell', 'package.json'))('playwright-core');

const OUT = path.resolve(process.argv[2] ?? path.join(os.tmpdir(), 'avysen-icons'));
const GREEN = '#0b6b4f', WHITE = '#ffffff', INK = '#11271f', SYM = '#2e3436';
const ID = 'com.thesereyn.Avysen';

// Full-colour icon. inset = margin around the square, in a 100-unit canvas.
// size/snap: optional pixel size, to snap the line to whole pixels at small sizes.
function full(inset, size) {
  const side = 100 - 2 * inset, k = side / 94, top = inset, bot = 100 - inset;
  let lw = 6 * k, dx = 0;
  if (size && size <= 64) {
    const px = Math.max(1, Math.round(lw * size / 100));
    lw = px * 100 / size;
    if (px % 2 === 1 && size % 2 === 0) dx = 50 / size; // half a pixel, so an odd-width line sits on the grid
  }
  const cx = 50 + dx, y = (v) => 50 + (v - 50) * k;
  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100" width="${size || 512}" height="${size || 512}">
  <title>Avysen</title>
  <rect x="${inset}" y="${inset}" width="${side}" height="${side}" rx="${+(17 * k).toFixed(3)}" fill="${GREEN}"/>
  <line x1="${cx}" y1="${top}" x2="${cx}" y2="${bot}" stroke="${WHITE}" stroke-width="${+lw.toFixed(3)}"/>
  <circle cx="${cx}" cy="${+y(24).toFixed(3)}" r="${+(8.5 * k).toFixed(3)}" fill="${WHITE}"/>
  <circle cx="${cx}" cy="${+y(64).toFixed(3)}" r="${+(15 * k).toFixed(3)}" fill="${GREEN}" stroke="${WHITE}" stroke-width="${+(8 * k).toFixed(3)}"/>
</svg>
`;
}

// One-colour mark for trays and symbolic use: no square, heavier strokes so it reads at 16 px.
// The ring's centre is see-through, so the line stops at the ring.
function mono(colour, size) {
  let lw = 10, dx = 0;
  if (size && size <= 64) {
    const px = Math.max(1, Math.round(lw * size / 100));
    lw = px * 100 / size;
    if (px % 2 === 1 && size % 2 === 0) dx = 50 / size;
  }
  const cx = 50 + dx, ringY = 65, ringR = 18, ringW = 11;
  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100" width="${size || 100}" height="${size || 100}">
  <title>Avysen</title>
  <g fill="${colour}" stroke="${colour}">
    <line x1="${cx}" y1="0" x2="${cx}" y2="${ringY - ringR}" stroke-width="${+lw.toFixed(3)}"/>
    <line x1="${cx}" y1="${ringY + ringR}" x2="${cx}" y2="100" stroke-width="${+lw.toFixed(3)}"/>
    <circle cx="${cx}" cy="22" r="12.5" stroke="none"/>
    <circle cx="${cx}" cy="${ringY}" r="${ringR}" fill="none" stroke-width="${ringW}"/>
  </g>
</svg>
`;
}

const dirs = {
  svg: path.join(ROOT, 'packaging', 'icons', 'svg'),
  icons: path.join(ROOT, 'packaging', 'icons'),
  static: path.join(ROOT, 'shell', 'static'),
  linux: path.join(OUT, 'linux', 'hicolor'),
  win: path.join(OUT, 'windows'),
  tray: path.join(OUT, 'tray'),
};
for (const d of Object.values(dirs)) mkdirSync(d, { recursive: true });

// Masters
const LINUX_INSET = 9;   // about 82% of the canvas, for launchers and Flathub
const WIN_INSET = 3;     // near full bleed, for Windows and the tray
writeFileSync(path.join(dirs.svg, `${ID}.svg`), full(LINUX_INSET));
writeFileSync(path.join(dirs.svg, 'avysen-icon-full-bleed.svg'), full(WIN_INSET));
writeFileSync(path.join(dirs.svg, `${ID}-symbolic.svg`), mono(SYM));
writeFileSync(path.join(dirs.svg, 'avysen-tray-light-panel.svg'), mono(INK));
writeFileSync(path.join(dirs.svg, 'avysen-tray-dark-panel.svg'), mono(WHITE));
mkdirSync(path.join(dirs.linux, 'scalable', 'apps'), { recursive: true });
mkdirSync(path.join(dirs.linux, 'symbolic', 'apps'), { recursive: true });
writeFileSync(path.join(dirs.linux, 'scalable', 'apps', `${ID}.svg`), full(LINUX_INSET));
writeFileSync(path.join(dirs.linux, 'symbolic', 'apps', `${ID}-symbolic.svg`), mono(SYM));

const browser = await chromium.launch();
const page = await browser.newPage({ deviceScaleFactor: 1 });
async function png(svg, size, file) {
  await page.setViewportSize({ width: size, height: size });
  await page.setContent(`<html><body style="margin:0;background:transparent">${svg.replace(/width="\d+" height="\d+"/, `width="${size}" height="${size}"`)}</body></html>`);
  mkdirSync(path.dirname(file), { recursive: true });
  await page.screenshot({ path: file, omitBackground: true, clip: { x: 0, y: 0, width: size, height: size } });
}

// Linux hicolor PNGs
for (const s of [16, 22, 24, 32, 48, 64, 128, 256, 512]) {
  await png(full(LINUX_INSET, s), s, path.join(dirs.linux, `${s}x${s}`, 'apps', `${ID}.png`));
}
// The launcher icons the Flatpak and the Windows installers use
for (const s of [128, 256, 512]) await png(full(LINUX_INSET, s), s, path.join(dirs.icons, `${ID}-${s}.png`));

// .ico files need ImageMagick; without it they are left out, with a warning.
function ico(pngs, file) {
  try {
    execFileSync('convert', [...pngs, file]);
  } catch (error) {
    if (error.code !== 'ENOENT') throw error;
    console.warn(`ImageMagick's convert was not found, so ${path.relative(OUT, file)} was not made.`);
  }
}

// Windows .ico (full bleed), 16 to 256
const winSizes = [16, 20, 24, 32, 40, 48, 64, 256];
const winPngs = [];
for (const s of winSizes) { const f = path.join(dirs.win, 'png', `avysen-${s}.png`); await png(full(WIN_INSET, s), s, f); winPngs.push(f); }
ico(winPngs, path.join(dirs.win, 'avysen.ico'));

// Tray: full colour (works on light and dark), plus one-colour versions for each panel
const traySizes = [16, 20, 22, 24, 32, 40, 48, 64];
const trays = { colour: (s) => full(WIN_INSET, s), 'light-panel': (s) => mono(INK, s), 'dark-panel': (s) => mono(WHITE, s) };
for (const [name, fn] of Object.entries(trays)) {
  const files = [];
  for (const s of traySizes) { const f = path.join(dirs.tray, name, `tray-${name}-${s}.png`); await png(fn(s), s, f); files.push(f); }
  ico(files.filter((f) => /-(16|20|24|32|40|48)\.png$/.test(f)), path.join(dirs.tray, `tray-${name}.ico`));
}
// The tray icon the shell shows: full colour, at 32 px and 64 px for high density
await png(full(WIN_INSET, 32), 32, path.join(dirs.static, 'tray.png'));
await png(full(WIN_INSET, 64), 64, path.join(dirs.static, 'tray@2x.png'));

await browser.close();
console.log(`Updated the icons in the repository. The full set is in ${OUT}`);
