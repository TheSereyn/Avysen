# Icons

Avysen's icon is a green rounded square (`#0b6b4f`) with a white line running edge to edge, a filled dot for done and an open ring for now.

## What's here

| File | Use |
| --- | --- |
| `com.thesereyn.Avysen-128.png`, `-256.png`, `-512.png` | The launcher icon, which the Flatpak installs under `/app/share/icons/hicolor` |
| `avysen.ico` | The Windows icon, 16 to 256 px near full bleed, for the installer, the app and its shortcuts |
| `svg/com.thesereyn.Avysen.svg` | Master for the launcher icon. Its square fills about 82% of the canvas, as Flathub's quality guidelines ask |
| `svg/avysen-icon-full-bleed.svg` | Master for the Windows and tray icons, near full bleed so 16 px stays clear |
| `svg/com.thesereyn.Avysen-symbolic.svg` | A one-colour mark under the symbolic name, which GNOME recolours |
| `svg/avysen-tray-light-panel.svg`, `svg/avysen-tray-dark-panel.svg` | One-colour tray marks for light and dark panels, not used yet |
| `build-icons.mjs` | Draws all of the above |

The tray icon the shell shows is `shell/static/tray.png` (32 px) and `tray@2x.png` (64 px), in full colour, which reads on light and dark panels.

At 64 px and below the line is snapped to whole pixels, so it stays sharp rather than blurring across two.

## Regenerating

Change the drawing in `build-icons.mjs`, not the files it writes. From the repository root, after `npm ci` in `shell/`:

```sh
node packaging/icons/build-icons.mjs [folder]
```

It rewrites the SVG masters, the launcher PNGs, `avysen.ico` and the tray PNGs in place. It also writes the full set to the folder, or to a temporary one: a `hicolor` tree from 16 to 512 px with the scalable and symbolic icons, the PNGs `avysen.ico` is made from, and each tray icon from 16 to 64 px with an `.ico`.

It draws with Playwright's Chromium, which `dotnet test` installs, or `npx playwright-core install --only-shell chromium` in `shell/`. The `.ico` files need ImageMagick's `convert`; without it they're left out, with a warning.
