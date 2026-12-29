---
name: crs-playtest
description: Run CRS browser acceptance checks, compare mobile layouts or performance, and prepare or interpret human playtests for the GitHub Pages game.
---

# CRS Playtest

Use the [playtest sheet](../../../docs/crs-2.0/playtest.md) and [Pages verification guide](../../../docs/maintenance/hosting.md). Match the depth of verification to the requested change.

1. Record revision, staged WASM identity if available, seed, build, device and input method. Confirm the preview serves the intended candidate under `/CRS/`. A stale `dist-pages` directory can show earlier work.
2. From `web/candu-playtest`, run `npm run smoke -- http://127.0.0.1:4175/CRS/` against that preview. Use `smoke:tutorial` for guided play, `smoke:design` for saved layouts or `smoke:upgrade` for checkpoint changes following the release guide. Check the console and inspect relevant captures.
3. Compare the changed [Tidal Atlas](../../../docs/crs-2.0/tidal-atlas.md) states at rest, during motion and with reduced motion. Check that opening and closing details preserves selection and queued orders. Exercise the [mobile loop](../../../docs/crs-2.0/mobile-loop.md) for layout changes. Check keyboard focus, touch, reduced motion and hidden-tab resume. Compare accepted outcomes for identical commands. Separate playback latency from solve duration.
4. Record observed failures with minimal reproduction steps. Recheck fixes on the same configuration. Identify untested devices explicitly. Emulation establishes layout evidence only.
5. For human sessions, use neutral prompts. Record help, errors and voluntary replay separately from automated success. Report sample sizes, missing observations and one change to test next.
