# Changelog

## 2.0.0 — 2026-12-23

- Ported to **SPT 5.0.0** (EFT 1.3.5.1, BepInEx 6). This version does **not** run on SPT 4.1; the 4.1 releases stay available on GitHub.

## 1.1.1 — 2026-11-09

- Forge file verification: client GUID / server metadata aligned. The client
  plugin now uses the registered GUID `com.kaan.gpnvg18thermal` (was
  `com.kaan.gpnvg18thermal.client`), so its settings file is now
  `BepInEx/config/com.kaan.gpnvg18thermal.cfg`. Your old settings are taken
  over automatically on the first start; the old file is renamed to
  `com.kaan.gpnvg18thermal.client.cfg.migrated`.

## 1.1.0 — 2026-11-03

- New: GPNVG-18 housing mask, switchable and adjustable live in the F12 menu
  (section "GPNVG-18 Thermal - Mask"): on/off, size, horizontal/vertical
  offset, tube spacing, tube size, edge softness, housing opacity.
- The client plugin now draws the mask itself, sized to the screen's aspect
  ratio, so it always reaches the screen edges. Fixes the black bars that the
  BorkelRNVG night-vision mask produced in thermal mode (it is only a 30 %
  overlay outside the housing and was never meant for a full-screen thermal
  image). Works with and without BorkelRNVG.

## 1.0.0 — 2026-11-03

- First release (SPT 4.1.6).
