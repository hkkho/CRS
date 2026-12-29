# CRS 2.0 repository instructions

These instructions apply to the whole repository.

## Product priority

- Treat `web/candu-playtest` and its GitHub Pages deployment as the product and
  primary acceptance path.
- Keep the browser client a consumer of the authoritative shared simulation;
  do not duplicate reactor rules in TypeScript or Phaser.
- Keep shutdown, scram, accident progression, operator-training scenarios, and
  full plant operations out of scope.
- Prefer small, testable changes that improve the playable browser loop,
  feedback, performance, reliability, or accessibility.

Read `README.md`, `docs/IMPLEMENTATION_GUIDE.md`, and
`docs/WEB_ROADMAP.md` before substantial work.

## CRS 2.0 workflow

- Start with the [workspace map](docs/crs-2.0/README.md). The roadmap describes proposed changes. Use the implementation guide and live client to confirm existing behavior.
- Follow the [Tidal Atlas design direction](docs/crs-2.0/tidal-atlas.md) for visual and interaction work. Keep the 2D core central and reveal management detail on demand.
- Prioritize a readable first decision, understandable feedback and a reason to replay. Keep free practice and guided learning available. Custom physics is paused pending a rewrite.
- Work in the existing product. Follow the active imports before changing older interfaces. Preserve unrelated working tree edits.
- Use the relevant repository skill below. If automatic discovery is unavailable, read its linked instructions directly. The general [browser game skill](skills/browser-game-studio/SKILL.md) provides optional design references.

| Task | Skill |
| --- | --- |
| Mobile layout, touch, visual feedback, motion and audio | [crs-interface](.agents/skills/crs-interface/SKILL.md) |
| Lessons, mission goals, progression, replay and awards | [crs-progression](.agents/skills/crs-progression/SKILL.md) |
| Browser acceptance, device comparison and player research | [crs-playtest](.agents/skills/crs-playtest/SKILL.md) |

## Architecture boundaries

- `src/ReactorSim.Core` owns deterministic simulation state, topology,
  refuelling, inventory, control contracts, and spatial solving.
- `src/ReactorSim.Game` owns the reusable run/session, commands, and immutable
  presentation snapshots.
- `src/ReactorSim.Browser` owns the versioned browser bridge contract.
- `src/ReactorSim.BrowserHost` owns the browser-WASM executable host.
- `web/candu-playtest` owns browser transport and presentation only.
- The active runtime consumes project-authored compact embedded physics packs;
  external analysis programs are never runtime dependencies.

Preserve units, group ordering, deterministic behavior, provenance, and failure
semantics when shared simulation code changes.

## Testing and completion

- Keep `web/candu-playtest` runnable after each implementation slice.
- Add focused tests for changed behavior instead of broad speculative suites.
- Use `tools/Test-DotNet.ps1` for shared Core/Game/Browser checks.
- Use `tools/Test-Browser.ps1` for the browser bridge, Vitest, and production
  frontend build.
- For deployment-sensitive changes, verify the GitHub Pages smoke/reproduction path.
- For visible changes, inspect the affected interaction in a browser. Report what was measured, what was emulated and what remains untested.
- Update the roadmap when a milestone changes and the implementation guide when shipped behavior changes. Keep proposed targets separate from observed results.
- Inspect the final diff and keep unrelated changes out of the commit.
