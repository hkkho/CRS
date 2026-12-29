# CRS browser work

Follow the [repository instructions](../../AGENTS.md). Trace the active path from `src/main.ts` through `DemoView` and `DemoLoop`. Use the [workspace map](../../docs/crs-2.0/README.md) to locate related code.

- Compare gameplay UI changes with [Tidal Atlas](../../docs/crs-2.0/tidal-atlas.md) and the interactive prototype. Keep illustrative data out of the client.
- Keep the map, selected channel, queue state and action legible together. Maintain keyboard navigation, visible focus, touch access, 320px support, reduced motion and text equivalents for colour and audio.
- Present shared observations with accurate units. Preserve the distinction between waiting orders, submitted intervals and displayed results. A worker response may arrive ahead of playback.
- Keep pause, backgrounding, retry, recovery and update restore coherent. Clean up event handlers, effects and timers when leaving a run.
- Test changed behavior beside the implementation. Check browser geometry and actual interaction for visual changes. Keep the relevant smoke scripts aligned with accessible semantics and preserve their behavioral assertions.
- Use the [Pages instructions](../../docs/maintenance/hosting.md) for release checks. Keep generated assets, captures and local settings out of source control.
