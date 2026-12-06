// Draws Avysen's icon, a green rounded square with a white ring, as PNGs: the tray icon the shell
// shows and the app icon the packages install. Supersampled for smooth edges. Run from anywhere:
//   node packaging/icons/render-icons.mjs
import { writeFileSync } from 'node:fs';
import path from 'node:path';
import { deflateSync } from 'node:zlib';

function crc32(buf) {
  let c, crc = 0xffffffff;
  for (const b of buf) { c = (crc ^ b) & 0xff; for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1; crc = (crc >>> 8) ^ c; }
  return (crc ^ 0xffffffff) >>> 0;
}
function chunk(type, data) {
  const len = Buffer.alloc(4); len.writeUInt32BE(data.length);
  const td = Buffer.concat([Buffer.from(type), data]);
  const crc = Buffer.alloc(4); crc.writeUInt32BE(crc32(td));
  return Buffer.concat([len, td, crc]);
}
function render(size) {
  const ss = 8, rows = [];
  for (let y = 0; y < size; y++) {
    const row = [0];
    for (let x = 0; x < size; x++) {
      let bg = 0, fg = 0;
      for (let sy = 0; sy < ss; sy++) for (let sx = 0; sx < ss; sx++) {
        const u = (x + (sx + 0.5) / ss) / size * 2 - 1, v = (y + (sy + 0.5) / ss) / size * 2 - 1;
        const m = 0.94, r = 0.34; // square half-size and corner radius
        const qx = Math.max(Math.abs(u) - (m - r), 0), qy = Math.max(Math.abs(v) - (m - r), 0);
        if (Math.hypot(qx, qy) <= r) {
          bg++;
          const d = Math.hypot(u, v);
          if ((d >= 0.36 && d <= 0.58) ) fg++;
        }
      }
      const n = ss * ss, a = bg / n, w = bg ? fg / bg : 0;
      const green = [0x0b, 0x6b, 0x4f];
      row.push(...green.map((c) => Math.round(c + (255 - c) * w)), Math.round(a * 255));
    }
    rows.push(Buffer.from(row));
  }
  const ihdr = Buffer.alloc(13);
  ihdr.writeUInt32BE(size, 0); ihdr.writeUInt32BE(size, 4); ihdr[8] = 8; ihdr[9] = 6;
  return Buffer.concat([Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), chunk('IHDR', ihdr), chunk('IDAT', deflateSync(Buffer.concat(rows), { level: 9 })), chunk('IEND', Buffer.alloc(0))]);
}
const root = path.resolve(import.meta.dirname, '..', '..');
writeFileSync(path.join(root, 'shell', 'static', 'tray.png'), render(32));
writeFileSync(path.join(root, 'shell', 'static', 'tray@2x.png'), render(64));
for (const size of [128, 256, 512]) {
  writeFileSync(path.join(import.meta.dirname, `com.thesereyn.Avysen-${size}.png`), render(size));
}
