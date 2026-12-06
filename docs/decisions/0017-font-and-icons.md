# 0017: Font and icons

- Status: Accepted
- Date: 2026-12-06
- Issue: #98

## Context

The design in [DESIGN.md](../../DESIGN.md) needs a typeface that looks the same on Linux and Windows and stays readable in long lists, and a set of plain outline icons. The app works offline, and its Content Security Policy allows fonts and styles only from the app.

## Decision

- **Atkinson Hyperlegible Next**, under the SIL Open Font License 1.1. The variable font, normal and italic, in its Latin and Latin Extended subsets, is kept in `src/Avysen.UI/wwwroot/fonts`. Other scripts use the system font.
- **Lucide** icons, under the ISC licence (MIT for those from Feather). Only the icons in use are copied, as SVG shapes in `IconShapes.cs`, and drawn by the `Icon` component.
- Both are copied into the repository. There are no packages to restore, and nothing is fetched at build or run time.
- Their licences ship with the app, in `wwwroot/licences`, along with where each came from.

## Consequences

- The four font files add about 130 KB to the app.
- Updating either means copying the files again and updating the versions in `wwwroot/licences/README.md`.
- A new icon is added to `IconName` and `IconShapes`. A misspelled name doesn't compile, and a test checks that each has a shape.
