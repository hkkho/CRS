# CRS browser client

The DOM/SVG browser client displays the shared C# simulation through a dedicated Web Worker. The public entry point offers time-based play and the Custom physics sandbox. The simulation, rather than the client, owns reactor rules and accepted state.

- [CRS 2.0 workspace and source map](../../docs/crs-2.0/README.md)
- [Local setup](../../README.md#develop-and-verify)
- [Controls and scoring](../../docs/code-library/manual/index.md)
- [Worker, transactions and presentation](../../docs/code-library/index.md)
- [Pages build and verification](../../docs/maintenance/hosting.md)

From the repository root, run `tools/Build-BrowserWasm.ps1` to generate `public/wasm`. From this directory, run `npm test` and `npm run build`, or run `tools/Test-Browser.ps1` from the root to include shared bridge tests.

For the Tidal Atlas panels, run `npm run smoke:panels -- http://127.0.0.1:4175/CRS/` against the local Pages preview. The [playtest notes](../../docs/crs-2.0/playtest.md) describe the delivery and comparison checks.
